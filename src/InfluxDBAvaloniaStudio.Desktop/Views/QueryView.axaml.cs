using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using AvaloniaEdit.Highlighting;
using CymaticLabs.InfluxDB.Data;
using InfluxDBAvaloniaStudio.Desktop.Services;
using InfluxDBAvaloniaStudio.Desktop.ViewModels;

namespace InfluxDBAvaloniaStudio.Desktop.Views;

public partial class QueryView : UserControl
{
    private QueryTabViewModel? model;
    public QueryView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => BindModel();
        AttachedToVisualTree += (_, _) => BindModel();
        DetachedFromVisualTree += (_, _) => UnbindModel();
        Editor.TextChanged += (_, _) => { if (model is not null) model.QueryText = Editor.Text; };
        ActualThemeVariantChanged += (_, _) => UpdateHighlighting();
    }
    private void UnbindModel()
    {
        if (model is not null) model.PropertyChanged -= ModelChanged;
        model = null;
    }
    private void BindModel()
    {
        UnbindModel(); model = DataContext as QueryTabViewModel;
        if (model is null) return;
        Editor.Text = model.QueryText;
        model.PropertyChanged += ModelChanged;
        UpdateHighlighting();
        RenderTable();
    }
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QueryTabViewModel.SelectedTable)) RenderTable();
        else if (e.PropertyName == nameof(QueryTabViewModel.Search)) ApplySearch();
        else if (e.PropertyName == nameof(QueryTabViewModel.SelectedLanguage)) UpdateHighlighting();
    }
    private void UpdateHighlighting()
    {
        if (model is not null) Editor.SyntaxHighlighting = QueryHighlighting.Create(model.SelectedLanguage, ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark);
    }
    private void RenderTable()
    {
        ResultsGrid.ItemsSource = Array.Empty<ResultRow>(); ResultsGrid.Columns.Clear();
        if (model?.SelectedTable is not { } table) return;
        for (var i = 0; i < table.Columns.Count; i++)
        {
            ResultsGrid.Columns.Add(new DataGridTextColumn
            {
                Header = table.Columns[i].ExportName,
                CanUserSort = true,
                Binding = new Binding($"[{i}]"),
                SortMemberPath = $"[{i}]",
                CustomSortComparer = new ResultRowComparer(i),
                Width = new DataGridLength(table.Columns[i].Kind == QueryValueKind.Timestamp ? 320 : 180)
            });
        }
        ApplySearch();
    }
    private void ApplySearch()
    {
        if (model?.SelectedTable is not { } table) { ResultsGrid.ItemsSource = Array.Empty<ResultRow>(); return; }
        var search = model.Search;
        ResultsGrid.ItemsSource = table.PreviewRows
            .Where(row => string.IsNullOrEmpty(search) || row.Any(value => value.Format().Contains(search, StringComparison.CurrentCultureIgnoreCase)))
            .Select(row => new ResultRow(row)).ToArray();
    }
    private void CloseTab(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.DataContext is MainViewModel main) main.CloseTabCommand.Execute(model);
    }
    private async void ExportCsv(object? sender, RoutedEventArgs e) => await ExportAsync(true);
    private async void ExportJson(object? sender, RoutedEventArgs e) => await ExportAsync(false);
    private async Task ExportAsync(bool csv)
    {
        if (model is not { CanExport: true } tab || TopLevel.GetTopLevel(this) is not { } top) return;
        try
        {
            var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = tab.Text[csv ? "ExportCsv" : "ExportJson"],
                SuggestedFileName = csv ? "results.csv" : "results.json",
                DefaultExtension = csv ? "csv" : "json",
                ShowOverwritePrompt = true,
                FileTypeChoices = [new FilePickerFileType(csv ? "CSV" : "JSON") { Patterns = [csv ? "*.csv" : "*.json"] }]
            });
            if (file is not null)
            {
                var path = file.TryGetLocalPath() ?? throw new IOException("A local export path is required.");
                await tab.ExportAsync(path, csv);
            }
        }
        catch (Exception ex) { tab.Message.Set("Error", ErrorText.Safe(ex, tab.Session.Connection.Token, tab.Session.Connection.Password)); }
    }
}

public sealed class ResultRow(IReadOnlyList<QueryValue> values)
{
    public QueryValue Cell(int index) => values[index];
    public object? this[int index] => values[index].Kind == QueryValueKind.Timestamp ? values[index].Format() : values[index].Value;
}




internal sealed class ResultRowComparer(int column) : System.Collections.IComparer
{
    public int Compare(object? x, object? y) => QueryValueComparer.Instance.Compare((x as ResultRow)?.Cell(column), (y as ResultRow)?.Cell(column));
}
