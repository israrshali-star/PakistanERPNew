using System.Diagnostics;
using System.Text.Json;
using PakistanAccountingERP.Application.Common;

namespace PakistanAccountingERP.Web.Services;

public static class WhatsAppGroupLauncher
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static void Start(string groupName, string message, IReadOnlyList<string> mobiles)
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PakistanAccountingERP",
            "whatsapp-group");
        Directory.CreateDirectory(dir);

        var numbers = mobiles
            .Select(PakistanMobileNumber.ToWhatsAppDigits)
            .Where(number => number.Length == 12 && number.StartsWith("923", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        File.WriteAllText(
            Path.Combine(dir, "job.json"),
            JsonSerializer.Serialize(new { groupName, message, numbers }, JsonOptions));
        File.WriteAllText(
            Path.Combine(dir, "status.json"),
            JsonSerializer.Serialize(new { state = "starting", count = numbers.Count }, JsonOptions));

        StopExisting();

        var node = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs", "node.exe");
        if (!File.Exists(node))
        {
            File.WriteAllText(
                Path.Combine(dir, "status.json"),
                JsonSerializer.Serialize(new { state = "failed", message = "WhatsApp helper is not installed on this computer." }, JsonOptions));
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = node,
            Arguments = "create-elastic-group.mjs",
            WorkingDirectory = dir,
            CreateNoWindow = true,
            UseShellExecute = false
        });
    }

    public static string? ReadStatus()
    {
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PakistanAccountingERP",
            "whatsapp-group",
            "status.json");
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    private static void StopExisting()
    {
        try
        {
            using var stop = Process.Start(new ProcessStartInfo
            {
                FileName = "powershell",
                Arguments = "-NoProfile -Command \"Get-CimInstance Win32_Process -Filter \\\"Name='node.exe'\\\" | Where-Object { $_.CommandLine -like '*create-elastic-group.mjs*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }\"",
                CreateNoWindow = true,
                UseShellExecute = false
            });
            stop?.WaitForExit(8000);
        }
        catch
        {
            // A previous helper can keep running; the new one still starts.
        }
    }
}
