using System.Text.Json;
using Avalonia;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;

namespace InfluxDBAvaloniaStudio.Desktop.Services;

public sealed class Preferences
{
    public string Language { get; set; } = "System";
    public string Theme { get; set; } = "System";
}

public sealed class PreferencesStore(string? directory = null)
{
    private readonly string directory = directory ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InfluxDBAvaloniaStudio");
    public string? LoadError { get; private set; }
    public Preferences Load()
    {
        try
        {
            var path = Path.Combine(directory, "preferences.json");
            if (!File.Exists(path)) return new();
            return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            LoadError = ex.GetType().Name;
            return new();
        }
    }
    public void Save(Preferences preferences)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "preferences.json");
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(preferences, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

public sealed partial class AppearanceService : ObservableObject, IDisposable
{
    public SelectionOption[] ThemeOptions { get; } = [new("System"), new("Light"), new("Dark")];
    public SelectionOption[] LanguageOptions { get; } = [new("System"), new("Deutsch", false), new("English", false)];
    private readonly Preferences preferences;
    private readonly PreferencesStore store;
    public Localizer Text => Localizer.Current;
    public string? LoadError => store.LoadError;
    [ObservableProperty] private int themeIndex;
    [ObservableProperty] private int languageIndex;
    [ObservableProperty] private string? saveError;
    private bool initializing = true;

    public AppearanceService(Preferences preferences, PreferencesStore store)
    {
        this.preferences = preferences;
        this.store = store;
        ThemeIndex = Math.Max(0, Array.IndexOf(new[] { "System", "Light", "Dark" }, preferences.Theme));
        LanguageIndex = Math.Max(0, Array.IndexOf(new[] { "System", "de", "en" }, preferences.Language));
        Text.PropertyChanged += LanguageChanged;
        initializing = false;
    }
    partial void OnThemeIndexChanged(int value) { if (!initializing) Update(); }
    partial void OnLanguageIndexChanged(int value) { if (!initializing) Update(); }
    private void Update()
    {
        preferences.Theme = new[] { "System", "Light", "Dark" }[Math.Clamp(ThemeIndex, 0, 2)];
        preferences.Language = new[] { "System", "de", "en" }[Math.Clamp(LanguageIndex, 0, 2)];
        Apply();
        try { store.Save(preferences); SaveError = null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { SaveError = Text["SaveFailed"]; }
    }
    private void LanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != "Item[]") return;
        foreach (var option in ThemeOptions.Concat(LanguageOptions)) option.Refresh();
    }
    public void Dispose() => Text.PropertyChanged -= LanguageChanged;
    public void Apply()
    {
        Text.SetLanguage(preferences.Language);
        if (Application.Current is { } app)
            app.RequestedThemeVariant = preferences.Theme switch
            {
                "Light" => ThemeVariant.Light,
                "Dark" => ThemeVariant.Dark,
                _ => ThemeVariant.Default
            };
    }
}
