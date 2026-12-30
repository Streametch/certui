using System;
using CertUi.Core;
using Xunit;

namespace CertUi.Tests
{
    public class ClassificationTests
    {
        private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        [Fact]
        public void DaysLeft_FloorsAndNegative()
        {
            Assert.Equal(1, Classification.DaysLeft(Now.AddDays(1).AddHours(23), Now));
            Assert.Equal(-1, Classification.DaysLeft(Now.AddHours(-1), Now));
        }

        [Fact]
        public void DetectInterception_OnlyByIssuer()
        {
            Assert.Equal(
                "Kaspersky",
                Classification.DetectInterception(
                    "CN=Kaspersky Anti-Virus Personal Root Certificate, O=AO Kaspersky Lab",
                    new ChainItem[0]));
            Assert.Equal(
                "Kaspersky",
                Classification.DetectInterception("CN=Лаборатория Касперского", new ChainItem[0]));
            Assert.Null(
                Classification.DetectInterception(
                    "CN=Let's Encrypt R3",
                    new[]
                    {
                        new ChainItem
                        {
                            Subject = "CN=kaspersky.com",
                            Issuer = "CN=Let's Encrypt R3",
                            NotBefore = Now,
                            NotAfter = Now,
                        },
                    }));
            Assert.Null(Classification.DetectInterception("", new ChainItem[0]));
            Assert.Equal("AdGuard", Classification.DetectInterception("CN=AdGuard Personal CA", new ChainItem[0]));
        }

        [Fact]
        public void ClassifyStatus_RespectsPriority()
        {
            Assert.Equal(
                CertStatus.Intercepted,
                Classification.ClassifyStatus(Now.AddDays(-1), Now, "expired", "Kaspersky"));
            Assert.Equal(CertStatus.Expired, Classification.ClassifyStatus(Now.AddDays(-1), Now, null, null));
            Assert.Equal(
                CertStatus.NameMismatch,
                Classification.ClassifyStatus(
                    Now.AddDays(100), Now, "Hostname mismatch, certificate is not valid for 'x'", null));
            Assert.Equal(
                CertStatus.Untrusted,
                Classification.ClassifyStatus(Now.AddDays(100), Now, "self-signed certificate", null));
            Assert.Equal(CertStatus.Soon, Classification.ClassifyStatus(Now.AddDays(10), Now, null, null));
            Assert.Equal(CertStatus.Ok, Classification.ClassifyStatus(Now.AddDays(30), Now, null, null));
        }

        [Fact]
        public void StatusText_ReturnsRussianLabels()
        {
            Assert.Equal(
                "Перехват (Kaspersky)",
                Classification.StatusText(new ProbeResult
                {
                    Status = CertStatus.Intercepted, Trusted = true, InterceptedBy = "Kaspersky",
                }));
            Assert.Equal(
                "Перехват (Kaspersky, нет доверия)",
                Classification.StatusText(new ProbeResult
                {
                    Status = CertStatus.Intercepted, Trusted = false, InterceptedBy = "Kaspersky",
                }));
            Assert.Equal("ОК", Classification.StatusText(new ProbeResult { Status = CertStatus.Ok }));
            Assert.Equal("Истекает скоро", Classification.StatusText(new ProbeResult { Status = CertStatus.Soon }));
            Assert.Equal("Просрочен", Classification.StatusText(new ProbeResult { Status = CertStatus.Expired }));
            Assert.Equal("Имя не совпадает", Classification.StatusText(new ProbeResult { Status = CertStatus.NameMismatch }));
            Assert.Equal("Нет доверия", Classification.StatusText(new ProbeResult { Status = CertStatus.Untrusted }));
            Assert.Equal("Ошибка", Classification.StatusText(new ProbeResult { Status = CertStatus.Error }));
        }
    }
}
