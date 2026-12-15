using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ExportToPacsFree;

// Вопрос "Yes / No": в Avalonia нет готового MessageBox
public partial class ConfirmWindow : Window
{
    public ConfirmWindow() => InitializeComponent();

    public ConfirmWindow(string message) : this() => MessageText.Text = message;

    private void OnYesClick(object? sender, RoutedEventArgs e) => Close(true);

    private void OnNoClick(object? sender, RoutedEventArgs e) => Close(false);
}
