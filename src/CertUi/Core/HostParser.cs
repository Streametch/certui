using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace CertUi.Core
{
    public static class HostParser
    {
        public static string NormalizeHost(string raw)
        {
            if (raw == null)
            {
                return null;
            }

            string value = raw.Trim().ToLowerInvariant();
            if (value.Length == 0)
            {
                return null;
            }

            int scheme = value.IndexOf("://", StringComparison.Ordinal);
            if (scheme >= 0)
            {
                value = value.Substring(scheme + 3);
                int cut = value.IndexOfAny(new[] { '/', '?', '#' });
                if (cut >= 0)
                {
                    value = value.Substring(0, cut);
                }
                if (value.Length == 0)
                {
                    return null;
                }
            }
            else if (value.IndexOf('/') >= 0)
            {
                return null;
            }

            if (value.Length == 0)
            {
                return null;
            }

            if (value[0] == '[')
            {
                int end = value.IndexOf(']');
                if (end < 0)
                {
                    return null;
                }
                string inner = value.Substring(1, end - 1);
                string rest = value.Substring(end + 1);
                if (rest.Length > 0)
                {
                    if (rest[0] != ':' || rest.Length == 1 || !rest.Substring(1).All(char.IsDigit))
                    {
                        return null;
                    }
                }
                value = inner;
            }
            else
            {
                int colons = value.Count(c => c == ':');
                if (colons == 1)
                {
                    int idx = value.IndexOf(':');
                    string portPart = value.Substring(idx + 1);
                    if (portPart.Length == 0 || !portPart.All(char.IsDigit))
                    {
                        return null;
                    }
                    value = value.Substring(0, idx);
                }
            }

            if (value.Length == 0)
            {
                return null;
            }
            foreach (char ch in value)
            {
                if (char.IsWhiteSpace(ch) || ch == '/' || ch == '\\' || ch == '@')
                {
                    return null;
                }
            }

            IPAddress ip;
            if (IPAddress.TryParse(value, out ip))
            {
                return value;
            }

            // Несколько ':' без скобок допустимы только для IPv6.
            if (value.IndexOf(':') >= 0)
            {
                return null;
            }

            if (value.EndsWith(".", StringComparison.Ordinal))
            {
                value = value.Substring(0, value.Length - 1);
            }
            if (value.Length == 0)
            {
                return null;
            }

            try
            {
                value = new IdnMapping().GetAscii(value).ToLowerInvariant();
            }
            catch (ArgumentException)
            {
                return null;
            }

            foreach (char ch in value)
            {
                if (char.IsWhiteSpace(ch) || ch == '/' || ch == '\\' || ch == '@')
                {
                    return null;
                }
            }
            return value;
        }

        public static List<string> ParseHosts(string text)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(text))
            {
                return result;
            }

            foreach (string token in Regex.Split(text, @"[,\s]+"))
            {
                string host = NormalizeHost(token);
                if (host != null && !result.Contains(host))
                {
                    result.Add(host);
                }
            }
            return result;
        }

        public static List<PortSpec> CollectPorts(
            IEnumerable<int> selected,
            bool customEnabled,
            int? customPort,
            PortMode customMode)
        {
            var chosen = new HashSet<int>(selected ?? Enumerable.Empty<int>());
            var result = Presets.Ports.Where(spec => chosen.Contains(spec.Port)).ToList();

            if (customEnabled && customPort.HasValue && customPort.Value >= 1 && customPort.Value <= 65535)
            {
                result.RemoveAll(spec => spec.Port == customPort.Value);
                result.Add(new PortSpec(customPort.Value, customMode));
            }
            return result;
        }
    }
}
