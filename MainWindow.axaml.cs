using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace ExportToPacsFree;

public partial class MainWindow : Window
{
    private readonly MainViewModel _model;
    private bool _closeConfirmed;

    public MainWindow() : this(AppSettings.DefaultPath) { }

    public MainWindow(string settingsPath)
    {
        InitializeComponent();
        DataContext = _model = new MainViewModel(settingsPath);

        // Прокрутка лога к последней записи
        LogBox.TextChanged += (_, _) => LogBox.CaretIndex = LogBox.Text?.Length ?? 0;

        // В поле порта вводятся только цифры
        PortBox.AddHandler(TextInputEvent,
            (_, e) => e.Handled = e.Text?.All(char.IsAsciiDigit) == false, RoutingStrategies.Tunnel);
    }

    private async void OnFilesClick(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select DICOM files",
            AllowMultiple = true,
            SuggestedStartLocation = await GetLastFolderAsync()
        });
        var paths = files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count > 0) await _model.LoadFilesAsync(paths);
    }

    private async void OnFolderClick(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select a folder with DICOM files",
            SuggestedStartLocation = await GetLastFolderAsync()
        });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path) await _model.LoadFolderAsync(path);
    }

    private async Task<IStorageFolder?> GetLastFolderAsync() =>
        Directory.Exists(_model.LastFolder)
            ? await StorageProvider.TryGetFolderFromPathAsync(_model.LastFolder)
            : null;

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    // При закрытии сохраняем настройки. Вопрос задаём, только если идёт отправка или настройки не записались
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closeConfirmed) return;

        string? question = _model.IsSending ? "Files are being sent. Close the program?" : null;
        try { _model.SaveSettings(); }
        catch (Exception ex) { question = $"Error saving settings: {ex.Message}\nClose the program?"; }

        if (question == null || e.CloseReason == WindowCloseReason.OSShutdown) return;
        e.Cancel = true;
        ConfirmClose(question);
    }

    private async void ConfirmClose(string question)
    {
        if (!await new ConfirmWindow(question).ShowDialog<bool>(this)) return;
        _closeConfirmed = true;
        Close();
    }
}
