using InfluxDBAvaloniaStudio.Desktop.Services.Profiles;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CymaticLabs.InfluxDB.Data;
using InfluxDBAvaloniaStudio.Desktop.Services;

namespace InfluxDBAvaloniaStudio.Desktop.ViewModels;

public sealed partial class ConnectionDraft : ObservableObject, IDisposable
{
    public string ProfileId { get; private set; } = Guid.NewGuid().ToString("N");
    private string? storedReference;
    public bool IsEditing { get; private set; }
    public Func<ConnectionDraft, Task<InfluxDbConnection>>? ConnectionResolver { get; set; }
    [ObservableProperty] private bool rememberSecret = true;
    [ObservableProperty] private bool keepStoredSecret;
    [ObservableProperty] private string organizationId = "";
    [ObservableProperty] private string bucketId = "";
    public Localizer Text => Localizer.Current;
    [ObservableProperty] private string name = "";
    [ObservableProperty] private string endpoint = "http://localhost:8086";
    [ObservableProperty] private int generationIndex;
    [ObservableProperty] private string username = "";
    [ObservableProperty] private string secret = "";
    [ObservableProperty] private string database = "";
    [ObservableProperty] private string organization = "";
    [ObservableProperty] private string bucket = "";
    [ObservableProperty] private string retention = "";
    [ObservableProperty] private bool isBusy;
    public LocalizedStatus Message { get; } = new();
    public void Dispose() { Secret = ""; Message.Dispose(); }

    partial void OnGenerationIndexChanged(int value) => ClearIdentitySecret();
    partial void OnEndpointChanged(string value) => ClearIdentitySecret();
    partial void OnUsernameChanged(string value) => ClearIdentitySecret();
    partial void OnOrganizationChanged(string value) => ClearIdentitySecret();

    partial void OnOrganizationIdChanged(string value) => ClearIdentitySecret();
    private void ClearIdentitySecret() { Secret = ""; KeepStoredSecret = false; }
    public ConnectionDraft() { }
    public ConnectionDraft(SavedProfile profile)
    {
        IsEditing = true; ProfileId = profile.Id; Name = profile.Name; Endpoint = profile.Endpoint;
        GenerationIndex = (int)profile.Generation - 1; Username = profile.Username ?? "";
        Database = profile.Database ?? ""; Organization = profile.Organization ?? ""; OrganizationId = profile.OrganizationId ?? "";
        Bucket = profile.Bucket ?? ""; BucketId = profile.BucketId ?? ""; Retention = profile.RetentionPolicy ?? "";
        storedReference = profile.CredentialReference; KeepStoredSecret = storedReference is not null; RememberSecret = KeepStoredSecret;
    }
    public InfluxDbConnection Build(bool requireSecret = true)
    {
        if (string.IsNullOrWhiteSpace(Name)) throw new ArgumentException(Text["Required"]);
        var generation = (InfluxGeneration)(GenerationIndex + 1);
        var auth = generation != InfluxGeneration.V1 ? ConnectionAuthMode.Token
            : string.IsNullOrWhiteSpace(Username) ? ConnectionAuthMode.Anonymous : ConnectionAuthMode.Basic;
        var connection = new InfluxDbConnection
        {
            Id = ProfileId,
            Name = Name.Trim(),
            Endpoint = Endpoint.Trim(),
            Generation = generation,
            Edition = (InfluxEdition)(GenerationIndex + 1),
            AuthMode = auth,
            Username = Username,
            Database = Database,
            Organization = Organization,
            Bucket = Bucket,
            RetentionPolicy = Retention,
            OrganizationId = OrganizationId,
            BucketId = BucketId,
            SecretReference = KeepStoredSecret ? storedReference : null
        };
        if (auth == ConnectionAuthMode.Token) connection.Token = Secret;
        else if (auth == ConnectionAuthMode.Basic) connection.Password = Secret;
        connection.Validate();
        if (requireSecret && connection.NeedsSecret) throw new ArgumentException(Text["SecretRequired"]);
        return connection;
    }

    [RelayCommand]
    private async Task TestAsync()
    {
        IsBusy = true; Message.Set("Working");
        InfluxDbConnection? connection = null;
        try
        {
            connection = ConnectionResolver is null ? Build() : await ConnectionResolver(this);
            using var session = InfluxDbClientFactory.CreateSession(connection);
            await Task.Run(async () => { await session.PingAsync(); await session.Catalog.ListResourcesAsync(); });
            Message.Set("ConnectionOk");
        }
        catch (Exception ex) { ProfileErrors.Set(Message, ex, Secret, connection?.Token, connection?.Password); }
        finally { IsBusy = false; }
    }
}

public static class ErrorText
{
    public static string Safe(Exception error, params string?[] secrets)
    {
        var message = error.Message;
        foreach (var secret in secrets)
            if (!string.IsNullOrEmpty(secret)) message = message.Replace(secret, "••••", StringComparison.Ordinal);
        return message;
    }
}
