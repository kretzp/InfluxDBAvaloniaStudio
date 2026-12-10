using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using InfluxDBAvaloniaStudio.Desktop.Services;
using InfluxDBAvaloniaStudio.Desktop.ViewModels;
using InfluxDBAvaloniaStudio.Desktop.Views;

namespace InfluxDBAvaloniaStudio.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = new PreferencesStore();
            var preferences = settings.Load();
            var appearance = new AppearanceService(preferences, settings);
            appearance.Apply();
            var model = new MainViewModel(appearance, Services.Profiles.ProfileRepository.CreateDefault());
            desktop.MainWindow = new MainWindow { DataContext = model };
            desktop.Exit += (_, _) => model.Dispose();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
