using System.Globalization;
using FellowOakDicom;

namespace ExportToPacsFree;

public record DicomFileInfo(string Path, string PatientName, string StudyDate, string Modality);

// Поиск DICOM-файлов и чтение данных для таблицы.
// Вызывать через Task.Run, чтобы окно не замирало
public static class DicomScanner
{
    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,                       // папка без прав не прерывает поиск
        AttributesToSkip = FileAttributes.ReparsePoint   // не ходить по симлинкам, иначе возможен цикл
    };

    public static List<DicomFileInfo> ScanFolder(string folder, Action<string> log) =>
        ReadFiles(Directory.EnumerateFiles(folder, "*", Options).Order(StringComparer.Ordinal), log);

    public static List<DicomFileInfo> ReadFiles(IEnumerable<string> paths, Action<string> log)
    {
        var result = new List<DicomFileInfo>();
        foreach (var path in paths)
        {
            try
            {
                if (!DicomFile.HasValidHeader(path)) continue;
                var file = DicomFile.Open(path);
                if (file.FileMetaInfo.MediaStorageSOPClassUID == DicomUID.MediaStorageDirectoryStorage)
                    continue;   // DICOMDIR - это оглавление диска, а не снимок

                var ds = file.Dataset;
                var date = ds.GetSingleValueOrDefault(DicomTag.StudyDate, "");
                if (DateTime.TryParseExact(date, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    date = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

                result.Add(new DicomFileInfo(path,
                    ds.GetSingleValueOrDefault(DicomTag.PatientName, ""), date,
                    ds.GetSingleValueOrDefault(DicomTag.Modality, "OT")));
            }
            catch (Exception ex)
            {
                log($"Skipped {path}: {ex.Message}");
            }
        }
        return result;
    }
}
