using System;
using System.Collections.Generic;

namespace CertUi.Core
{
    public enum PortMode
    {
        Tls,
        Smtp,
        Imap,
        Pop3,
    }

    public enum CertStatus
    {
        Intercepted,
        Expired,
        NameMismatch,
        Untrusted,
        Soon,
        Ok,
        Error,
    }

    public sealed class PortSpec : IEquatable<PortSpec>
    {
        public int Port { get; }
        public PortMode Mode { get; }

        public PortSpec(int port, PortMode mode)
        {
            Port = port;
            Mode = mode;
        }

        public bool Equals(PortSpec other)
        {
            return other != null && Port == other.Port && Mode == other.Mode;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as PortSpec);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (Port * 397) ^ (int)Mode;
            }
        }

        public override string ToString()
        {
            return Port + " " + Mode;
        }
    }

    public sealed class CertInfo
    {
        public string Subject { get; set; }
        public string Issuer { get; set; }
        public DateTimeOffset NotBefore { get; set; }
        public DateTimeOffset NotAfter { get; set; }
        public string Serial { get; set; }
        public string Sha256 { get; set; }
        public List<string> San { get; set; }
        public string Cn { get; set; }
    }

    public sealed class ChainItem
    {
        public string Subject { get; set; }
        public string Issuer { get; set; }
        public DateTimeOffset NotBefore { get; set; }
        public DateTimeOffset NotAfter { get; set; }
    }

    public sealed class ProbeResult
    {
        public string Host { get; set; }
        public int Port { get; set; }
        public PortMode Mode { get; set; }
        public CertStatus Status { get; set; }
        public string Error { get; set; }
        public CertInfo Cert { get; set; }
        public List<ChainItem> Chain { get; set; }
        public int? DaysLeft { get; set; }
        public bool Trusted { get; set; }
        public string VerifyError { get; set; }
        public bool Intercepted { get; set; }
        public string InterceptedBy { get; set; }
        public string TlsVersion { get; set; }
        public string Cipher { get; set; }
        public DateTimeOffset CheckedAt { get; set; }
    }

    public static class PortModes
    {
        public static string ToKey(PortMode mode)
        {
            switch (mode)
            {
                case PortMode.Tls: return "tls";
                case PortMode.Smtp: return "smtp";
                case PortMode.Imap: return "imap";
                case PortMode.Pop3: return "pop3";
                default: return "tls";
            }
        }

        public static bool TryParse(string value, out PortMode mode)
        {
            mode = PortMode.Tls;
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            switch (value.Trim().ToLowerInvariant())
            {
                case "tls":
                    mode = PortMode.Tls;
                    return true;
                case "smtp":
                    mode = PortMode.Smtp;
                    return true;
                case "imap":
                    mode = PortMode.Imap;
                    return true;
                case "pop3":
                    mode = PortMode.Pop3;
                    return true;
                default:
                    return false;
            }
        }

        public static string Label(PortMode mode)
        {
            switch (mode)
            {
                case PortMode.Tls: return "TLS";
                case PortMode.Smtp: return "SMTP STARTTLS";
                case PortMode.Imap: return "IMAP STARTTLS";
                case PortMode.Pop3: return "POP3 STARTTLS";
                default: return mode.ToString();
            }
        }
    }

    public static class Presets
    {
        public static readonly PortSpec[] Ports =
        {
            new PortSpec(443, PortMode.Tls),
            new PortSpec(465, PortMode.Tls),
            new PortSpec(993, PortMode.Tls),
            new PortSpec(995, PortMode.Tls),
            new PortSpec(587, PortMode.Smtp),
            new PortSpec(25, PortMode.Smtp),
            new PortSpec(143, PortMode.Imap),
            new PortSpec(110, PortMode.Pop3),
        };

        public static readonly IReadOnlyDictionary<string, string> InterceptMarkers =
            new Dictionary<string, string>
            {
                { "kaspersky", "Kaspersky" },
                { "касперск", "Kaspersky" },
                { "eset", "ESET" },
                { "avast", "Avast" },
                { "avg", "AVG" },
                { "bitdefender", "Bitdefender" },
                { "dr.web", "Dr.Web" },
                { "drweb", "Dr.Web" },
                { "доктор веб", "Доктор Веб" },
                { "adguard", "AdGuard" },
            };
    }
}
