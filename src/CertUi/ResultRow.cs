using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Media;
using CertUi.Core;

namespace CertUi
{
    public sealed class ResultRow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public string Host { get; private set; }
        public int Port { get; private set; }
        public PortMode Mode { get; private set; }
        public ProbeResult Result { get; private set; }

        public string HostText { get { return Host; } }
        public string PortText { get { return Port.ToString(CultureInfo.InvariantCulture); } }
        public string ModeText { get { return PortModes.Label(Mode); } }
        public string StatusText { get; private set; }
        public string DaysText { get; private set; }
        public string ValidUntilText { get; private set; }
        public string IssuerText { get; private set; }
        public string CnText { get; private set; }
        public int DaysSort { get; private set; }
        public DateTime ValidUntilSort { get; private set; }
        public int StatusRank { get; private set; }
        public Brush RowBackground { get; private set; }
        public string TooltipText { get; private set; }

        public ResultRow(string host, PortSpec spec)
        {
            Host = host;
            Port = spec.Port;
            Mode = spec.Mode;
            StatusText = "Проверка…";
            DaysText = "";
            ValidUntilText = "";
            IssuerText = "";
            CnText = "";
            TooltipText = "";
            DaysSort = int.MaxValue;
            ValidUntilSort = DateTime.MaxValue;
            StatusRank = 7;
            RowBackground = FreezeBrush("#FFFFFF");
        }

        public void Apply(ProbeResult result)
        {
            Result = result;

            string status = Classification.StatusText(result);
            if (result.Status == CertStatus.Error && !string.IsNullOrEmpty(result.Error))
            {
                status = "Ошибка: " + result.Error;
            }
            StatusText = status;
            DaysText = result.DaysLeft.HasValue
                ? result.DaysLeft.Value.ToString(CultureInfo.InvariantCulture)
                : "";

            if (result.Cert != null)
            {
                ValidUntilText = result.Cert.NotAfter
                    .ToLocalTime()
                    .ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
                IssuerText = result.Cert.Issuer ?? "";
                CnText = result.Cert.Cn ?? "—";
            }
            else
            {
                ValidUntilText = "";
                IssuerText = "";
                CnText = "";
            }

            DaysSort = result.DaysLeft ?? int.MaxValue;
            ValidUntilSort = result.Cert != null
                ? result.Cert.NotAfter.UtcDateTime
                : DateTime.MaxValue;
            StatusRank = RankFor(result.Status);

            TooltipText = result.Error ?? result.VerifyError ?? "";
            RowBackground = FreezeBrush(StatusPalette.BackgroundHex(result.Status));

            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(string.Empty));
            }
        }

        private static int RankFor(CertStatus status)
        {
            switch (status)
            {
                case CertStatus.Intercepted: return 0;
                case CertStatus.Expired: return 1;
                case CertStatus.NameMismatch: return 2;
                case CertStatus.Untrusted: return 3;
                case CertStatus.Soon: return 4;
                case CertStatus.Ok: return 5;
                case CertStatus.Error: return 6;
                default: return 6;
            }
        }

        private static Brush FreezeBrush(string hex)
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            brush.Freeze();
            return brush;
        }
    }
}
