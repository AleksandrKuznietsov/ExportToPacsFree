using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ExportToPacsFree;

// Строка таблицы файлов
public partial class DicomFileItem(DicomFileInfo info) : ObservableObject
{
    private static readonly IBrush SentBrush = Brush.Parse("#D7FFB4");
    private static readonly IBrush ErrorBrush = Brush.Parse("#FFD2D2");

    public string FilePath => info.Path;
    public string PatientName => info.PatientName;
    public string StudyDate => info.StudyDate;
    public string Modality => info.Modality;

    [ObservableProperty] public partial bool IsSelected { get; set; } = true;
    [ObservableProperty] public partial string Result { get; private set; } = "";
    [ObservableProperty] public partial IBrush? RowBrush { get; private set; }

    public void SetResult(SendResult result)
    {
        Result = result.Message;
        RowBrush = result.Success ? SentBrush : ErrorBrush;
        if (result.Success) IsSelected = false;   // файл с ошибкой остаётся отмеченным для повтора
    }
}
