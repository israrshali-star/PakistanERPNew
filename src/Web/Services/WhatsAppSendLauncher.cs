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

        var script = Path.Combine(dir, "send-one-by-one.ps1");
        if (!File.Exists(script))
        {
            WriteFailed(dir, "WhatsApp send helper is missing on this computer.");
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = "powershell",
            Arguments = "-NoProfile -STA -ExecutionPolicy Bypass -File send-one-by-one.ps1",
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

    public static object ReadConnection()
    {
        var dir = HelperDirectory();
        Directory.CreateDirectory(dir);
        CopyHelper(dir);
        var script = Path.Combine(dir, "send-one-by-one.ps1");
        if (!File.Exists(script))
        {
            return new { channel = "none", ready = false, message = "WhatsApp send helper is missing on this computer." };
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "powershell",
                Arguments = "-NoProfile -STA -ExecutionPolicy Bypass -File send-one-by-one.ps1 -Check",
                WorkingDirectory = dir,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (process is null)
            {
                return new { channel = "none", ready = false, message = "Could not check the WhatsApp connection." };
            }

            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(15000);
            if (string.IsNullOrWhiteSpace(output))
            {
                return new { channel = "none", ready = false, message = "Connect WhatsApp Web or open the WhatsApp app, then send again." };
            }

            using var document = JsonDocument.Parse(output);
            var root = document.RootElement;
            return new
            {
                channel = root.TryGetProperty("channel", out var channel) ? channel.GetString() : "none",
                ready = root.TryGetProperty("ready", out var ready) && ready.ValueKind == JsonValueKind.True,
                message = root.TryGetProperty("message", out var message) ? message.GetString() : null
            };
        }
        catch
        {
            return new { channel = "none", ready = false, message = "Could not check the WhatsApp connection." };
        }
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
        var source = Path.Combine(AppContext.BaseDirectory, "WhatsApp", "send-one-by-one.ps1");
        if (File.Exists(source))
        {
            File.Copy(source, Path.Combine(dir, "send-one-by-one.ps1"), overwrite: true);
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
                Arguments = "-NoProfile -Command \"Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -like '*send-one-by-one.ps1*' -or $_.CommandLine -like '*send-one-by-one.mjs*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }\"",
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
