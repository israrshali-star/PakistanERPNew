using System.Text.Json;
using PakistanAccountingERP.Application.Common;

namespace PakistanAccountingERP.Web.Services;

public static class WhatsAppSentStore
{
    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static IReadOnlyList<string> GetNumbers()
    {
        lock (Gate)
        {
            return ReadUnlocked().Keys.OrderBy(number => number, StringComparer.Ordinal).ToList();
        }
    }

    public static void AddNumbers(IEnumerable<string> mobiles)
    {
        lock (Gate)
        {
            var sent = ReadUnlocked();
            var changed = false;
            foreach (var mobile in mobiles)
            {
                var digits = PakistanMobileNumber.ToWhatsAppDigits(mobile ?? string.Empty);
                if (digits.StartsWith("920", StringComparison.Ordinal) && digits.Length == 13)
                {
                    digits = "92" + digits[3..];
                }
                if (digits.Length == 12 && digits.StartsWith("923", StringComparison.Ordinal) && sent.TryAdd(digits, true))
                {
                    changed = true;
                }
            }

            if (changed)
            {
                WriteUnlocked(sent);
            }
        }
    }

    private static Dictionary<string, bool> ReadUnlocked()
    {
        var path = StorePath();
        if (!File.Exists(path))
        {
            return new Dictionary<string, bool>(StringComparer.Ordinal);
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(path));
            return parsed is null
                ? new Dictionary<string, bool>(StringComparer.Ordinal)
                : new Dictionary<string, bool>(parsed, StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            return new Dictionary<string, bool>(StringComparer.Ordinal);
        }
    }

    private static void WriteUnlocked(Dictionary<string, bool> sent)
    {
        var path = StorePath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(sent, JsonOptions));
    }

    private static string StorePath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PakistanAccountingERP",
            "whatsapp-sent-company3.json");
}
