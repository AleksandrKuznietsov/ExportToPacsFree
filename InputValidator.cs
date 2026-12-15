using System.ComponentModel.DataAnnotations;
using System.Net;

namespace ExportToPacsFree;

// Проверка полей сервера. Текст ошибки показывается под полем
public static class InputValidator
{
    // VR "AE": от 1 до 16 печатных символов ASCII без обратной косой черты
    public static ValidationResult? ValidateAet(string? value, ValidationContext _)
    {
        var aet = value?.Trim() ?? "";
        if (aet == "") return new("AE Title is required");
        if (aet.Length > 16) return new("No more than 16 characters");
        if (aet.Any(c => c is < ' ' or > '~' or '\\')) return new("Only Latin letters, digits and signs except \\");
        return ValidationResult.Success;
    }

    public static ValidationResult? ValidateHost(string? value, ValidationContext _)
    {
        var host = NormalizeHost(value);
        if (host == "") return new("Host is required");

        // 192.168.1 и 300.1.1.1 - это ошибка в IP-адресе, а не имя хоста
        var valid = host.All(c => char.IsAsciiDigit(c) || c == '.')
            ? host.Split('.').Length == 4 && IPAddress.TryParse(host, out IPAddress? _)
            : Uri.CheckHostName(host) != UriHostNameType.Unknown;
        return valid ? ValidationResult.Success : new("Incorrect IP address or host name");
    }

    public static ValidationResult? ValidatePort(string? value, ValidationContext _) =>
        AppSettings.TryParsePort(value, out int _) ? ValidationResult.Success : new("A number from 1 to 65535");

    // Адрес IPv6 можно вводить и в квадратных скобках
    public static string NormalizeHost(string? value) => value?.Trim().Trim('[', ']') ?? "";
}
