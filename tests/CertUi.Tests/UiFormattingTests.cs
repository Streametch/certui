using System;
using System.Collections.Generic;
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
