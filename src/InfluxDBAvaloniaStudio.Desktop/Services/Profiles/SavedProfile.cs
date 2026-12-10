using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CymaticLabs.InfluxDB.Data;

namespace InfluxDBAvaloniaStudio.Desktop.Services.Profiles;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SavedProfile
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Endpoint { get; init; } = "";
    public InfluxGeneration Generation { get; init; }
    public InfluxEdition Edition { get; init; }
    public ConnectionAuthMode AuthMode { get; init; }
    public string? Username { get; init; }
    public string? Database { get; init; }
    public string? Organization { get; init; }
    public string? OrganizationId { get; init; }
    public string? Bucket { get; init; }
    public string? BucketId { get; init; }
    public string? RetentionPolicy { get; init; }
    public string? CredentialReference { get; init; }

    public InfluxDbConnection ToConnection() => new()
    {
        Id = Id,
        Name = Name,
        Endpoint = Endpoint,
        Generation = Generation,
        Edition = Edition,
        AuthMode = AuthMode,
        Username = Username,
        Database = Database,
        Organization = Organization,
        OrganizationId = OrganizationId,
        Bucket = Bucket,
        BucketId = BucketId,
        RetentionPolicy = RetentionPolicy,
        SecretReference = CredentialReference
    };
    public static SavedProfile From(InfluxDbConnection connection, string? reference = null) => new()
    {
        Id = connection.Id,
        Name = connection.Name,
        Endpoint = connection.Endpoint,
        Generation = connection.Generation,
        Edition = connection.Edition,
        AuthMode = connection.AuthMode,
        Username = connection.Username,
        Database = connection.Database,
        Organization = connection.Organization,
        OrganizationId = connection.OrganizationId,
        Bucket = connection.Bucket,
        BucketId = connection.BucketId,
        RetentionPolicy = connection.RetentionPolicy,
        CredentialReference = reference
    };
    public string IdentityBinding() => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
        new object?[] { Id, (int)Generation, (int)Edition, (int)AuthMode, ToConnection().EndpointUri().AbsoluteUri,
            Username ?? "", Organization ?? "", OrganizationId ?? "" }))));
    public void Validate()
    {
        CredentialReferences.Validate(Id);
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 256 || string.IsNullOrWhiteSpace(Endpoint) || Endpoint.Length > 4096) throw new ProfileStorageException("ProfileInvalid");
        if (new[] { Username, Database, Organization, OrganizationId, Bucket, BucketId, RetentionPolicy }.Any(v => v?.Length > 4096)) throw new ProfileStorageException("ProfileInvalid");
        if (CredentialReference is not null) CredentialReferences.Validate(CredentialReference);
        if (AuthMode == ConnectionAuthMode.Anonymous && CredentialReference is not null) throw new ProfileStorageException("ProfileInvalid");
        if (Generation != InfluxGeneration.V1 && AuthMode != ConnectionAuthMode.Token
            || AuthMode == ConnectionAuthMode.Basic && string.IsNullOrWhiteSpace(Username)) throw new ProfileStorageException("ProfileInvalid");
        ToConnection().Validate();
    }
}

public static class CredentialReferences
{
    public static void Validate(string reference)
    {
        if (!Guid.TryParseExact(reference, "N", out var parsed) || reference != parsed.ToString("N")) throw new ProfileStorageException("ProfileInvalid");
    }
}

public sealed class ProfileStorageException(string messageKey) : Exception(messageKey)
{
    public string MessageKey { get; } = messageKey;
}
public sealed class CredentialUnavailableException() : Exception("Secure credential storage is unavailable.");
public interface ICredentialVault
{
    Task PutAsync(string reference, string value, CancellationToken cancellation = default);
    Task<string?> GetAsync(string reference, CancellationToken cancellation = default);
    Task DeleteAsync(string reference, CancellationToken cancellation = default);
}
public sealed record ProfileSnapshot(IReadOnlyList<SavedProfile> Profiles, int PendingCleanup);
public sealed record ProfileSaveResult(SavedProfile Profile, int PendingCleanup);

internal sealed record CredentialEnvelope(string Binding, string Secret);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class ProfileDocument
{
    public int SchemaVersion { get; set; } = 1;
    public string Revision { get; set; } = Guid.NewGuid().ToString("N");
    public List<SavedProfile> Profiles { get; set; } = [];
    public List<string> PendingDeletes { get; set; } = [];
}
