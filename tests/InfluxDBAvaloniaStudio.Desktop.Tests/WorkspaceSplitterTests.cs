using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using InfluxDBAvaloniaStudio.Desktop.Services;
using InfluxDBAvaloniaStudio.Desktop.ViewModels;
using InfluxDBAvaloniaStudio.Desktop.Views;
using Xunit;

namespace InfluxDBAvaloniaStudio.Desktop.Tests;

public sealed class WorkspaceSplitterTests
{
    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Dragging_separator_resizes_both_panes_and_respects_minimum_widths(string theme)
    {
        using var main = new MainViewModel(new AppearanceService(new Preferences { Theme = theme }, new PreferencesStore()));
        main.Appearance.Apply();
        var window = new MainWindow { DataContext = main, Width = 1050, Height = 700 };
        window.Show(); Dispatcher.UIThread.RunJobs();
        try
        {
            var grid = window.FindControl<Grid>("WorkspaceGrid")!;
            var splitter = window.FindControl<GridSplitter>("WorkspaceSplitter")!;
            var before = grid.ColumnDefinitions[0].ActualWidth;
            var rightBefore = grid.ColumnDefinitions[2].ActualWidth;
            void Drag(double distance)
            {
                var point = splitter.TranslatePoint(new Point(splitter.Bounds.Width / 2, splitter.Bounds.Height / 2), window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseMove(point.WithX(point.X + distance));
                window.MouseUp(point.WithX(point.X + distance), MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
            }
            Drag(100);
            Assert.True(grid.ColumnDefinitions[0].ActualWidth > before + 50);
            Assert.True(grid.ColumnDefinitions[2].ActualWidth < rightBefore - 50);
            Drag(-1000);
            Assert.True(grid.ColumnDefinitions[0].ActualWidth >= 260);
            Drag(1000);
            Assert.True(grid.ColumnDefinitions[2].ActualWidth >= 420);
        }
        finally { window.Close(); }
    }
}
