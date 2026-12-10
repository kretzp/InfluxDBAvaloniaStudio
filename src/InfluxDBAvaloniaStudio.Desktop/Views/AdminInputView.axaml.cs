using Avalonia.Controls;
using Avalonia.Data;
using InfluxDBAvaloniaStudio.Desktop.ViewModels.Administration;

namespace InfluxDBAvaloniaStudio.Desktop.Views;

public partial class AdminInputView : UserControl
{
    public AdminInputView() { InitializeComponent(); DataContextChanged += (_, _) => BuildInput(); }
    private void BuildInput()
    {
        if (DataContext is not AdminInput input) { InputHost.Content = null; return; }
        if (input.IsBoolean)
        {
            var check = new CheckBox(); check.Bind(CheckBox.IsCheckedProperty, new Binding(nameof(AdminInput.BooleanValue)) { Mode = BindingMode.TwoWay }); InputHost.Content = check;
        }
        else if (input.IsChoice)
        {
            var choice = new ComboBox { ItemsSource = input.Options, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
            choice.Bind(ComboBox.SelectedItemProperty, new Binding(nameof(AdminInput.Value)) { Mode = BindingMode.TwoWay }); InputHost.Content = choice;
        }
        else
        {
            var text = new TextBox { AcceptsReturn = input.IsMultiline, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
            if (input.IsSecret) text.PasswordChar = '●';
            if (input.IsMultiline) { text.MinHeight = 90; text.MaxHeight = 170; }
            text.Bind(TextBox.TextProperty, new Binding(nameof(AdminInput.Value)) { Mode = BindingMode.TwoWay }); InputHost.Content = text;
        }
    }
}
