using System;
using System.Collections.Generic;
using CertUi.Core;
using Xunit;

namespace CertUi.Tests
{
    public class DetailsFormatterTests
    {
        private static ProbeResult SampleOk()
        {
            var now = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
            return new ProbeResult
            {
                Host = "example.com",
                Port = 443,
                Mode = PortMode.Tls,
                Status = CertStatus.Ok,
                Trusted = true,
                DaysLeft = 30,
                TlsVersion = "TLS 1.2",
                Cipher = "Aes256 256",
                CheckedAt = now,
                Cert = new CertInfo
                {
                    Subject = "CN=example.com",
                    Issuer = "CN=Test CA",
                    NotBefore = now.AddDays(-1),
                    NotAfter = now.AddDays(30),
                    Serial = "4D2",
                    Sha256 = new string('A', 64),
                    San = new List<string> { "example.com" },
                    Cn = "example.com",
                },
                Chain = new List<ChainItem>
                {
                    new ChainItem
                    {
                        Subject = "CN=example.com",
                        Issuer = "CN=Test CA",
                        NotBefore = now.AddDays(-1),
                        NotAfter = now.AddDays(30),
                    },
                },
            };
        }

        [Fact]
        public void FormatDetails_OkContainsCertificateAndChain()
        {
            string text = DetailsFormatter.FormatDetails(SampleOk());
            Assert.Contains("example.com:443", text);
            Assert.Contains("TLS", text);
            Assert.Contains(new string('A', 64), text);
            Assert.Contains("Цепочка", text);
            Assert.DoesNotContain("Перехват", text);
        }

        [Fact]
        public void FormatDetails_ErrorWithoutCert()
        {
            var result = new ProbeResult
            {
                Host = "example.com",
                Port = 993,
                Mode = PortMode.Tls,
                Status = CertStatus.Error,
                Error = "Таймаут",
            };
            string text = DetailsFormatter.FormatDetails(result);
            Assert.Contains("Сертификат не получен", text);
            Assert.Contains("Таймаут", text);
        }

        [Fact]
        public void FormatDetails_Intercepted()
        {
            var result = SampleOk();
            result.Status = CertStatus.Intercepted;
            result.Trusted = false;
            result.Intercepted = true;
            result.InterceptedBy = "Kaspersky";
            string text = DetailsFormatter.FormatDetails(result);
            Assert.Contains("Обнаружен перехват TLS: Kaspersky", text);
        }
    }
}
