using System.Collections.ObjectModel;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ExportToPacsFree;

public partial class MainViewModel : ObservableValidator
{
    private const int MaxLogLength = 50_000;

    private readonly string _settingsPath;
    private readonly AppSettings _settings;
    private bool _selectingAll;

    public MainViewModel(string settingsPath)
    {
        _settingsPath = settingsPath;
        _settings = AppSettings.Load(settingsPath, AddLog);
        LocalAet = _settings.LocalAet;
        RemoteAet = _settings.RemoteAet;
        Host = _settings.Host;
        Port = _settings.Port.ToString();

        ErrorsChanged += (_, _) =>
        {
            EchoCommand.NotifyCanExecuteChanged();
            SendCommand.NotifyCanExecuteChanged();
        };
        ValidateAllProperties();
    }

    [ObservableProperty]
    [NotifyDataErrorInfo]
    [CustomValidation(typeof(InputValidator), nameof(InputValidator.ValidateAet))]
    public partial string LocalAet { get; set; }

    [ObservableProperty]
    [NotifyDataErrorInfo]
    [CustomValidation(typeof(InputValidator), nameof(InputValidator.ValidateAet))]
    public partial string RemoteAet { get; set; }

    [ObservableProperty]
    [NotifyDataErrorInfo]
    [CustomValidation(typeof(InputValidator), nameof(InputValidator.ValidateHost))]
    public partial string Host { get; set; }

    [ObservableProperty]
    [NotifyDataErrorInfo]
    [CustomValidation(typeof(InputValidator), nameof(InputValidator.ValidatePort))]
    public partial string Port { get; set; }


    [ObservableProperty] public partial string Status { get; private set; } = "";
    [ObservableProperty] public partial IBrush StatusBrush { get; private set; } = Brushes.Black;
    [ObservableProperty] public partial string LogText { get; private set; } = "";

    [ObservableProperty] public partial ObservableCollection<DicomFileItem> Files { get; private set; } = [];
    [ObservableProperty] public partial int SelectedCount { get; private set; }
    [ObservableProperty] public partial int TransferredCount { get; private set; }

    // Прогресс-бар; IsWaiting - длительность неизвестна (чтение файлов, ответ на Echo)
    [ObservableProperty] public partial int ProgressValue { get; private set; }
    [ObservableProperty] public partial int ProgressMaximum { get; private set; } = 1;
    [ObservableProperty] public partial bool IsWaiting { get; private set; }

    // Идёт поиск файлов, Echo или отправка: кнопки и поля сервера недоступны
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EchoCommand), nameof(SendCommand))]
    public partial bool IsBusy { get; private set; }

    public bool IsSending { get; private set; }

    public string LastFolder => _settings.LastFolder;

    // Флажок в заголовке таблицы; null - отмечена только часть файлов
    public bool? AllSelected
    {
        get => SelectedCount == 0 ? false : SelectedCount == Files.Count ? true : null;
        set
        {
            _selectingAll = true;
            foreach (var file in Files) file.IsSelected = value == true;
            _selectingAll = false;
            UpdateSelection();
        }
    }

    public Task LoadFilesAsync(IReadOnlyList<string> paths)
    {
        _settings.LastFolder = Path.GetDirectoryName(paths[0]) ?? "";
        return LoadAsync(() => DicomScanner.ReadFiles(paths, AddLog));
    }

    public Task LoadFolderAsync(string folder)
    {
        _settings.LastFolder = folder;
        return LoadAsync(() => DicomScanner.ScanFolder(folder, AddLog));
    }

    private async Task LoadAsync(Func<List<DicomFileInfo>> read)
    {
        if (IsBusy) return;   // пока был открыт диалог выбора, могла начаться отправка
        IsBusy = IsWaiting = true;
        try
        {
            SetFiles([]);
            TransferredCount = ProgressValue = 0;
            SetStatus("Reading files...", Brushes.Black);
            SetFiles(await Task.Run(read));
            SetStatus("", Brushes.Black);
            AddLog($"DICOM files found: {Files.Count}");
        }
        catch (Exception ex)
        {
            SetStatus("Error reading files", Brushes.Red);
            AddLog($"Error reading files: {ex.Message}");
        }
        finally { IsBusy = IsWaiting = false; }
    }

    private void SetFiles(List<DicomFileInfo> infos)
    {
        var items = infos.Select(info => new DicomFileItem(info)).ToList();
        foreach (var item in items) item.PropertyChanged += OnFileChanged;
        Files = new ObservableCollection<DicomFileItem>(items);
        UpdateSelection();
    }

    private void OnFileChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DicomFileItem.IsSelected) && !_selectingAll) UpdateSelection();
    }

    private void UpdateSelection()
    {
        SelectedCount = Files.Count(f => f.IsSelected);
        OnPropertyChanged(nameof(AllSelected));
        SendCommand.NotifyCanExecuteChanged();
    }

    private bool CanEcho() => !IsBusy && !HasErrors;

    [RelayCommand(CanExecute = nameof(CanEcho))]
    private async Task EchoAsync()
    {
        IsBusy = true;
        try { await CheckServerAsync(GetServer()); }
        finally { IsBusy = false; }
    }

    private bool CanSend() => !IsBusy && !HasErrors && SelectedCount > 0;

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        IsBusy = IsSending = true;
        try
        {
            var server = GetServer();
            TransferredCount = ProgressValue = 0;
            // Если сервер недоступен, отправлять файлы нет смысла
            if (!await CheckServerAsync(server)) return;

            for (var i = 0; i < Files.Count; i++)
            {
                // Отметки можно менять и во время отправки, поэтому остаток считаем каждый раз
                ProgressMaximum = Math.Max(1, ProgressValue + Files.Skip(i).Count(f => f.IsSelected));
                var file = Files[i];
                if (!file.IsSelected) continue;

                AddLog($"Sending: {file.PatientName}, {file.FilePath}");
                var result = await Task.Run(() => DicomSender.StoreAsync(server, file.FilePath));
                file.SetResult(result);
                if (result.Success) TransferredCount++;
                ProgressValue++;
                if (result.Success) AddLog($"Sent: {result.Message}");
                else AddLog($"ERROR: {result.Message}", result.Details);
            }
        }
        finally { IsBusy = IsSending = false; }
    }

    private async Task<bool> CheckServerAsync(PacsServer server)
    {
        SetStatus("Wait...", Brushes.Black);
        AddLog($"Echo: {server.LocalAet} -> {server.RemoteAet}, {server.Host}:{server.Port}");
        IsWaiting = true;
        var result = await Task.Run(() => DicomSender.EchoAsync(server));
        IsWaiting = false;
        SetStatus(result.Message, result.Success ? Brushes.Green : Brushes.Red);
        AddLog($"Echo {(result.Success ? "result" : "failed")}: {result.Message}", result.Details);
        return result.Success;
    }

    // Вызывается, только когда все поля прошли проверку
    private PacsServer GetServer() =>
        new(LocalAet.Trim(), RemoteAet.Trim(), InputValidator.NormalizeHost(Host), int.Parse(Port.Trim()));

    private void SetStatus(string text, IBrush brush)
    {
        Status = text;
        StatusBrush = brush;
    }

    public void SaveSettings()
    {
        _settings.LocalAet = (LocalAet ?? "").Trim();
        _settings.RemoteAet = (RemoteAet ?? "").Trim();
        _settings.Host = (Host ?? "").Trim();
        if (AppSettings.TryParsePort(Port, out var port)) _settings.Port = port;   // иначе остаётся прежний порт
        _settings.Save(_settingsPath);
    }

    // Может вызываться из фонового потока
    private void AddLog(string message) => AddLog(message, "");

    private void AddLog(string message, string details)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => AddLog(message, details));
            return;
        }
        if (details != "") message += "\n    " + details.Trim().Replace("\n", "\n    ");
        var text = $"{LogText}{DateTime.Now:HH:mm:ss.fff} | {message}\n";
        if (text.Length > MaxLogLength)   // оставляем только последние записи
            text = text[(text.IndexOf('\n', text.Length - MaxLogLength / 2) + 1)..];
        LogText = text;
    }
}
