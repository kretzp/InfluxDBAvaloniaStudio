using System.Globalization;
using System.Reflection;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;

namespace InfluxDBAvaloniaStudio.Desktop.Services;

public sealed class Localizer : ObservableObject
{
    public static Localizer Current { get; } = new();
    private readonly Dictionary<string, Dictionary<string, string>> resources = new();
    public CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en");
    public string this[string key] => resources[Culture.TwoLetterISOLanguageName].GetValueOrDefault(key, key);

    private Localizer()
    {
        foreach (var language in new[] { "en", "de" })
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(
                $"InfluxDBAvaloniaStudio.Desktop.Resources.{language}.json")!;
            resources[language] = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
        }
        if (!resources["en"].Keys.Order().SequenceEqual(resources["de"].Keys.Order()))
            throw new InvalidDataException("Localization resource keys do not match.");
    }

    public void SetLanguage(string choice)
    {
        var language = choice == "System" ? CultureInfo.InstalledUICulture.TwoLetterISOLanguageName : choice;
        Culture = CultureInfo.GetCultureInfo(language == "de" ? "de-DE" : "en-US");
        CultureInfo.CurrentCulture = Culture;
        CultureInfo.CurrentUICulture = Culture;
        CultureInfo.DefaultThreadCurrentCulture = Culture;
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
        OnPropertyChanged("Item[]");
        OnPropertyChanged(nameof(Culture));
    }
}
