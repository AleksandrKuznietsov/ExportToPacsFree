using System.Globalization;
using System.Xml.Linq;

namespace ExportToPacsFree;

// Настройки программы. Формат config.xml такой же, как в версии 1.x
public class AppSettings
{
    public string LocalAet { get; set; } = "LOCALAET";
    public string RemoteAet { get; set; } = "REMOTEAET";
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 5678;
    public string LastFolder { get; set; } = "";

    // Windows: %AppData%\ExportToPacsFree, Linux: ~/.config/ExportToPacsFree
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create),
        "ExportToPacsFree", "config.xml");

    // Если файла нет или он повреждён, возвращаются значения по умолчанию
    public static AppSettings Load(string path, Action<string> log)
    {
        var settings = new AppSettings();
        if (!File.Exists(path)) return settings;

        try
        {
            var xml = XDocument.Load(path).Element("configuration")?.Element("Setting");
            if (xml == null)
            {
                log($"No settings found in {path}, default values are used");
                return settings;
            }

            settings.LocalAet = xml.Element("localAETitle")?.Value ?? settings.LocalAet;
            settings.RemoteAet = xml.Element("aetPacs")?.Value ?? settings.RemoteAet;
            settings.Host = xml.Element("ipPacs")?.Value ?? settings.Host;
            settings.LastFolder = xml.Element("lastFolder")?.Value ?? settings.LastFolder;
            if (TryParsePort(xml.Element("portPacs")?.Value, out var port))
                settings.Port = port;
        }
        catch (Exception ex)
        {
            log($"Error loading settings, default values are used: {ex.Message}");
        }
        return settings;
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        new XDocument(
            new XElement("configuration",
                new XElement("Setting",
                    new XElement("localAETitle", LocalAet),
                    new XElement("aetPacs", RemoteAet),
                    new XElement("ipPacs", Host),
                    new XElement("portPacs", Port),
                    new XElement("lastFolder", LastFolder)))).Save(path);
    }

    public static bool TryParsePort(string? text, out int port) =>
        int.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port)
        && port is >= 1 and <= 65535;
}
