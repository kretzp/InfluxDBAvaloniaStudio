using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace InfluxDBAvaloniaStudio.Desktop.Services;

public sealed class LocalizedStatus : ObservableObject, IDisposable
{
    private Func<Localizer, string> format = _ => "";
    public string Value => format(Localizer.Current);
    public LocalizedStatus() => Localizer.Current.PropertyChanged += LanguageChanged;
    public void Set(string key, string? detail = null) => Set(t => t[key] + (detail is null ? "" : ": " + detail));
    public void Set(Func<Localizer, string> value) { format = value; OnPropertyChanged(nameof(Value)); }
    private void LanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == "Item[]") OnPropertyChanged(nameof(Value));
    }
    public void Dispose() => Localizer.Current.PropertyChanged -= LanguageChanged;
}

public sealed class SelectionOption(string key, bool translate = true) : ObservableObject
{
    public string Label => translate ? Localizer.Current[key] : key;
    public void Refresh() => OnPropertyChanged(nameof(Label));
}
