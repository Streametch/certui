using CertUi.Core;
using Xunit;

namespace CertUi.Tests
{
    public class HostParserTests
    {
        [Fact]
        public void NormalizeHost_HandlesVariants()
        {
            Assert.Equal("example.com", HostParser.NormalizeHost(" Example.COM "));
            Assert.Equal("mail.example.com", HostParser.NormalizeHost("https://mail.example.com:993/imap"));
            Assert.Equal("mail.example.com", HostParser.NormalizeHost("mail.example.com."));
            Assert.Equal("xn--e1afmkfd.xn--p1ai", HostParser.NormalizeHost("пример.рф"));
            Assert.Equal("1.2.3.4", HostParser.NormalizeHost("1.2.3.4:443"));
            Assert.Equal("::1", HostParser.NormalizeHost("[::1]:443"));
            Assert.Equal("::1", HostParser.NormalizeHost("::1"));
            Assert.Null(HostParser.NormalizeHost("mail.example.com/imap"));
            Assert.Null(HostParser.NormalizeHost("https://"));
            Assert.Null(HostParser.NormalizeHost("  "));
            Assert.Null(HostParser.NormalizeHost("foo::bar"));
            Assert.Null(HostParser.NormalizeHost("a:::b"));
        }

        [Fact]
        public void ParseHosts_SplitsAndDedupes()
        {
            Assert.Equal(
                new[] { "example.com", "mail.example.com", "a.example" },
                HostParser.ParseHosts("Example.com, mail.example.com\nEXAMPLE.COM  a.example"));
        }

        [Fact]
        public void CollectPorts_PresetsAndCustomOverride()
        {
            Assert.Equal(
                new[]
                {
                    new PortSpec(443, PortMode.Tls),
                    new PortSpec(993, PortMode.Tls),
                    new PortSpec(587, PortMode.Tls),
                },
                HostParser.CollectPorts(new[] { 443, 993, 587 }, true, 587, PortMode.Tls));

            Assert.Equal(
                new[] { new PortSpec(443, PortMode.Tls) },
                HostParser.CollectPorts(new[] { 443 }, false, 8443, PortMode.Tls));

            Assert.Equal(
                new[] { new PortSpec(8443, PortMode.Imap) },
                HostParser.CollectPorts(new int[0], true, 8443, PortMode.Imap));

            Assert.Empty(HostParser.CollectPorts(new int[0], true, 70000, PortMode.Imap));
        }

        [Fact]
        public void PortModes_KeysAndLabels()
        {
            Assert.Equal("tls", PortModes.ToKey(PortMode.Tls));
            Assert.Equal("smtp", PortModes.ToKey(PortMode.Smtp));
            Assert.Equal("TLS", PortModes.Label(PortMode.Tls));
            Assert.Equal("SMTP STARTTLS", PortModes.Label(PortMode.Smtp));
            Assert.Equal("IMAP STARTTLS", PortModes.Label(PortMode.Imap));
            Assert.Equal("POP3 STARTTLS", PortModes.Label(PortMode.Pop3));

            PortMode mode;
            Assert.True(PortModes.TryParse("SMTP", out mode));
            Assert.Equal(PortMode.Smtp, mode);
            Assert.False(PortModes.TryParse("ftp", out mode));
        }
    }
}
