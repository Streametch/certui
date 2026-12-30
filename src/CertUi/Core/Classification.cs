using System;
using System.Collections.Generic;

namespace CertUi.Core
{
    public static class Classification
    {
        public const int SoonDays = 30;

        public static int DaysLeft(DateTimeOffset notAfter, DateTimeOffset now)
        {
            return (int)Math.Floor((notAfter - now).TotalDays);
        }

        public static string DetectInterception(string issuer, IEnumerable<ChainItem> chain)
        {
            var candidates = new List<string>();
            if (!string.IsNullOrEmpty(issuer))
            {
                candidates.Add(issuer);
            }
            if (chain != null)
            {
                foreach (ChainItem item in chain)
                {
                    if (item != null && !string.IsNullOrEmpty(item.Issuer))
                    {
                        candidates.Add(item.Issuer);
                    }
                }
            }

            foreach (string text in candidates)
            {
                string low = text.ToLowerInvariant();
                foreach (KeyValuePair<string, string> marker in Presets.InterceptMarkers)
                {
                    if (low.Contains(marker.Key))
                    {
                        return marker.Value;
                    }
                }
            }
            return null;
        }

        public static CertStatus ClassifyStatus(
            DateTimeOffset notAfter,
            DateTimeOffset now,
            string verifyError,
            string interceptedBy)
        {
            if (interceptedBy != null)
            {
                return CertStatus.Intercepted;
            }

            int days = DaysLeft(notAfter, now);
            if (days < 0)
            {
                return CertStatus.Expired;
            }

            if (!string.IsNullOrEmpty(verifyError))
            {
                string low = verifyError.ToLowerInvariant();
                if (low.Contains("hostname mismatch")
                    || low.Contains("ip address mismatch")
                    || low.Contains("not valid for"))
                {
                    return CertStatus.NameMismatch;
                }
                return CertStatus.Untrusted;
            }

            if (days < SoonDays)
            {
                return CertStatus.Soon;
            }
            return CertStatus.Ok;
        }

        public static string StatusText(ProbeResult result)
        {
            switch (result.Status)
            {
                case CertStatus.Intercepted:
                    string vendor = result.InterceptedBy ?? "неизвестно";
                    return result.Trusted
                        ? "Перехват (" + vendor + ")"
                        : "Перехват (" + vendor + ", нет доверия)";
                case CertStatus.Expired:
                    return "Просрочен";
                case CertStatus.NameMismatch:
                    return "Имя не совпадает";
                case CertStatus.Untrusted:
                    return "Нет доверия";
                case CertStatus.Soon:
                    return "Истекает скоро";
                case CertStatus.Ok:
                    return "ОК";
                default:
                    return "Ошибка";
            }
        }
    }
}
