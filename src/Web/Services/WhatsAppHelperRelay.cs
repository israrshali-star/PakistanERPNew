using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;

namespace PakistanAccountingERP.Web.Services;

public static class WhatsAppHelperRelay
{
    private static readonly ConcurrentDictionary<string, HelperSession> SessionsByToken = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, string> TokenByUser = new(StringComparer.Ordinal);
    private static readonly TimeSpan HelperFreshFor = TimeSpan.FromSeconds(45);
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static string IssueToken(string userId)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var session = new HelperSession { UserId = userId, Token = token };
        if (TokenByUser.TryGetValue(userId, out var previous))
        {
            SessionsByToken.TryRemove(previous, out _);
        }

        TokenByUser[userId] = token;
        SessionsByToken[token] = session;
        return token;
    }

    public static bool TryHeartbeat(string? token, string connectionJson)
    {
        if (!TryGetSession(token, out var session))
        {
            return false;
        }

        lock (session.Gate)
        {
            session.LastSeenUtc = DateTime.UtcNow;
            session.ConnectionJson = string.IsNullOrWhiteSpace(connectionJson) ? session.ConnectionJson : connectionJson;
        }

        return true;
    }

    public static bool TrySaveStatus(string? token, string statusJson)
    {
        if (!TryGetSession(token, out var session))
        {
            return false;
        }

        lock (session.Gate)
        {
            session.LastSeenUtc = DateTime.UtcNow;
            session.StatusJson = string.IsNullOrWhiteSpace(statusJson) ? session.StatusJson : statusJson;
        }

        return true;
    }

    public static object? TakeJob(string? token)
    {
        if (!TryGetSession(token, out var session))
        {
            return null;
        }

        lock (session.Gate)
        {
            session.LastSeenUtc = DateTime.UtcNow;
            if (session.PendingMessage is null || session.PendingNumbers is null)
            {
                return new { pending = false };
            }

            var job = new
            {
                pending = true,
                message = session.PendingMessage,
                numbers = session.PendingNumbers
            };
            session.PendingMessage = null;
            session.PendingNumbers = null;
            session.StatusJson = JsonSerializer.Serialize(new
            {
                state = "starting",
                sent = 0,
                failed = 0,
                total = job.numbers.Count
            });
            return job;
        }
    }

    public static object ReadConnection(string userId)
    {
        if (!TryGetUserSession(userId, out var session) || !IsFresh(session))
        {
            return new
            {
                helperSeen = false,
                ready = false,
                channel = "none",
                message = "Run Start WhatsApp helper on this computer, connect your phone, then try again."
            };
        }

        lock (session.Gate)
        {
            var ready = false;
            var channel = "none";
            var message = "WhatsApp helper is running on this computer.";
            if (!string.IsNullOrWhiteSpace(session.ConnectionJson))
            {
                try
                {
                    using var document = JsonDocument.Parse(session.ConnectionJson);
                    var root = document.RootElement;
                    ready = root.TryGetProperty("ready", out var readyValue) && readyValue.ValueKind == JsonValueKind.True;
                    channel = root.TryGetProperty("channel", out var channelValue) ? channelValue.GetString() ?? channel : channel;
                    message = root.TryGetProperty("message", out var messageValue) ? messageValue.GetString() ?? message : message;
                }
                catch (JsonException)
                {
                }
            }

            return new { helperSeen = true, ready, channel, message };
        }
    }

    public static bool QueueJob(string userId, string message, IReadOnlyList<string> numbers, out string error)
    {
        error = "";
        if (!TryGetUserSession(userId, out var session) || !IsFresh(session))
        {
            error = "Run Start WhatsApp helper on this computer, connect your phone, then send again.";
            return false;
        }

        lock (session.Gate)
        {
            if (IsSendRunning(session.StatusJson) || session.PendingNumbers is not null)
            {
                error = "WhatsApp is already sending. Wait until that send finishes.";
                return false;
            }

            session.PendingMessage = message;
            session.PendingNumbers = numbers.ToList();
            session.StatusJson = JsonSerializer.Serialize(new
            {
                state = "starting",
                sent = 0,
                failed = 0,
                total = numbers.Count,
                message = "Sending one by one through WhatsApp on this computer."
            });
            return true;
        }
    }

    public static string ReadStatus(string userId)
    {
        if (!TryGetUserSession(userId, out var session))
        {
            return """{"state":"idle"}""";
        }

        lock (session.Gate)
        {
            return string.IsNullOrWhiteSpace(session.StatusJson) ? """{"state":"idle"}""" : session.StatusJson;
        }
    }

    private static bool TryGetSession(string? token, out HelperSession session)
    {
        session = null!;
        return !string.IsNullOrWhiteSpace(token) && SessionsByToken.TryGetValue(token, out session!);
    }

    private static bool TryGetUserSession(string userId, out HelperSession session)
    {
        session = null!;
        return TokenByUser.TryGetValue(userId, out var token) && SessionsByToken.TryGetValue(token, out session!);
    }

    private static bool IsFresh(HelperSession session)
    {
        lock (session.Gate)
        {
            return session.LastSeenUtc != default && DateTime.UtcNow - session.LastSeenUtc <= HelperFreshFor;
        }
    }

    private static bool IsSendRunning(string? statusJson)
    {
        if (string.IsNullOrWhiteSpace(statusJson))
        {
            return false;
        }

        try
        {
            var status = JsonSerializer.Deserialize<StatusState>(statusJson, JsonOptions);
            return status?.State is "starting" or "sending" or "connected";
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private sealed class HelperSession
    {
        public object Gate { get; } = new();
        public string UserId { get; set; } = "";
        public string Token { get; set; } = "";
        public DateTime LastSeenUtc { get; set; }
        public string? ConnectionJson { get; set; }
        public string? StatusJson { get; set; }
        public string? PendingMessage { get; set; }
        public List<string>? PendingNumbers { get; set; }
    }

    private sealed class StatusState
    {
        public string? State { get; set; }
    }
}
