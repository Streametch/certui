using System;
using System.Collections.Generic;
using System.Globalization;

namespace CertUi.Core
{
    public static class StatusPalette
    {
        public const string Ok = "#D9F2D9";
        public const string Soon = "#FFF4C2";
        public const string Error = "#F8D7DA";
        public const string Intercepted = "#FFE0B2";

        public static string BackgroundHex(CertStatus status)
        {
            switch (status)
            {
                case CertStatus.Ok:
                    return Ok;
                case CertStatus.Soon:
                    return Soon;
                case CertStatus.Intercepted:
                    return Intercepted;
                default:
                    return Error;
            }
        }
    }

    public static class Summary
    {
        public static string Build(
            int done,
            int total,
            IEnumerable<ProbeResult> results,
            DateTimeOffset? finishedAt = null)
        {
            int ok = 0;
            int soon = 0;
            int errors = 0;
            int intercepted = 0;

            if (results != null)
            {
                foreach (ProbeResult result in results)
                {
                    switch (result.Status)
                    {
                        case CertStatus.Ok:
                            ok++;
                            break;
                        case CertStatus.Soon:
                            soon++;
                            break;
                        case CertStatus.Intercepted:
                            intercepted++;
                            break;
                        case CertStatus.Expired:
                        case CertStatus.NameMismatch:
                        case CertStatus.Untrusted:
                        case CertStatus.Error:
                            errors++;
                            break;
                    }
                }
            }

            string text = string.Format(
                CultureInfo.InvariantCulture,
                "Проверено {0} из {1} · ОК {2} · Истекает {3} · Ошибок {4} · Перехват {5}",
                done,
                total,
                ok,
                soon,
                errors,
                intercepted);

            if (finishedAt.HasValue)
            {
                text += " · " + finishedAt.Value.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            }
            return text;
        }
    }
}
