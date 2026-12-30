using System;
using System.Collections.Generic;
using System.Globalization;

namespace CertUi.Core
{
    public static class DetailsFormatter
    {
        public static string FormatDetails(ProbeResult result)
        {
            var lines = new List<string>();
            lines.Add("Домен: " + result.Host + ":" + result.Port);
            lines.Add("Режим: " + PortModes.Label(result.Mode));
            lines.Add("Статус: " + Classification.StatusText(result));

            if (!string.IsNullOrEmpty(result.Error))
            {
                lines.Add("Ошибка: " + result.Error);
            }
            if (!string.IsNullOrEmpty(result.VerifyError))
            {
                lines.Add("Ошибка проверки доверия: " + result.VerifyError);
            }
            if (result.Intercepted)
            {
                lines.Add("Обнаружен перехват TLS: " + (result.InterceptedBy ?? "неизвестно"));
            }

            var tlsParts = new List<string>();
            if (!string.IsNullOrEmpty(result.TlsVersion))
            {
                tlsParts.Add(result.TlsVersion);
            }
            if (!string.IsNullOrEmpty(result.Cipher))
            {
                tlsParts.Add(result.Cipher);
            }
            if (tlsParts.Count > 0)
            {
                lines.Add("TLS: " + string.Join(", ", tlsParts));
            }

            if (result.Cert == null)
            {
                lines.Add("");
                lines.Add("Сертификат не получен");
            }
            else
            {
                CertInfo cert = result.Cert;
                lines.Add("");
                lines.Add("Сертификат:");
                lines.Add("  Subject: " + cert.Subject);
                lines.Add("  Issuer: " + cert.Issuer);
                lines.Add("  CN: " + (cert.Cn ?? "—"));
                lines.Add("  Действителен с: " + FormatDate(cert.NotBefore));
                lines.Add("  Действителен до: " + FormatDate(cert.NotAfter));
                lines.Add("  Дней осталось: " + (result.DaysLeft.HasValue ? result.DaysLeft.Value.ToString() : "—"));
                lines.Add("  Серийный номер: " + cert.Serial);
                lines.Add("  SHA-256: " + cert.Sha256);
                lines.Add("  SAN: " + (cert.San != null && cert.San.Count > 0 ? string.Join(", ", cert.San) : "—"));
            }

            if (result.Chain != null && result.Chain.Count > 0)
            {
                lines.Add("");
                lines.Add("Цепочка:");
                for (int i = 0; i < result.Chain.Count; i++)
                {
                    ChainItem item = result.Chain[i];
                    lines.Add(string.Format(
                        "  {0}. {1} → {2} ({3} — {4})",
                        i + 1,
                        item.Subject,
                        item.Issuer,
                        FormatDate(item.NotBefore),
                        FormatDate(item.NotAfter)));
                }
            }
            return string.Join("\n", lines);
        }

        private static string FormatDate(DateTimeOffset value)
        {
            return value.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.InvariantCulture);
        }
    }
}
