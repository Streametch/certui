using System;
using System.Diagnostics;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using CertUi.Core;
using Xunit;

namespace CertUi.Tests
{
    public class ProbeTests
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

        [Fact]
        public void TrustedTlsOk()
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            X509Certificate2 ca = TestCerts.MakeCa();
            X509Certificate2 leaf = TestCerts.MakeLeaf(ca, notAfter: now.AddDays(31).AddHours(-1));
            using (TestServer server = TestServer.StartTls(leaf))
            {
                ProbeResult result = Probe.Run(
                    "localhost", server.Port, PortMode.Tls, TimeSpan.FromSeconds(2), now, TestCerts.TrustRoots(ca));

                Assert.Equal(CertStatus.Ok, result.Status);
                Assert.True(result.Trusted);
                Assert.Null(result.VerifyError);
                Assert.NotNull(result.Cert);
                Assert.Equal("localhost", result.Cert.Cn);
                Assert.StartsWith("TLS", result.TlsVersion);
                Assert.Equal(30, result.DaysLeft);
                Assert.NotNull(result.Chain);
                Assert.NotEmpty(result.Chain);
                Assert.Contains(result.Chain, item => item.Subject == result.Cert.Subject);
            }
        }

        [Fact]
        public void UntrustedShowsCert()
        {
            X509Certificate2 ca = TestCerts.MakeCa();
            X509Certificate2 leaf = TestCerts.MakeLeaf(ca);
            using (TestServer server = TestServer.StartTls(leaf))
            {
                ProbeResult result = Probe.Run("localhost", server.Port, PortMode.Tls, Timeout);

                Assert.Equal(CertStatus.Untrusted, result.Status);
                Assert.False(result.Trusted);
                Assert.False(string.IsNullOrEmpty(result.VerifyError));
                Assert.NotNull(result.Cert);
                Assert.Equal("localhost", result.Cert.Cn);
                Assert.NotNull(result.DaysLeft);
            }
        }

        [Theory]
        [InlineData(PortMode.Smtp)]
        [InlineData(PortMode.Imap)]
        [InlineData(PortMode.Pop3)]
        public void StartTlsModesOk(PortMode mode)
        {
            X509Certificate2 ca = TestCerts.MakeCa();
            X509Certificate2 leaf = TestCerts.MakeLeaf(ca);
            using (TestServer server = TestServer.StartStartTls(mode, leaf))
            {
                ProbeResult result = Probe.Run(
                    "localhost", server.Port, mode, Timeout, null, TestCerts.TrustRoots(ca));

                Assert.Equal(CertStatus.Ok, result.Status);
                Assert.Equal(mode, result.Mode);
                Assert.NotNull(result.Cert);
                Assert.Equal("localhost", result.Cert.Cn);
            }
        }

        [Fact]
        public void StartTlsRefusedIsError()
        {
            X509Certificate2 ca = TestCerts.MakeCa();
            X509Certificate2 leaf = TestCerts.MakeLeaf(ca);
            using (TestServer server = TestServer.StartStartTls(PortMode.Smtp, leaf, refuse: true))
            {
                ProbeResult result = Probe.Run("localhost", server.Port, PortMode.Smtp, Timeout);

                Assert.Equal(CertStatus.Error, result.Status);
                Assert.Contains("отклонил STARTTLS", result.Error);
                Assert.Null(result.Cert);
            }
        }

        [Fact]
        public void TimeoutIsError()
        {
            using (TestServer server = TestServer.StartRaw(stream => Thread.Sleep(1000)))
            {
                ProbeResult result = Probe.Run(
                    "localhost", server.Port, PortMode.Smtp, TimeSpan.FromMilliseconds(200));

                Assert.Equal(CertStatus.Error, result.Status);
                Assert.Contains("Таймаут", result.Error);
            }
        }

        [Fact]
        public void GarbageServerIsError()
        {
            using (TestServer server = TestServer.StartRaw(stream =>
            {
                byte[] data = new byte[] { 0xFF, 0xFE, (byte)' ', (byte)'n', (byte)'o', (byte)'t', (byte)' ',
                    (byte)'t', (byte)'l', (byte)'s', (byte)'\r', (byte)'\n' };
                stream.Write(data, 0, data.Length);
                stream.Flush();
            }))
            {
                ProbeResult result = Probe.Run("localhost", server.Port, PortMode.Tls, Timeout);

                Assert.Equal(CertStatus.Error, result.Status);
                Assert.False(string.IsNullOrEmpty(result.Error));
                Assert.Null(result.Cert);
            }
        }

        [Fact]
        public void InterceptedKasperskyTrusted()
        {
            X509Certificate2 ca = TestCerts.MakeCa("Kaspersky Anti-Virus Personal Root Certificate", "AO Kaspersky Lab");
            X509Certificate2 leaf = TestCerts.MakeLeaf(ca);
            using (TestServer server = TestServer.StartTls(leaf))
            {
                ProbeResult result = Probe.Run(
                    "localhost", server.Port, PortMode.Tls, Timeout, null, TestCerts.TrustRoots(ca));

                Assert.Equal(CertStatus.Intercepted, result.Status);
                Assert.Equal("Kaspersky", result.InterceptedBy);
                Assert.True(result.Trusted);
                Assert.Equal("Перехват (Kaspersky)", Classification.StatusText(result));
            }
        }

        [Fact]
        public void InterceptedKasperskyUntrusted()
        {
            X509Certificate2 ca = TestCerts.MakeCa("Kaspersky Anti-Virus Personal Root Certificate", "AO Kaspersky Lab");
            X509Certificate2 leaf = TestCerts.MakeLeaf(ca);
            using (TestServer server = TestServer.StartTls(leaf))
            {
                ProbeResult result = Probe.Run("localhost", server.Port, PortMode.Tls, Timeout);

                Assert.Equal(CertStatus.Intercepted, result.Status);
                Assert.Equal("Kaspersky", result.InterceptedBy);
                Assert.False(result.Trusted);
                Assert.Equal("Перехват (Kaspersky, нет доверия)", Classification.StatusText(result));
            }
        }

        [Fact]
        public void ExpiredCert()
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            X509Certificate2 ca = TestCerts.MakeCa();
            X509Certificate2 leaf = TestCerts.MakeLeaf(ca, notBefore: now.AddDays(-10), notAfter: now.AddDays(-1));
            using (TestServer server = TestServer.StartTls(leaf))
            {
                ProbeResult result = Probe.Run(
                    "localhost", server.Port, PortMode.Tls, Timeout, null, TestCerts.TrustRoots(ca));

                Assert.Equal(CertStatus.Expired, result.Status);
                Assert.True(result.DaysLeft.HasValue && result.DaysLeft.Value < 0);
                Assert.NotNull(result.Cert);
            }
        }

        [Fact]
        public void NameMismatch()
        {
            X509Certificate2 ca = TestCerts.MakeCa();
            X509Certificate2 leaf = TestCerts.MakeLeaf(ca, cn: "other.example", sanDns: new[] { "other.example" });
            using (TestServer server = TestServer.StartTls(leaf))
            {
                ProbeResult result = Probe.Run(
                    "localhost", server.Port, PortMode.Tls, Timeout, null, TestCerts.TrustRoots(ca));

                Assert.Equal(CertStatus.NameMismatch, result.Status);
            }
        }

        [Fact]
        public void IpHostWithoutCn()
        {
            X509Certificate2 ca = TestCerts.MakeCa();
            X509Certificate2 leaf = TestCerts.MakeLeaf(
                ca, cn: null, sanDns: new string[0], sanIps: new[] { "127.0.0.1" });
            using (TestServer server = TestServer.StartTls(leaf))
            {
                ProbeResult result = Probe.Run(
                    "127.0.0.1", server.Port, PortMode.Tls, Timeout, null, TestCerts.TrustRoots(ca));

                Assert.Equal(CertStatus.Ok, result.Status);
                Assert.NotNull(result.Cert);
                Assert.Null(result.Cert.Cn);
                Assert.Contains("127.0.0.1", result.Cert.San);
            }
        }

        [Fact]
        public void ChainIncludesRoot()
        {
            X509Certificate2 ca = TestCerts.MakeCa();
            X509Certificate2 leaf = TestCerts.MakeLeaf(ca);
            using (TestServer server = TestServer.StartTls(leaf))
            {
                ProbeResult result = Probe.Run(
                    "localhost", server.Port, PortMode.Tls, Timeout, null, TestCerts.TrustRoots(ca));

                Assert.True(result.Trusted);
                Assert.NotNull(result.Chain);
                Assert.Equal(2, result.Chain.Count);
            }
        }

        [Theory]
        [InlineData(12, "SSL 2.0")]
        [InlineData(48, "SSL 3.0")]
        [InlineData(192, "TLS 1.0")]
        [InlineData(768, "TLS 1.1")]
        [InlineData(3072, "TLS 1.2")]
        [InlineData(12288, "TLS 1.3")]
        [InlineData(0, "TLS (системный)")]
        public void MapTlsVersion_ReturnsCorrectLabels(int value, string expected)
        {
            Assert.Equal(expected, Probe.MapTlsVersion((SslProtocols)value));
        }

        [Fact]
        public void SlowTrickleServerTimesOutOverall()
        {
            using (TestServer server = TestServer.StartRaw(stream =>
            {
                byte[] greeting = Encoding.ASCII.GetBytes("220 " + new string('x', 20) + "\r\n");
                foreach (byte b in greeting)
                {
                    stream.WriteByte(b);
                    stream.Flush();
                    Thread.Sleep(50);
                }
            }))
            {
                Stopwatch watch = Stopwatch.StartNew();
                ProbeResult result = Probe.Run(
                    "localhost", server.Port, PortMode.Smtp, TimeSpan.FromMilliseconds(250));
                watch.Stop();

                Assert.Equal(CertStatus.Error, result.Status);
                Assert.Contains("Таймаут", result.Error);
                Assert.True(watch.ElapsedMilliseconds < 1000, "elapsed=" + watch.ElapsedMilliseconds);
            }
        }

        [Fact]
        public void OverlongLineIsError()
        {
            using (TestServer server = TestServer.StartRaw(stream =>
            {
                byte[] data = Encoding.ASCII.GetBytes(new string('A', 5000) + "\r\n");
                stream.Write(data, 0, data.Length);
                stream.Flush();
            }))
            {
                ProbeResult result = Probe.Run("localhost", server.Port, PortMode.Smtp, Timeout);

                Assert.Equal(CertStatus.Error, result.Status);
                Assert.Contains("длинная", result.Error);
            }
        }

        [Fact]
        public void SelfSignedWrongNameIsNameMismatch()
        {
            X509Certificate2 ca = TestCerts.MakeCa();
            X509Certificate2 leaf = TestCerts.MakeLeaf(ca, cn: "other.example", sanDns: new[] { "other.example" });
            using (TestServer server = TestServer.StartTls(leaf))
            {
                ProbeResult result = Probe.Run("localhost", server.Port, PortMode.Tls, Timeout);

                Assert.Equal(CertStatus.NameMismatch, result.Status);
                Assert.Null(result.Error);
            }
        }
    }
}
