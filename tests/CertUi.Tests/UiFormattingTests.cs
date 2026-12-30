using System;
using System.Collections.Generic;
using System.Linq;
using CertUi.Core;
using Xunit;

namespace CertUi.Tests
{
    public class UiFormattingTests
    {
        [Fact]
        public void BackgroundHex_MapsStatuses()
        {
            Assert.Equal("#D9F2D9", StatusPalette.BackgroundHex(CertStatus.Ok));
            Assert.Equal("#FFF4C2", StatusPalette.BackgroundHex(CertStatus.Soon));
            Assert.Equal("#FFE0B2", StatusPalette.BackgroundHex(CertStatus.Intercepted));
            Assert.Equal("#F8D7DA", StatusPalette.BackgroundHex(CertStatus.Error));
            Assert.Equal("#F8D7DA", StatusPalette.BackgroundHex(CertStatus.Expired));
            Assert.Equal("#F8D7DA", StatusPalette.BackgroundHex(CertStatus.Untrusted));
            Assert.Equal("#F8D7DA", StatusPalette.BackgroundHex(CertStatus.NameMismatch));
        }

        [Fact]
        public void Summary_BuildsCounters()
        {
            var results = new List<ProbeResult>
            {
                new ProbeResult { Status = CertStatus.Ok },
                new ProbeResult { Status = CertStatus.Error },
            };
            Assert.Equal(
                "Проверено 2 из 2 · ОК 1 · Истекает 0 · Ошибок 1 · Перехват 0",
                Summary.Build(2, 2, results));
            Assert.Equal(
                "Проверено 2 из 2 · ОК 1 · Истекает 0 · Ошибок 1 · Перехват 0",
                Summary.Build(2, 2, results, null));
        }

        [Fact]
        public void Summary_AddsLocalTimeWhenFinished()
        {
            var results = new List<ProbeResult> { new ProbeResult { Status = CertStatus.Ok } };
            var finished = new DateTimeOffset(2026, 12, 30, 12, 34, 56, TimeSpan.Zero);
            string text = Summary.Build(1, 1, results, finished);
            Assert.StartsWith(
                "Проверено 1 из 1 · ОК 1 · Истекает 0 · Ошибок 0 · Перехват 0 · ",
                text);
            Assert.EndsWith(finished.ToLocalTime().ToString("HH:mm:ss"), text);
        }

        [Fact]
        public void ResultRowSortKeys_AreTyped()
        {
            var pending = new ResultRow("example.com", new PortSpec(443, PortMode.Tls));
            Assert.Equal(int.MaxValue, pending.DaysSort);
            Assert.Equal(DateTime.MaxValue, pending.ValidUntilSort);
            Assert.Equal(7, pending.StatusRank);

            DateTimeOffset notAfter = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
            var okRow = new ResultRow("example.com", new PortSpec(443, PortMode.Tls));
            okRow.Apply(new ProbeResult
            {
                Host = "example.com",
                Port = 443,
                Mode = PortMode.Tls,
                Status = CertStatus.Ok,
                DaysLeft = 9,
                Trusted = true,
                Cert = new CertInfo
                {
                    NotBefore = notAfter.AddDays(-1),
                    NotAfter = notAfter,
                    Subject = "CN=example.com",
                    Issuer = "CN=Test CA",
                    Serial = "1",
                    Sha256 = "",
                    San = new List<string>(),
                    Cn = "example.com",
                },
            });
            Assert.Equal(9, okRow.DaysSort);
            Assert.Equal(notAfter.UtcDateTime, okRow.ValidUntilSort);
            Assert.Equal(5, okRow.StatusRank);

            var soonRow = new ResultRow("example.com", new PortSpec(443, PortMode.Tls));
            soonRow.Apply(new ProbeResult
            {
                Host = "example.com",
                Port = 443,
                Mode = PortMode.Tls,
                Status = CertStatus.Soon,
                DaysLeft = 10,
            });
            Assert.True(okRow.DaysSort < soonRow.DaysSort);
            Assert.Equal(4, soonRow.StatusRank);

            var errorRow = new ResultRow("example.com", new PortSpec(443, PortMode.Tls));
            errorRow.Apply(new ProbeResult
            {
                Host = "example.com",
                Port = 443,
                Mode = PortMode.Tls,
                Status = CertStatus.Error,
                Error = "x",
            });
            Assert.Equal(6, errorRow.StatusRank);
        }

        [Fact]
        public void HostHistory_PrependsDedupesAndLimits()
        {
            var history = new List<string>();
            for (int i = 0; i < 20; i++)
            {
                HostHistory.Remember(history, "host" + i + ".example");
            }
            Assert.Equal(HostHistory.MaxItems, history.Count);
            Assert.Equal("host19.example", history[0]);
            Assert.Equal("host5.example", history[history.Count - 1]);

            HostHistory.Remember(history, "  HOST10.EXAMPLE  ");
            Assert.Equal(HostHistory.MaxItems, history.Count);
            Assert.Equal("HOST10.EXAMPLE", history[0]);
            Assert.Equal(
                1,
                history.Count(item => string.Equals(item, "host10.example", StringComparison.OrdinalIgnoreCase)));

            HostHistory.Remember(history, "   ");
            Assert.Equal(HostHistory.MaxItems, history.Count);
        }

        [Fact]
        public void Summary_CountsAllCategories()
        {
            var results = new List<ProbeResult>
            {
                new ProbeResult { Status = CertStatus.Soon },
                new ProbeResult { Status = CertStatus.Intercepted },
                new ProbeResult { Status = CertStatus.Expired },
                new ProbeResult { Status = CertStatus.NameMismatch },
                new ProbeResult { Status = CertStatus.Untrusted },
            };
            Assert.Equal(
                "Проверено 5 из 5 · ОК 0 · Истекает 1 · Ошибок 3 · Перехват 1",
                Summary.Build(5, 5, results));
        }
    }
}
