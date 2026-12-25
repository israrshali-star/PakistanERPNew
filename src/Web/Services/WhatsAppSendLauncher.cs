using System.Diagnostics;
using System.Text.Json;
using PakistanAccountingERP.Application.Common;

namespace PakistanAccountingERP.Web.Services;

public static class WhatsAppSendLauncher
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static void Start(string message, IReadOnlyList<string> mobiles)
    {
        var dir = HelperDirectory();
        Directory.CreateDirectory(dir);
        CopyHelper(dir);

        var numbers = mobiles
            .Select(PakistanMobileNumber.ToWhatsAppDigits)
            .Where(number => number.Length == 12 && number.StartsWith("923", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        File.WriteAllText(
            Path.Combine(dir, "send-job.json"),
            JsonSerializer.Serialize(new { message, numbers }, JsonOptions));
        File.WriteAllText(
            Path.Combine(dir, "send-status.json"),
            JsonSerializer.Serialize(new { state = "starting", sent = 0, failed = 0, total = numbers.Count }, JsonOptions));

        StopExisting();

        var node = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs", "node.exe");
        if (!File.Exists(node))
        {
            WriteFailed(dir, "WhatsApp helper is not installed on this computer.");
            return;
        }

        if (!File.Exists(Path.Combine(dir, "send-one-by-one.mjs")))
        {
            WriteFailed(dir, "WhatsApp send helper is missing on this computer.");
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = node,
            Arguments = "send-one-by-one.mjs",
            WorkingDirectory = dir,
            CreateNoWindow = true,
            UseShellExecute = false
        });
    }

    public static string? ReadStatus()
    {
        var path = Path.Combine(HelperDirectory(), "send-status.json");
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    public static bool IsRunning()
    {
        var status = ReadStatus();
        if (string.IsNullOrWhiteSpace(status))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(status);
            var state = document.RootElement.TryGetProperty("state", out var value) ? value.GetString() : null;
            return state is "starting" or "sending" or "connected";
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static void CopyHelper(string dir)
    {
        var source = Path.Combine(AppContext.BaseDirectory, "WhatsApp", "send-one-by-one.mjs");
        if (File.Exists(source))
        {
            File.Copy(source, Path.Combine(dir, "send-one-by-one.mjs"), overwrite: true);
        }
    }

    private static void WriteFailed(string dir, string message)
    {
        File.WriteAllText(
            Path.Combine(dir, "send-status.json"),
            JsonSerializer.Serialize(new { state = "failed", message }, JsonOptions));
    }

    private static string HelperDirectory() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PakistanAccountingERP",
            "whatsapp-group");

    private static void StopExisting()
    {
        try
        {
            using var stop = Process.Start(new ProcessStartInfo
            {
                FileName = "powershell",
                Arguments = "-NoProfile -Command \"Get-CimInstance Win32_Process -Filter \\\"Name='node.exe'\\\" | Where-Object { $_.CommandLine -like '*send-one-by-one.mjs*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }\"",
                CreateNoWindow = true,
                UseShellExecute = false
            });
            stop?.WaitForExit(8000);
        }
        catch
        {
            // A previous send can keep running; the new one still starts.
        }
    }
}
