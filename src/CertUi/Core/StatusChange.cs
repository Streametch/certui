using System;
using System.Collections.Generic;
using System.Globalization;

namespace CertUi.Core
{
    public static class AutoCheckInterval
    {
        public const int MinMinutes = 1;
        public const int MaxMinutes = 60;
        public const int DefaultMinutes = 1;

        public static int Clamp(int value)
        {
            if (value < MinMinutes)
            {
                return MinMinutes;
            }
            if (value > MaxMinutes)
            {
                return MaxMinutes;
            }
            return value;
        }

        public static int ParseOrDefault(string text)
        {
            int parsed;
            if (int.TryParse(
                (text ?? "").Trim(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out parsed))
            {
                return Clamp(parsed);
            }
            return DefaultMinutes;
        }
    }

    public static class AutoCheckStatus
    {
        public static string FormatCountdown(TimeSpan remaining)
        {
            if (remaining < TimeSpan.Zero)
            {
                remaining = TimeSpan.Zero;
            }
            int totalSeconds = (int)Math.Ceiling(remaining.TotalSeconds);
            int minutes = totalSeconds / 60;
            int seconds = totalSeconds % 60;
            return minutes.ToString("00", CultureInfo.InvariantCulture)
                + ":" + seconds.ToString("00", CultureInfo.InvariantCulture);
        }

        public static string BuildStatusLine(string summary, bool autoEnabled, TimeSpan? remaining)
        {
            string text = summary ?? "";
            if (autoEnabled && remaining.HasValue)
            {
                text += " · Следующая проверка через " + FormatCountdown(remaining.Value);
            }
            return text;
        }
    }

    public sealed class StatusChangeEntry
    {
        public DateTimeOffset Timestamp { get; set; }
        public string Host { get; set; }
        public int Port { get; set; }
        public string OldStatus { get; set; }
        public string NewStatus { get; set; }

        public string TimeText
        {
            get
            {
                return Timestamp.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            }
        }

        public string TargetText
        {
            get
            {
                return (Host ?? "") + ":" + Port.ToString(CultureInfo.InvariantCulture);
            }
        }

        public string TransitionText
        {
            get
            {
                return (OldStatus ?? "") + " → " + (NewStatus ?? "");
            }
        }
    }

    public static class StatusChangeTracker
    {
        public static Dictionary<string, string> Snapshot(IEnumerable<ProbeResult> results)
        {
            var snapshot = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (results == null)
            {
                return snapshot;
            }
            foreach (ProbeResult result in results)
            {
                if (result == null)
                {
                    continue;
                }
                snapshot[Key(result.Host, result.Port)] = Classification.StatusText(result);
            }
            return snapshot;
        }

        public static List<StatusChangeEntry> Detect(
            IReadOnlyDictionary<string, string> previous,
            IEnumerable<ProbeResult> results,
            DateTimeOffset timestamp)
        {
            var changes = new List<StatusChangeEntry>();
            if (previous == null || results == null)
            {
                return changes;
            }

            foreach (ProbeResult result in results)
            {
                if (result == null)
                {
                    continue;
                }
                string oldStatus;
                if (!previous.TryGetValue(Key(result.Host, result.Port), out oldStatus))
                {
                    continue;
                }
                string newStatus = Classification.StatusText(result);
                if (!string.Equals(oldStatus, newStatus, StringComparison.Ordinal))
                {
                    changes.Add(new StatusChangeEntry
                    {
                        Timestamp = timestamp,
                        Host = result.Host,
                        Port = result.Port,
                        OldStatus = oldStatus,
                        NewStatus = newStatus,
                    });
                }
            }

            changes.Sort((a, b) =>
            {
                int hostCompare = string.Compare(a.Host, b.Host, StringComparison.OrdinalIgnoreCase);
                return hostCompare != 0 ? hostCompare : a.Port.CompareTo(b.Port);
            });
            return changes;
        }

        private static string Key(string host, int port)
        {
            return (host ?? "") + ":" + port.ToString(CultureInfo.InvariantCulture);
        }
    }
}
