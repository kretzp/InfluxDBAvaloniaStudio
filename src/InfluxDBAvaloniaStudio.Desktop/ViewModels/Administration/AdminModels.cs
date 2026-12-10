using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using InfluxDBAvaloniaStudio.Desktop.Services;

namespace InfluxDBAvaloniaStudio.Desktop.ViewModels.Administration;

public enum AdminSectionKind { Databases, RetentionPolicies, Measurements, Series, TagKeys, TagValues, FieldKeys, ContinuousQueries, Backfill, RunningQueries, Users, Privileges, Diagnostics, Statistics, Buckets, Dbrp, CoreDatabases, CoreTables }
public enum AdminActionKind { Create, Edit, Delete, Password, GrantAdmin, RevokeAdmin, Grant, Revoke, Run }
public sealed class AdminSection(AdminSectionKind kind) : ObservableObject
{
    public Localizer Text => Localizer.Current;
    public AdminSectionKind Kind { get; } = kind;
    public string Key => "Admin" + Kind;
    public string Label => Text[Key];
    public void Refresh() => OnPropertyChanged(nameof(Label));
}
public sealed record AdminEntry(string Name, string Details, object Target)
{
    public string Summary => Details.Replace("\r", " ").Replace("\n", " ");
}
public sealed partial class AdminInput : ObservableObject
{
    public Localizer Text => Localizer.Current;
    public string Key { get; }
    public string LabelKey { get; }
    public bool IsSecret { get; }
    public bool IsMultiline { get; }
    public bool IsBoolean => Key is "default" or "admin";
    public string[] Options => Key == "fill" ? ["none", "null", "previous"] : Key == "privilege" ? ["READ", "WRITE", "ALL"] : [];
    public bool IsChoice => Options.Length > 0;
    public bool IsPlainText => !IsSecret && !IsMultiline && !IsBoolean && !IsChoice;
    public bool BooleanValue { get => bool.TryParse(Value, out var value) && value; set => Value = value.ToString().ToLowerInvariant(); }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(BooleanValue))] private string value;
    public AdminInput(string key, string label, string value = "", bool secret = false, bool multiline = false)
    { Key = key; LabelKey = label; this.value = value; IsSecret = secret; IsMultiline = multiline; }
    public string Label => Text[LabelKey];
    public void RefreshLanguage() => OnPropertyChanged(nameof(Label));
}
public sealed class AdminForm : IDisposable
{
    public Localizer Text => Localizer.Current;
    public string TitleKey { get; }
    public ObservableCollection<AdminInput> Inputs { get; } = [];
    public LocalizedStatus Message { get; } = new();
    public AdminForm(string titleKey) { TitleKey = titleKey; Text.PropertyChanged += LanguageChanged; }
    public AdminForm Add(string key, string label, string value = "", bool secret = false, bool multiline = false)
    { Inputs.Add(new(key, label, value, secret, multiline)); return this; }
    public Dictionary<string, string> Snapshot() => Inputs.ToDictionary(i => i.Key, i => i.IsSecret ? i.Value : i.Value.Trim());
    public void Dispose()
    {
        Text.PropertyChanged -= LanguageChanged;
        foreach (var input in Inputs.Where(i => i.IsSecret)) input.Value = "";
        Message.Dispose();
    }
    private void LanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    { if (e.PropertyName == "Item[]") foreach (var input in Inputs) input.RefreshLanguage(); }
}
public sealed class AdminActionItem(AdministrationViewModel owner, AdminActionKind kind) : ObservableObject
{
    public AdminActionKind Kind { get; } = kind;
    public Localizer Text => Localizer.Current;
    public string Label => Text[owner.ActionKey(Kind)];
    public bool Enabled => owner.CanAction(Kind);
    public void Refresh() { OnPropertyChanged(nameof(Enabled)); OnPropertyChanged(nameof(Label)); }
}
