using System.Text;
using System.Text.Json;
using CymaticLabs.InfluxDB.Data;

namespace InfluxDBAvaloniaStudio.Desktop.Services.Profiles;

public sealed class ProfileRepository
{
    public static string DefaultDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InfluxDBAvaloniaStudio", "profiles");
    private readonly string directory;
    private readonly ICredentialVault vault;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly JsonSerializerOptions json = new() { WriteIndented = true, PropertyNameCaseInsensitive = false };
    private string? revision;
    public int PendingCleanupCount { get; private set; }
    public ProfileRepository(string directory, ICredentialVault vault) { this.directory = directory; this.vault = vault; }
    public static ProfileRepository CreateDefault() => new(DefaultDirectory, CredentialVault.Create(DefaultDirectory));

    public async Task<ProfileSnapshot> LoadAsync(CancellationToken cancellation = default) => await Locked(async () =>
    {
        var document = Read(); revision = document.Revision; PendingCleanupCount = document.PendingDeletes.Count;
        await Task.CompletedTask;
        return new ProfileSnapshot(document.Profiles.AsReadOnly(), document.PendingDeletes.Count);
    }, cancellation);

    public async Task<ProfileSaveResult> SaveAsync(InfluxDbConnection connection, bool rememberSecret, CancellationToken cancellation = default)
    {
        // Snapshot mutable caller input before the first await.
        var input = connection.Copy();
        var profile = SavedProfile.From(input); profile.Validate();
        var secret = input.AuthMode == ConnectionAuthMode.Basic ? input.Password : input.Token;
        if (secret?.Length > 16384) throw new ProfileStorageException("ProfileInvalid");
        return await Locked(async () =>
        {
            var document = ReadCurrent();
            var previous = document.Profiles.SingleOrDefault(p => p.Id == profile.Id);
            string? reference = null;
            if (rememberSecret && input.AuthMode != ConnectionAuthMode.Anonymous)
            {
                if (!string.IsNullOrEmpty(secret))
                {
                    reference = Guid.NewGuid().ToString("N");
                    // Reserve before writing the vault. A crash or failed metadata commit leaves a retryable cleanup item.
                    document.PendingDeletes.Add(reference); Write(document);
                    await vault.PutAsync(reference, JsonSerializer.Serialize(new CredentialEnvelope(profile.IdentityBinding(), secret)), cancellation);
                }
                else if (previous?.CredentialReference is { } existing && previous.IdentityBinding() == profile.IdentityBinding()
                         && input.SecretReference == existing) reference = existing;
                else throw new ProfileStorageException("ProfileSecretRequired");
            }
            var saved = profile with { CredentialReference = reference };
            document.Profiles.RemoveAll(p => p.Id == profile.Id); document.Profiles.Add(saved);
            if (reference is not null) document.PendingDeletes.Remove(reference);
            if (previous?.CredentialReference is { } old && old != reference) document.PendingDeletes.Add(old);
            Write(document);
            await CleanupCommitted(document, cancellation);
            return new ProfileSaveResult(saved, document.PendingDeletes.Count);
        }, cancellation);
    }

    public async Task<int> DeleteAsync(string id, CancellationToken cancellation = default) => await Locked(async () =>
    {
        var document = ReadCurrent();
        var previous = document.Profiles.SingleOrDefault(p => p.Id == id) ?? throw new ProfileStorageException("ProfileConflict");
        document.Profiles.Remove(previous);
        if (previous.CredentialReference is { } reference) document.PendingDeletes.Add(reference);
        Write(document); await CleanupCommitted(document, cancellation);
        return document.PendingDeletes.Count;
    }, cancellation);

    public async Task<int> RetryCleanupAsync(CancellationToken cancellation = default) => await Locked(async () =>
    {
        var document = ReadCurrent(); await CleanupCommitted(document, cancellation); return document.PendingDeletes.Count;
    }, cancellation);

    public async Task<InfluxDbConnection> ResolveAsync(SavedProfile profile, CancellationToken cancellation = default)
    {
        profile.Validate();
        var connection = profile.ToConnection();
        if (connection.AuthMode == ConnectionAuthMode.Anonymous) return connection;
        if (profile.CredentialReference is null) throw new ProfileStorageException("ProfileSecretRequired");
        var payload = await vault.GetAsync(profile.CredentialReference, cancellation);
        if (payload is null) throw new ProfileStorageException("ProfileSecretRequired");
        CredentialEnvelope? envelope;
        try { envelope = JsonSerializer.Deserialize<CredentialEnvelope>(payload); }
        catch (JsonException) { throw new ProfileStorageException("ProfileSecretRequired"); }
        if (envelope is null || string.IsNullOrEmpty(envelope.Secret) || envelope.Binding != profile.IdentityBinding() || envelope.Secret.Length > 16384)
            throw new ProfileStorageException("ProfileSecretRequired");
        if (connection.AuthMode == ConnectionAuthMode.Basic) connection.Password = envelope.Secret;
        else connection.Token = envelope.Secret;
        return connection;
    }

    private async Task CleanupCommitted(ProfileDocument document, CancellationToken cancellation)
    {
        // The profile change is already committed. Cleanup errors must not report it as rolled back.
        var pending = document.PendingDeletes.Distinct().ToArray();
        foreach (var reference in pending.Take(8))
        {
            try { await vault.DeleteAsync(reference, cancellation); document.PendingDeletes.RemoveAll(r => r == reference); }
            catch (Exception ex) when (ex is CredentialUnavailableException or OperationCanceledException) { break; }
        }
        if (document.PendingDeletes.Count == pending.Length) return;
        try { Write(document); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ProfileStorageException)
        {
            document.PendingDeletes = pending.ToList(); // The durable journal still contains the original entries.
        }
    }
    private ProfileDocument ReadCurrent()
    {
        if (revision is null) throw new ProfileStorageException("ProfileNotLoaded");
        var document = Read();
        if (document.Revision != revision) throw new ProfileStorageException("ProfileConflict");
        return document;
    }
    private ProfileDocument Read()
    {
        var path = Path.Combine(directory, "profiles.json");
        if (!File.Exists(path)) return new ProfileDocument { Revision = "empty" };
        try
        {
            if (new FileInfo(path).Length > 2 * 1024 * 1024) throw new ProfileStorageException("ProfileReadFailed");
            var document = JsonSerializer.Deserialize<ProfileDocument>(File.ReadAllText(path), json) ?? throw new ProfileStorageException("ProfileReadFailed");
            Validate(document); return document;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or NullReferenceException) { throw new ProfileStorageException("ProfileReadFailed"); }
    }
    private static void Validate(ProfileDocument document)
    {
        if (document.SchemaVersion != 1 || !Guid.TryParseExact(document.Revision, "N", out _) || document.Profiles is null
            || document.PendingDeletes is null || document.Profiles.Count > 1000 || document.PendingDeletes.Count > 2000)
            throw new ProfileStorageException("ProfileReadFailed");
        foreach (var profile in document.Profiles) profile.Validate();
        if (document.Profiles.Select(p => p.Id).Distinct().Count() != document.Profiles.Count) throw new ProfileStorageException("ProfileReadFailed");
        var references = document.Profiles.Where(p => p.CredentialReference is not null).Select(p => p.CredentialReference!).ToArray();
        if (references.Distinct().Count() != references.Length) throw new ProfileStorageException("ProfileReadFailed");
        if (document.PendingDeletes.Distinct().Count() != document.PendingDeletes.Count) throw new ProfileStorageException("ProfileReadFailed");
        foreach (var reference in document.PendingDeletes) CredentialReferences.Validate(reference);
        if (references.Intersect(document.PendingDeletes).Any()) throw new ProfileStorageException("ProfileReadFailed");
    }
    private void Write(ProfileDocument document)
    {
        var previous = document.Revision;
        document.Revision = Guid.NewGuid().ToString("N");
        try
        {
            Validate(document);
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(document, json));
            if (bytes.Length > 2 * 1024 * 1024) throw new ProfileStorageException("ProfileInvalid");
            PrivateFiles.WriteAtomic(Path.Combine(directory, "profiles.json"), bytes);
            revision = document.Revision; PendingCleanupCount = document.PendingDeletes.Count;
        }
        catch { document.Revision = previous; throw; }
    }
    private Task<T> Locked<T>(Func<Task<T>> action, CancellationToken cancellation)
        => Task.Run(() => LockedCore(action, cancellation), cancellation);
    private async Task<T> LockedCore<T>(Func<Task<T>> action, CancellationToken cancellation)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            PrivateFiles.EnsureDirectory(directory);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            FileStream? fileLock = null;
            while (fileLock is null)
            {
                try { fileLock = PrivateFiles.Open(Path.Combine(directory, "profiles.lock"), FileMode.OpenOrCreate, FileShare.None); }
                catch (IOException)
                {
                    try { await Task.Delay(50, timeout.Token); }
                    catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { throw new ProfileStorageException("ProfileBusy"); }
                }
            }
            using (fileLock) return await action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new ProfileStorageException("ProfileWriteFailed"); }
        finally { gate.Release(); }
    }
}
