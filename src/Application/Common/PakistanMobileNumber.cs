using System.Text.RegularExpressions;

namespace PakistanAccountingERP.Application.Common;

public static partial class PakistanMobileNumber
{
    public const string DisplayFormat = "+92 000 0000000";

    public static bool TryFormat(string? value, out string? formatted)
    {
        formatted = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var digits = DigitsOnly().Replace(value, string.Empty);
        if (digits.StartsWith("92", StringComparison.Ordinal) && digits.Length == 12)
        {
            digits = digits[2..];
        }
        else if (digits.StartsWith('0') && digits.Length == 11)
        {
            digits = digits[1..];
        }

        if (digits.Length != 10)
        {
            return false;
        }

        formatted = $"+92 {digits[..3]} {digits[3..]}";
        return true;
    }

    public static string ToWhatsAppDigits(string formatted)
    {
        var digits = DigitsOnly().Replace(formatted, string.Empty);
        return digits.StartsWith("92", StringComparison.Ordinal) ? digits : "92" + digits;
    }

    [GeneratedRegex(@"\D")]
    private static partial Regex DigitsOnly();
}
