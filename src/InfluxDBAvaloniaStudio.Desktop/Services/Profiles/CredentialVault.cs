using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace InfluxDBAvaloniaStudio.Desktop.Services.Profiles;

public static class CredentialVault
{
    public static ICredentialVault Create(string directory)
    {
        if (OperatingSystem.IsWindows()) return new WindowsCredentialVault(Path.Combine(directory, "credentials"));
        if (OperatingSystem.IsLinux()) return new LinuxCredentialVault(new SecretToolRunner());
        return new UnavailableCredentialVault();
    }
}
public sealed class UnavailableCredentialVault : ICredentialVault
{
    public Task PutAsync(string reference, string value, CancellationToken cancellation = default) => throw new CredentialUnavailableException();
    public Task<string?> GetAsync(string reference, CancellationToken cancellation = default) => throw new CredentialUnavailableException();
    public Task DeleteAsync(string reference, CancellationToken cancellation = default) => throw new CredentialUnavailableException();
}

[SupportedOSPlatform("windows")]
public sealed class WindowsCredentialVault(string directory) : ICredentialVault
{
    private static byte[] Entropy(string reference) => Encoding.UTF8.GetBytes("InfluxDBAvaloniaStudio/v1/" + reference);
    private string FileName(string reference) { CredentialReferences.Validate(reference); return Path.Combine(directory, reference + ".bin"); }
    public Task PutAsync(string reference, string value, CancellationToken cancellation = default) => Task.Run(() =>
    {
        cancellation.ThrowIfCancellationRequested();
        byte[] plain = Encoding.UTF8.GetBytes(value);
        try
        {
            var encrypted = ProtectedData.Protect(plain, Entropy(reference), DataProtectionScope.CurrentUser);
            PrivateFiles.WriteAtomic(FileName(reference), encrypted);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException) { throw new CredentialUnavailableException(); }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }, cancellation);
    public Task<string?> GetAsync(string reference, CancellationToken cancellation = default) => Task.Run(() =>
    {
        cancellation.ThrowIfCancellationRequested();
        try
        {
            var file = FileName(reference);
            if (!File.Exists(file)) return null;
            if (new FileInfo(file).Length > 128 * 1024) throw new CredentialUnavailableException();
            var plain = ProtectedData.Unprotect(File.ReadAllBytes(file), Entropy(reference), DataProtectionScope.CurrentUser);
            try { return Encoding.UTF8.GetString(plain); }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException) { throw new CredentialUnavailableException(); }
    }, cancellation);
    public Task DeleteAsync(string reference, CancellationToken cancellation = default) => Task.Run(() =>
    {
        cancellation.ThrowIfCancellationRequested();
        try { File.Delete(FileName(reference)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new CredentialUnavailableException(); }
    }, cancellation);
}

public sealed record SecretToolResult(int ExitCode, string Output, bool HasError = false);
public interface ISecretToolRunner
{
    Task<SecretToolResult> RunAsync(IReadOnlyList<string> arguments, string? input, CancellationToken cancellation);
}
public sealed class SecretToolRunner : ISecretToolRunner
{
    public async Task<SecretToolResult> RunAsync(IReadOnlyList<string> arguments, string? input, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo("/usr/bin/secret-tool")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            }
        };
        foreach (var argument in arguments) process.StartInfo.ArgumentList.Add(argument);
        try
        {
            process.Start();
            // Never put credentials on the command line or include child output in errors/logs.
            var output = ReadBoundedAsync(process.StandardOutput, timeout.Token);
            var errors = ReadBoundedAsync(process.StandardError, timeout.Token);
            if (input is not null) await process.StandardInput.WriteAsync(input.AsMemory(), timeout.Token);
            process.StandardInput.Close();
            await process.WaitForExitAsync(timeout.Token);
            var result = new SecretToolResult(process.ExitCode, await output, !string.IsNullOrWhiteSpace(await errors));
            return result;
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { throw new CredentialUnavailableException(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { throw new CredentialUnavailableException(); }
        finally
        {
            try { if (process.Id != 0 && !process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); } }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
    }
    private static async Task<string> ReadBoundedAsync(StreamReader reader, CancellationToken cancellation)
    {
        var result = new StringBuilder();
        var buffer = new char[2048];
        int read;
        while ((read = await reader.ReadAsync(buffer, cancellation)) > 0)
        {
            if (result.Length + read > 128 * 1024) throw new CredentialUnavailableException();
            result.Append(buffer, 0, read);
        }
        return result.ToString();
    }
}
public sealed class LinuxCredentialVault(ISecretToolRunner runner) : ICredentialVault
{
    private static string[] Arguments(string verb, string reference)
    {
        CredentialReferences.Validate(reference);
        return verb == "store"
            ? [verb, "--label=InfluxDB Avalonia Studio", "application", "InfluxDBAvaloniaStudio", "credential", reference]
            : [verb, "application", "InfluxDBAvaloniaStudio", "credential", reference];
    }
    public async Task PutAsync(string reference, string value, CancellationToken cancellation = default)
    {
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
        if (encoded.Length > 8000) throw new ProfileStorageException("CredentialTooLong");
        if ((await runner.RunAsync(Arguments("store", reference), encoded, cancellation)).ExitCode != 0) throw new CredentialUnavailableException();
    }
    public async Task<string?> GetAsync(string reference, CancellationToken cancellation = default)
    {
        var result = await runner.RunAsync(Arguments("lookup", reference), null, cancellation);
        if (result.ExitCode != 0) throw new CredentialUnavailableException();
        try { return Encoding.UTF8.GetString(Convert.FromBase64String(result.Output.TrimEnd('\r', '\n'))); }
        catch (FormatException) { throw new CredentialUnavailableException(); }
    }
    public async Task DeleteAsync(string reference, CancellationToken cancellation = default)
    {
        var result = await runner.RunAsync(Arguments("clear", reference), null, cancellation);
        if (result.ExitCode == 0) return;
        // clear also fails for an absent item. A non-unlocking search must positively establish absence.
        var attributes = Arguments("search", reference);
        var check = await runner.RunAsync([attributes[0], "--all", .. attributes.Skip(1)], null, cancellation);
        if (check.ExitCode != 0 || check.HasError || !string.IsNullOrWhiteSpace(check.Output)) throw new CredentialUnavailableException();
    }
}

internal static class PrivateFiles
{
    public static void EnsureDirectory(string directory)
    {
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(directory);
        else
        {
            Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
    public static FileStream Open(string path, FileMode mode, FileShare share)
    {
        var options = new FileStreamOptions { Mode = mode, Access = FileAccess.ReadWrite, Share = share, Options = FileOptions.WriteThrough };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return new FileStream(path, options);
    }
    public static void WriteAtomic(string path, byte[] bytes)
    {
        EnsureDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = Open(temporary, FileMode.CreateNew, FileShare.None)) { file.Write(bytes); file.Flush(true); }
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
