using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CymaticLabs.InfluxDB.Data;
using InfluxDBAvaloniaStudio.Desktop.Services;
using InfluxDBAvaloniaStudio.Desktop.Services.Administration;

namespace InfluxDBAvaloniaStudio.Desktop.ViewModels.Administration;

public sealed partial class AdministrationViewModel : ObservableObject, IDisposable
{
    public Localizer Text => Localizer.Current;
    public IInfluxSession Session { get; }
    private readonly Func<bool> active;
    private readonly object owner = new();
    private int version;
    private bool closed;
    public string Hint => Text["AdminHint" + Session.Profile.Generation];
    public string Context => $"{Session.Profile.Generation} / {Session.Profile.Edition} · {Session.Connection.EndpointUri().AbsoluteUri}";
    public ObservableCollection<AdminSection> Sections { get; } = [];
    public ObservableCollection<AdminEntry> Rows { get; } = [];
    public ObservableCollection<NativeResource> Parents { get; } = [];
    public ObservableCollection<AdminActionItem> Actions { get; } = [];
    public LocalizedStatus Message { get; } = new();
    [ObservableProperty] private AdminSection? selectedSection;
    [ObservableProperty] private AdminEntry? selectedEntry;
    [ObservableProperty] private NativeResource? selectedParent;
    [ObservableProperty] private string database = "";
    [ObservableProperty] private string measurement = "";
    [ObservableProperty] private string username = "";
    [ObservableProperty] private string tag = "";
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private bool needsRefresh;
    public AdminSectionKind Kind => SelectedSection?.Kind ?? AdminSectionKind.Databases;
    public bool NeedsDatabase => Kind is AdminSectionKind.RetentionPolicies or AdminSectionKind.Measurements or AdminSectionKind.Series or AdminSectionKind.TagKeys or AdminSectionKind.TagValues or AdminSectionKind.FieldKeys or AdminSectionKind.ContinuousQueries or AdminSectionKind.Backfill or AdminSectionKind.Privileges;
    public bool NeedsMeasurement => Kind is AdminSectionKind.Series or AdminSectionKind.TagKeys or AdminSectionKind.TagValues or AdminSectionKind.FieldKeys;
    public bool NeedsUsername => Kind == AdminSectionKind.Privileges;
    public bool NeedsTag => Kind == AdminSectionKind.TagValues;
    public bool NeedsParent => Kind is AdminSectionKind.Dbrp or AdminSectionKind.CoreTables;
    public bool CanRefresh => !closed && !IsBusy && active() && Session.Capabilities.Supports(ReadCapability()) && (!NeedsParent || Session.Capabilities.Supports(Session.Profile.Generation == InfluxGeneration.V2 ? InfluxCapability.ManageBuckets : InfluxCapability.ManageCoreDatabases));
    public string SelectedDetails => SelectedEntry?.Details ?? "";

    public AdministrationViewModel(IInfluxSession session, string? database = null, Func<bool>? active = null)
    {
        Session = session; this.database = database ?? ""; this.active = active ?? (() => true);
        var kinds = session.Profile.Generation switch
        {
            InfluxGeneration.V1 when session is IV1Administration => new[] { AdminSectionKind.Databases, AdminSectionKind.RetentionPolicies, AdminSectionKind.Measurements, AdminSectionKind.Series, AdminSectionKind.TagKeys, AdminSectionKind.TagValues, AdminSectionKind.FieldKeys, AdminSectionKind.ContinuousQueries, AdminSectionKind.Backfill, AdminSectionKind.RunningQueries, AdminSectionKind.Users, AdminSectionKind.Privileges, AdminSectionKind.Diagnostics, AdminSectionKind.Statistics },
            InfluxGeneration.V2 when session is IBucketAdministration => [AdminSectionKind.Buckets, AdminSectionKind.Dbrp],
            InfluxGeneration.V3 when session is ICoreAdministration => [AdminSectionKind.CoreDatabases, AdminSectionKind.CoreTables],
            _ => throw new AdminValidationException("AdminUnsupported")
        };
        foreach (var kind in kinds) Sections.Add(new(kind));
        SelectedSection = Sections[0];
        Text.PropertyChanged += LanguageChanged;
    }
    private void LanguageChanged(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName == "Item[]") { OnPropertyChanged(nameof(Hint)); UpdateState(); } }
    partial void OnIsBusyChanged(bool value) => UpdateState();
    partial void OnNeedsRefreshChanged(bool value) => UpdateState();
    partial void OnSelectedEntryChanged(AdminEntry? value) { version++; OnPropertyChanged(nameof(SelectedDetails)); UpdateState(); }
    partial void OnSelectedParentChanged(NativeResource? value) => ClearContext();
    partial void OnDatabaseChanged(string value) => ClearContext();
    partial void OnMeasurementChanged(string value) => ClearContext();
    partial void OnUsernameChanged(string value) => ClearContext();
    partial void OnTagChanged(string value) => ClearContext();
    private void ClearContext() { version++; Rows.Clear(); SelectedEntry = null; UpdateState(); }
    partial void OnSelectedSectionChanged(AdminSection? value)
    {
        ClearContext(); Parents.Clear(); SelectedParent = null; Actions.Clear();
        var actions = Kind switch
        {
            AdminSectionKind.Databases or AdminSectionKind.ContinuousQueries or AdminSectionKind.CoreTables => new[] { AdminActionKind.Create, AdminActionKind.Delete },
            AdminSectionKind.RetentionPolicies or AdminSectionKind.Buckets or AdminSectionKind.Dbrp or AdminSectionKind.CoreDatabases => [AdminActionKind.Create, AdminActionKind.Edit, AdminActionKind.Delete],
            AdminSectionKind.Measurements or AdminSectionKind.Series or AdminSectionKind.RunningQueries => [AdminActionKind.Delete],
            AdminSectionKind.Users => [AdminActionKind.Create, AdminActionKind.Password, AdminActionKind.Delete, AdminActionKind.GrantAdmin, AdminActionKind.RevokeAdmin],
            AdminSectionKind.Privileges => [AdminActionKind.Grant, AdminActionKind.Revoke],
            AdminSectionKind.Backfill => [AdminActionKind.Run],
            _ => []
        };
        foreach (var action in actions) Actions.Add(new(this, action));
        if (Kind == AdminSectionKind.CoreTables) Actions.Insert(1, new(this, AdminActionKind.Edit));
        foreach (var name in new[] { nameof(Kind), nameof(NeedsDatabase), nameof(NeedsMeasurement), nameof(NeedsUsername), nameof(NeedsParent), nameof(NeedsTag) }) OnPropertyChanged(name);
        UpdateState();
    }
    private void UpdateState()
    {
        OnPropertyChanged(nameof(CanRefresh));
        foreach (var action in Actions) action.Refresh();
        foreach (var section in Sections) section.Refresh();
    }
    private InfluxCapability ReadCapability(AdminSectionKind? section = null) => (section ?? Kind) switch
    {
        AdminSectionKind.Databases => InfluxCapability.ListDatabases,
        AdminSectionKind.RetentionPolicies => InfluxCapability.ReadRetentionPolicies,
        AdminSectionKind.Measurements => InfluxCapability.ListMeasurements,
        AdminSectionKind.Series => InfluxCapability.ReadSeries,
        AdminSectionKind.TagKeys or AdminSectionKind.TagValues or AdminSectionKind.FieldKeys => InfluxCapability.ReadSchema,
        AdminSectionKind.ContinuousQueries => InfluxCapability.ReadContinuousQueries,
        AdminSectionKind.Backfill => InfluxCapability.Backfill,
        AdminSectionKind.RunningQueries => InfluxCapability.ReadRunningQueries,
        AdminSectionKind.Users => InfluxCapability.ReadUsers,
        AdminSectionKind.Privileges => InfluxCapability.ReadPrivileges,
        AdminSectionKind.Diagnostics => InfluxCapability.Diagnostics,
        AdminSectionKind.Statistics => InfluxCapability.Statistics,
        AdminSectionKind.Buckets => InfluxCapability.ManageBuckets,
        AdminSectionKind.Dbrp => InfluxCapability.ReadDbrp,
        AdminSectionKind.CoreDatabases => InfluxCapability.ManageCoreDatabases,
        AdminSectionKind.CoreTables => InfluxCapability.ManageCoreTables,
        _ => InfluxCapability.Unknown
    };
    private InfluxCapability WriteCapability(AdminActionKind action) => Kind switch
    {
        AdminSectionKind.Databases => InfluxCapability.ManageDatabases,
        AdminSectionKind.RetentionPolicies => InfluxCapability.ManageRetentionPolicies,
        AdminSectionKind.Measurements => InfluxCapability.ManageMeasurements,
        AdminSectionKind.Series => InfluxCapability.ManageSeries,
        AdminSectionKind.ContinuousQueries => InfluxCapability.ManageContinuousQueries,
        AdminSectionKind.Backfill => InfluxCapability.Backfill,
        AdminSectionKind.RunningQueries => InfluxCapability.KillQueries,
        AdminSectionKind.Users when action is AdminActionKind.GrantAdmin or AdminActionKind.RevokeAdmin => InfluxCapability.ManagePrivileges,
        AdminSectionKind.Users => InfluxCapability.ManageUsers,
        AdminSectionKind.Privileges => InfluxCapability.ManagePrivileges,
        AdminSectionKind.Buckets => InfluxCapability.ManageBuckets,
        AdminSectionKind.Dbrp => InfluxCapability.ManageDbrp,
        AdminSectionKind.CoreDatabases when action == AdminActionKind.Edit => InfluxCapability.ChangeCoreRetention,
        AdminSectionKind.CoreDatabases => InfluxCapability.ManageCoreDatabases,
        AdminSectionKind.CoreTables when action == AdminActionKind.Edit => InfluxCapability.AddCoreColumns,
        AdminSectionKind.CoreTables => InfluxCapability.ManageCoreTables,
        _ => InfluxCapability.Unknown
    };
    public bool CanAction(AdminActionKind action)
    {
        if (closed || IsBusy || NeedsRefresh || !active() || !Actions.Any(a => a.Kind == action) || !Session.Capabilities.Supports(WriteCapability(action))) return false;
        if (Session.Profile.Generation == InfluxGeneration.V1 && !Session.Capabilities.Supports(InfluxCapability.QueryInfluxQL)) return false;
        if (NeedsDatabase && string.IsNullOrWhiteSpace(Database) || NeedsMeasurement && string.IsNullOrWhiteSpace(Measurement) || NeedsUsername && string.IsNullOrWhiteSpace(Username)) return false;
        if (NeedsParent && (SelectedParent is null || SelectedParent.IsProtected)) return false;
        if (Kind == AdminSectionKind.Dbrp && !Session.Capabilities.Supports(InfluxCapability.ManageBuckets)) return false;
        if (Kind == AdminSectionKind.CoreTables && !Session.Capabilities.Supports(InfluxCapability.ManageCoreDatabases)) return false;
        if (Kind == AdminSectionKind.Users && action == AdminActionKind.GrantAdmin && SelectedEntry?.Target is InfluxDbUser { IsAdmin: true }) return false;
        if (Kind == AdminSectionKind.Users && action == AdminActionKind.RevokeAdmin && SelectedEntry?.Target is InfluxDbUser { IsAdmin: false }) return false;
        if (Kind == AdminSectionKind.Series || Kind is AdminSectionKind.Privileges or AdminSectionKind.Backfill) return true;
        if (action == AdminActionKind.Create) return true;
        if (SelectedEntry is null) return false;
        if (SelectedEntry.Target is NativeResource resource)
        {
            if (resource.IsProtected) return false;
            if (Kind == AdminSectionKind.Dbrp && resource.BucketId != SelectedParent?.Id) return false;
            if (Kind == AdminSectionKind.CoreTables && resource.Parent != SelectedParent?.Name) return false;
        }
        return true;
    }
    public async Task RefreshAsync()
    {
        if (!CanRefresh) return;
        IsBusy = true; Message.Set("Working"); var requestVersion = version;
        try
        {
            if (NeedsParent)
            {
                var old = SelectedParent?.Id ?? SelectedParent?.Name;
                var parents = await Task.Run(async () => Session is IBucketAdministration buckets
                    ? await buckets.ReadBucketsAsync() : await ((ICoreAdministration)Session).ReadDatabasesAsync());
                if (closed || requestVersion != version || !active()) return;
                Parents.Clear(); foreach (var parent in parents) Parents.Add(parent);
                SelectedParent = Parents.FirstOrDefault(p => (p.Id ?? p.Name) == old) ?? Parents.FirstOrDefault(p => p.Name == Database) ?? Parents.FirstOrDefault();
                requestVersion = version;
            }
            var kind = Kind; var db = Database; var measurement = Measurement; var user = Username; var tag = Tag; var parentSnapshot = SelectedParent;
            var rows = await Task.Run(() => ReadRowsAsync(kind, db, measurement, user, tag, parentSnapshot));
            if (closed || requestVersion != version || !active()) return;
            Rows.Clear(); foreach (var row in rows.Take(10000)) Rows.Add(row); SelectedEntry = Rows.FirstOrDefault();
            NeedsRefresh = false; Message.Set(rows.Count > 10000 ? "AdminListTruncated" : "Ready");
        }
        catch (Exception ex) { NeedsRefresh = true; SetError(ex); }
        finally { IsBusy = false; }
    }
    public PendingAdminMutation Prepare(AdminActionKind action, IReadOnlyDictionary<string, string> values)
    {
        if (!CanAction(action)) throw new AdminValidationException("AdminActionUnavailable");
        return Session.Profile.Generation == InfluxGeneration.V1 ? PrepareV1(action, values) : PrepareNative(action, values);
    }
    public async Task<bool> ExecuteConfirmedAsync(PendingAdminMutation pending, bool confirmed)
    {
        if (!confirmed) { pending.Dispose(); Message.Set("Cancelled"); return false; }
        if (pending.Owner != owner || pending.Used || pending.Execute is null || pending.Version != version || !CanActionForPending(pending))
        { pending.Dispose(); Message.Set("AdminContextChanged"); return false; }
        pending.Used = true; IsBusy = true; Message.Set("Working");
        try
        {
            await Task.Run(pending.Execute); NeedsRefresh = true;
        }
        catch (Exception ex) { NeedsRefresh = true; SetError(ex, pending.Secrets); return false; }
        finally { IsBusy = false; pending.Dispose(); }
        await RefreshAsync();
        Message.Set(NeedsRefresh ? "AdminAppliedRefreshFailed" : "AdminApplied"); return true;
    }
    private bool CanActionForPending(PendingAdminMutation pending) => !closed && !IsBusy && !NeedsRefresh && active() && Session.Capabilities.Supports(pending.Capability);
    private PendingAdminMutation Plan(AdminActionKind action, string target, string changes, Func<Task> execute, params string[] secrets)
        => new(owner, version, WriteCapability(action), ActionKey(action), Context, target, changes, execute, secrets);
    public string ActionKey(AdminActionKind action) => action switch
    {
        AdminActionKind.Delete => Kind == AdminSectionKind.RunningQueries ? "AdminStopQuery" : "AdminDelete",
        AdminActionKind.Edit => Kind == AdminSectionKind.CoreTables ? "AdminAddColumns" : "AdminEdit",
        _ => "AdminAction" + action
    };
    private string DescribeValues(AdminActionKind action, IReadOnlyDictionary<string, string> values)
    {
        using var form = BuildForm(action);
        return string.Join("\n", form.Inputs.Select(input => input.Label + " = " + (input.IsSecret ? "••••" : values.GetValueOrDefault(input.Key, ""))));
    }
    private void SetError(Exception ex, params string[] secrets)
    {
        if (closed) return;
        if (ex is AdminValidationException validation) Message.Set(validation.Key);
        else if (ex is CapabilityNotSupportedException) Message.Set("AdminActionUnavailable");
        else Message.Set("AdminFailed", ErrorText.Safe(ex, [Session.Connection.Password, Session.Connection.Token, .. secrets]));
    }
    public void Dispose() { closed = true; version++; Text.PropertyChanged -= LanguageChanged; Message.Dispose(); }
}
