using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;

namespace CertUi.Core
{
    public static class Probe
    {
        public const double DefaultTimeoutSeconds = 5.0;

        public static ProbeResult Run(
            string host,
            int port,
            PortMode mode,
            TimeSpan? timeout = null,
            DateTimeOffset? now = null,
            X509Certificate2Collection customTrustRoots = null)
        {
            DateTimeOffset current = now ?? DateTimeOffset.UtcNow;
            TimeSpan effectiveTimeout = timeout ?? TimeSpan.FromSeconds(DefaultTimeoutSeconds);
            var result = new ProbeResult
            {
                Host = host,
                Port = port,
                Mode = mode,
                Status = CertStatus.Error,
                CheckedAt = current,
            };

            try
            {
                return RunCore(result, host, port, mode, effectiveTimeout, current, customTrustRoots);
            }
            catch (Exception ex)
            {
                result.Status = CertStatus.Error;
                result.Cert = null;
                result.Chain = null;
                result.Error = "Ошибка: " + ex.Message;
                return result;
            }
        }

        private static ProbeResult RunCore(
            ProbeResult result,
            string host,
            int port,
            PortMode mode,
            TimeSpan timeout,
            DateTimeOffset current,
            X509Certificate2Collection customTrustRoots)
        {
            int timeoutMs = Math.Max(1, (int)timeout.TotalMilliseconds);
            var deadline = new Deadline(timeoutMs);
            var client = new TcpClient();
            Timer watchdog = null;
            int timedOut = 0;
            try
            {
                Task connectTask = client.ConnectAsync(host, port);
                try
                {
                    if (!connectTask.Wait(timeoutMs))
                    {
                        result.Error = "Не удалось подключиться: таймаут";
                        return result;
                    }
                    connectTask.GetAwaiter().GetResult();
                }
                catch (AggregateException agg)
                {
                    Exception inner = agg.InnerException ?? agg;
                    result.Error = "Не удалось подключиться: " + inner.Message;
                    return result;
                }
                catch (Exception ex)
                {
                    result.Error = "Не удалось подключиться: " + ex.Message;
                    return result;
                }

                client.ReceiveTimeout = timeoutMs;
                client.SendTimeout = timeoutMs;
                NetworkStream stream = client.GetStream();

                int remainingAfterConnect = deadline.RemainingMs;
                if (remainingAfterConnect <= 0)
                {
                    result.Error = mode == PortMode.Tls
                        ? "Таймаут TLS-рукопожатия"
                        : "Таймаут ожидания ответа сервера";
                    return result;
                }

                // Жёсткий общий дедлайн на всю проверку: закрывает сокет, даже если
                // сервер шлёт данные по байту и каждая отдельная операция чтения
                // укладывается в ReadTimeout.
                watchdog = new Timer(
                    state =>
                    {
                        Interlocked.Exchange(ref timedOut, 1);
                        try { client.Close(); } catch (Exception) { }
                    },
                    null,
                    remainingAfterConnect,
                    Timeout.Infinite);
                stream.ReadTimeout = remainingAfterConnect;
                stream.WriteTimeout = remainingAfterConnect;

                if (mode != PortMode.Tls)
                {
                    try
                    {
                        StartTlsDialog(stream, mode, deadline);
                    }
                    catch (ProbeException pe)
                    {
                        result.Error = pe.Message;
                        return result;
                    }
                    catch (IOException ex)
                    {
                        result.Error = MapIoError(ex, false);
                        return result;
                    }
                    catch (SocketException ex)
                    {
                        result.Error = "Ошибка чтения: " + ex.Message;
                        return result;
                    }
                }

                int tlsRemaining = deadline.RemainingMs;
                if (tlsRemaining <= 0)
                {
                    result.Error = "Таймаут TLS-рукопожатия";
                    return result;
                }
                stream.ReadTimeout = tlsRemaining;
                stream.WriteTimeout = tlsRemaining;

                X509Certificate2 leaf = null;
                List<ChainItem> schannelItems = new List<ChainItem>();
                string[] schannelStatuses = new string[0];
                X509Chain customChain = null;
                bool customTrusted = false;
                string customVerifyError = null;
                SslPolicyErrors policyErrors = SslPolicyErrors.None;
                string tlsVersion;
                string cipher;

                using (var ssl = new SslStream(
                    stream,
                    false,
                    (sender, cert, chain, errors) =>
                    {
                        if (cert != null)
                        {
                            leaf = new X509Certificate2(cert.GetRawCertData());
                        }
                        schannelItems = ChainToList(chain, leaf);
                        schannelStatuses = ChainStatusTexts(chain);
                        policyErrors = errors;
                        if (customTrustRoots != null)
                        {
                            bool nameMismatch = (errors & SslPolicyErrors.RemoteCertificateNameMismatch) != 0;
                            X509Chain built;
                            string[] badStatuses;
                            bool chainOk = ValidateWithCustomRoots(
                                leaf, customTrustRoots, chain, out built, out badStatuses);
                            customChain = built;
                            customTrusted = !nameMismatch && chainOk;
                            customVerifyError = customTrusted
                                ? null
                                : BuildVerifyError(host, nameMismatch, badStatuses);
                        }
                        return true;
                    }))
                {
                    try
                    {
                        ssl.AuthenticateAsClient(host, null, SslProtocols.None, false);
                    }
                    catch (AuthenticationException ex)
                    {
                        if (Volatile.Read(ref timedOut) == 1 || deadline.RemainingMs <= 0)
                        {
                            result.Error = "Таймаут TLS-рукопожатия";
                            return result;
                        }
                        Exception inner = ex.InnerException ?? ex;
                        result.Error = "Ошибка TLS: " + inner.Message;
                        return result;
                    }
                    catch (IOException ex)
                    {
                        if (Volatile.Read(ref timedOut) == 1 || deadline.RemainingMs <= 0)
                        {
                            result.Error = "Таймаут TLS-рукопожатия";
                            return result;
                        }
                        result.Error = MapIoError(ex, true);
                        return result;
                    }
                    catch (SocketException ex)
                    {
                        if (Volatile.Read(ref timedOut) == 1 || deadline.RemainingMs <= 0)
                        {
                            result.Error = "Таймаут TLS-рукопожатия";
                            return result;
                        }
                        result.Error = "Ошибка TLS: " + ex.Message;
                        return result;
                    }
                    catch (Exception ex)
                    {
                        if (Volatile.Read(ref timedOut) == 1 || deadline.RemainingMs <= 0)
                        {
                            result.Error = "Таймаут TLS-рукопожатия";
                            return result;
                        }
                        result.Error = "Ошибка TLS: " + ex.Message;
                        return result;
                    }

                    if (leaf == null)
                    {
                        result.Error = "Сертификат не получен";
                        return result;
                    }

                    tlsVersion = MapTlsVersion(ssl.SslProtocol);
                    cipher = FormatCipher(ssl);
                }

                try
                {
                    CertInfo cert = ParseCert(leaf);
                    List<ChainItem> chain;
                    if (customTrustRoots != null && customChain != null)
                    {
                        chain = ChainToList(customChain, leaf);
                    }
                    else
                    {
                        chain = schannelItems ?? new List<ChainItem>();
                    }
                    if (chain.Count == 0 && leaf != null)
                    {
                        chain.Add(ToChainItem(leaf));
                    }
                    int days = Classification.DaysLeft(cert.NotAfter, current);
                    string vendor = Classification.DetectInterception(cert.Issuer, chain);

                    bool trusted;
                    string verifyError;
                    if (customTrustRoots != null)
                    {
                        trusted = customTrusted;
                        verifyError = customVerifyError;
                    }
                    else
                    {
                        trusted = policyErrors == SslPolicyErrors.None;
                        bool nameMismatch =
                            (policyErrors & SslPolicyErrors.RemoteCertificateNameMismatch) != 0;
                        verifyError = trusted
                            ? null
                            : BuildVerifyError(host, nameMismatch, schannelStatuses ?? new string[0]);
                    }

                    result.Cert = cert;
                    result.Chain = chain;
                    result.DaysLeft = days;
                    result.Trusted = trusted;
                    result.VerifyError = verifyError;
                    result.Intercepted = vendor != null;
                    result.InterceptedBy = vendor;
                    result.Status = Classification.ClassifyStatus(cert.NotAfter, current, verifyError, vendor);
                    result.TlsVersion = tlsVersion;
                    result.Cipher = cipher;
                    result.Error = null;
                    return result;
                }
                catch (Exception ex)
                {
                    result.Status = CertStatus.Error;
                    result.Cert = null;
                    result.Chain = null;
                    result.Error = "Ошибка разбора сертификата: " + ex.Message;
                    return result;
                }
            }
            finally
            {
                if (watchdog != null)
                {
                    try { watchdog.Dispose(); } catch (Exception) { }
                }
                try { client.Close(); } catch (Exception) { }
            }
        }

        // ------------------------------------------------------------ STARTTLS

        private sealed class ProbeException : Exception
        {
            public ProbeException(string message) : base(message)
            {
            }
        }

        private sealed class Deadline
        {
            private readonly Stopwatch _watch = Stopwatch.StartNew();
            private readonly int _timeoutMs;

            public Deadline(int timeoutMs)
            {
                _timeoutMs = timeoutMs;
            }

            public int RemainingMs
            {
                get
                {
                    long remaining = _timeoutMs - _watch.ElapsedMilliseconds;
                    return remaining <= 0 ? 0 : (int)remaining;
                }
            }
        }

        private static void StartTlsDialog(NetworkStream stream, PortMode mode, Deadline deadline)
        {
            if (mode == PortMode.Smtp)
            {
                StartTlsSmtp(stream, deadline);
            }
            else if (mode == PortMode.Imap)
            {
                StartTlsImap(stream, deadline);
            }
            else if (mode == PortMode.Pop3)
            {
                StartTlsPop3(stream, deadline);
            }
            else
            {
                throw new ProbeException("Неизвестный режим: " + mode);
            }
        }

        private static void StartTlsSmtp(NetworkStream stream, Deadline deadline)
        {
            string line = ReadLine(stream, deadline);
            if (!IsThreeDigits(line) || int.Parse(line.Substring(0, 3), CultureInfo.InvariantCulture) >= 400)
            {
                throw new ProbeException("Сервер не принял подключение: " + line);
            }
            WriteLine(stream, "EHLO certui", deadline);
            while (true)
            {
                line = ReadLine(stream, deadline);
                if (!IsThreeDigits(line))
                {
                    throw new ProbeException("Некорректный ответ SMTP: " + line);
                }
                if (line.Length == 3 || line[3] != '-')
                {
                    break;
                }
            }
            if (!line.StartsWith("250", StringComparison.Ordinal))
            {
                throw new ProbeException("Сервер отклонил EHLO (" + line + ")");
            }
            WriteLine(stream, "STARTTLS", deadline);
            line = ReadLine(stream, deadline);
            if (!line.StartsWith("220", StringComparison.Ordinal))
            {
                throw new ProbeException("Сервер отклонил STARTTLS (" + line + ")");
            }
        }

        private static void StartTlsImap(NetworkStream stream, Deadline deadline)
        {
            string line = ReadLine(stream, deadline);
            if (!line.StartsWith("*", StringComparison.Ordinal))
            {
                throw new ProbeException("Сервер не принял подключение: " + line);
            }
            WriteLine(stream, "a001 STARTTLS", deadline);
            for (int i = 0; i < 20; i++)
            {
                line = ReadLine(stream, deadline);
                if (line.StartsWith("a001 ", StringComparison.OrdinalIgnoreCase))
                {
                    if (line.StartsWith("a001 OK", StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }
                    throw new ProbeException("Сервер отклонил STARTTLS (" + line + ")");
                }
            }
            throw new ProbeException("Сервер не ответил на STARTTLS");
        }

        private static void StartTlsPop3(NetworkStream stream, Deadline deadline)
        {
            string line = ReadLine(stream, deadline);
            if (!line.StartsWith("+OK", StringComparison.OrdinalIgnoreCase))
            {
                throw new ProbeException("Сервер не принял подключение: " + line);
            }
            WriteLine(stream, "STLS", deadline);
            line = ReadLine(stream, deadline);
            if (!line.StartsWith("+OK", StringComparison.OrdinalIgnoreCase))
            {
                throw new ProbeException("Сервер отклонил STARTTLS (" + line + ")");
            }
        }

        private static bool IsThreeDigits(string line)
        {
            return line != null
                && line.Length >= 3
                && char.IsDigit(line[0])
                && char.IsDigit(line[1])
                && char.IsDigit(line[2]);
        }

        private static string ReadLine(NetworkStream stream, Deadline deadline)
        {
            var bytes = new List<byte>();
            while (true)
            {
                int remaining = deadline.RemainingMs;
                if (remaining <= 0)
                {
                    throw new ProbeException("Таймаут ожидания ответа сервера");
                }
                try
                {
                    stream.ReadTimeout = remaining;
                }
                catch (Exception)
                {
                }

                int b;
                try
                {
                    b = stream.ReadByte();
                }
                catch (IOException ex)
                {
                    if (deadline.RemainingMs <= 0)
                    {
                        throw new ProbeException("Таймаут ожидания ответа сервера");
                    }
                    SocketException se = ex.InnerException as SocketException;
                    if (se != null && se.SocketErrorCode == SocketError.TimedOut)
                    {
                        throw new ProbeException("Таймаут ожидания ответа сервера");
                    }
                    throw new ProbeException("Ошибка чтения: " + (se != null ? se.Message : ex.Message));
                }
                catch (SocketException ex)
                {
                    if (deadline.RemainingMs <= 0 || ex.SocketErrorCode == SocketError.TimedOut)
                    {
                        throw new ProbeException("Таймаут ожидания ответа сервера");
                    }
                    throw new ProbeException("Ошибка чтения: " + ex.Message);
                }
                catch (ObjectDisposedException)
                {
                    if (deadline.RemainingMs <= 0)
                    {
                        throw new ProbeException("Таймаут ожидания ответа сервера");
                    }
                    throw new ProbeException("Соединение закрыто сервером");
                }

                if (b < 0)
                {
                    if (bytes.Count == 0)
                    {
                        throw new ProbeException("Соединение закрыто сервером");
                    }
                    break;
                }
                if (b == '\n')
                {
                    break;
                }
                if (b != '\r')
                {
                    bytes.Add((byte)b);
                }
                if (bytes.Count > 4096)
                {
                    throw new ProbeException("Слишком длинная строка ответа сервера");
                }
            }

            string raw = Encoding.UTF8.GetString(bytes.ToArray());
            var clean = new StringBuilder();
            foreach (char ch in raw)
            {
                if (!char.IsControl(ch))
                {
                    clean.Append(ch);
                }
            }
            return clean.ToString().Trim();
        }

        private static void WriteLine(NetworkStream stream, string text, Deadline deadline)
        {
            int remaining = deadline.RemainingMs;
            if (remaining <= 0)
            {
                throw new ProbeException("Таймаут ожидания ответа сервера");
            }
            try
            {
                stream.WriteTimeout = remaining;
                byte[] data = Encoding.ASCII.GetBytes(text + "\r\n");
                stream.Write(data, 0, data.Length);
                stream.Flush();
            }
            catch (IOException ex)
            {
                if (deadline.RemainingMs <= 0)
                {
                    throw new ProbeException("Таймаут ожидания ответа сервера");
                }
                throw new ProbeException("Ошибка отправки: " + ex.Message);
            }
        }

        private static string MapIoError(Exception ex, bool tlsPhase)
        {
            SocketException se = ex as SocketException ?? ex.InnerException as SocketException;
            if (se != null && se.SocketErrorCode == SocketError.TimedOut)
            {
                return tlsPhase ? "Таймаут TLS-рукопожатия" : "Таймаут ожидания ответа сервера";
            }
            if (se != null && se.SocketErrorCode == SocketError.ConnectionReset)
            {
                return "Соединение закрыто сервером";
            }
            return (tlsPhase ? "Ошибка TLS: " : "Ошибка чтения: ")
                + (se != null ? se.Message : ex.Message);
        }

        // ----------------------------------------------------------- validation

        private static bool ValidateWithCustomRoots(
            X509Certificate2 leaf,
            X509Certificate2Collection roots,
            X509Chain schannelChain,
            out X509Chain builtChain,
            out string[] badStatuses)
        {
            builtChain = new X509Chain();
            builtChain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            builtChain.ChainPolicy.VerificationFlags = X509VerificationFlags.AllowUnknownCertificateAuthority;
            builtChain.ChainPolicy.UrlRetrievalTimeout = TimeSpan.FromSeconds(2);
            badStatuses = new string[0];

            if (leaf == null)
            {
                return false;
            }

            foreach (X509Certificate2 root in roots)
            {
                builtChain.ChainPolicy.ExtraStore.Add(root);
            }
            if (schannelChain != null)
            {
                foreach (X509ChainElement element in schannelChain.ChainElements)
                {
                    if (element.Certificate != null
                        && !string.Equals(element.Certificate.Thumbprint, leaf.Thumbprint, StringComparison.OrdinalIgnoreCase))
                    {
                        builtChain.ChainPolicy.ExtraStore.Add(element.Certificate);
                    }
                }
            }

            builtChain.Build(leaf);
            X509ChainStatus[] rawStatuses = builtChain.ChainStatus ?? new X509ChainStatus[0];
            badStatuses = ChainStatusTexts(builtChain);

            bool rootTrusted = false;
            if (builtChain.ChainElements.Count > 0)
            {
                X509Certificate2 chainRoot =
                    builtChain.ChainElements[builtChain.ChainElements.Count - 1].Certificate;
                foreach (X509Certificate2 trusted in roots)
                {
                    if (string.Equals(trusted.Thumbprint, chainRoot.Thumbprint, StringComparison.OrdinalIgnoreCase))
                    {
                        rootTrusted = true;
                        break;
                    }
                }
            }
            if (!rootTrusted)
            {
                return false;
            }

            foreach (X509ChainStatus status in rawStatuses)
            {
                if (status.Status != X509ChainStatusFlags.NoError
                    && status.Status != X509ChainStatusFlags.UntrustedRoot)
                {
                    return false;
                }
            }
            return true;
        }

        private static string[] ChainStatusTexts(X509Chain chain)
        {
            if (chain == null || chain.ChainStatus == null || chain.ChainStatus.Length == 0)
            {
                return new string[0];
            }
            var parts = new List<string>();
            foreach (X509ChainStatus status in chain.ChainStatus)
            {
                string info = (status.StatusInformation ?? "").Trim();
                parts.Add(info.Length > 0 ? info : status.Status.ToString());
            }
            return parts.ToArray();
        }

        private static string BuildVerifyError(string host, bool nameMismatch, string[] statusTexts)
        {
            if (nameMismatch)
            {
                return NameMismatchMessage(host);
            }
            if (statusTexts != null && statusTexts.Length > 0)
            {
                return "Ошибка цепочки: " + string.Join("; ", statusTexts);
            }
            return "Ошибка цепочки";
        }

        private static string NameMismatchMessage(string host)
        {
            IPAddress ip;
            if (IPAddress.TryParse(host ?? "", out ip))
            {
                return "IP address mismatch, certificate is not valid for '" + host + "'";
            }
            return "Hostname mismatch, certificate is not valid for '" + host + "'";
        }

        // -------------------------------------------------------------- parsing

        private static CertInfo ParseCert(X509Certificate2 cert)
        {
            return new CertInfo
            {
                Subject = cert.Subject ?? "",
                Issuer = cert.Issuer ?? "",
                NotBefore = new DateTimeOffset(cert.NotBefore.ToUniversalTime(), TimeSpan.Zero),
                NotAfter = new DateTimeOffset(cert.NotAfter.ToUniversalTime(), TimeSpan.Zero),
                Serial = FormatSerial(cert),
                Sha256 = ComputeSha256(cert.RawData),
                San = ReadSan(cert),
                Cn = ExtractCn(cert),
            };
        }

        private static List<ChainItem> ChainToList(X509Chain chain, X509Certificate2 leaf)
        {
            var items = new List<ChainItem>();
            if (chain != null)
            {
                foreach (X509ChainElement element in chain.ChainElements)
                {
                    X509Certificate2 cert = element.Certificate;
                    if (cert == null)
                    {
                        continue;
                    }
                    items.Add(ToChainItem(cert));
                }
            }
            if (items.Count == 0 && leaf != null)
            {
                items.Add(ToChainItem(leaf));
            }
            return items;
        }

        private static ChainItem ToChainItem(X509Certificate2 cert)
        {
            return new ChainItem
            {
                Subject = cert.Subject ?? "",
                Issuer = cert.Issuer ?? "",
                NotBefore = new DateTimeOffset(cert.NotBefore.ToUniversalTime(), TimeSpan.Zero),
                NotAfter = new DateTimeOffset(cert.NotAfter.ToUniversalTime(), TimeSpan.Zero),
            };
        }

        private static string ComputeSha256(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
            }
        }

        private static string FormatSerial(X509Certificate2 cert)
        {
            byte[] bytes = cert.GetSerialNumber();
            var builder = new StringBuilder();
            for (int i = bytes.Length - 1; i >= 0; i--)
            {
                builder.Append(bytes[i].ToString("X2", CultureInfo.InvariantCulture));
            }
            string hex = builder.ToString().TrimStart('0');
            return hex.Length == 0 ? "0" : hex;
        }

        private static string ExtractCn(X509Certificate2 cert)
        {
            string subject = cert.Subject ?? "";
            var parts = new List<string>();
            var current = new StringBuilder();
            bool inQuotes = false;
            bool escape = false;
            foreach (char ch in subject)
            {
                if (escape)
                {
                    current.Append(ch);
                    escape = false;
                    continue;
                }
                if (ch == '\\')
                {
                    escape = true;
                    continue;
                }
                if (ch == '"')
                {
                    inQuotes = !inQuotes;
                    continue;
                }
                if (ch == ',' && !inQuotes)
                {
                    parts.Add(current.ToString().Trim());
                    current.Length = 0;
                    continue;
                }
                current.Append(ch);
            }
            parts.Add(current.ToString().Trim());

            foreach (string part in parts)
            {
                if (part.StartsWith("CN=", StringComparison.OrdinalIgnoreCase))
                {
                    return part.Substring(3).Trim();
                }
            }
            return null;
        }

        private static List<string> ReadSan(X509Certificate2 cert)
        {
            var result = new List<string>();
            foreach (X509Extension extension in cert.Extensions)
            {
                if (extension.Oid == null || extension.Oid.Value != "2.5.29.17")
                {
                    continue;
                }

                byte[] data = extension.RawData;
                if (data != null && data.Length > 0 && data[0] == 0x04)
                {
                    int len;
                    int offset = 1;
                    ReadDerLength(data, ref offset, out len);
                    if (len > 0 && offset + len <= data.Length)
                    {
                        var inner = new byte[len];
                        Array.Copy(data, offset, inner, 0, len);
                        data = inner;
                    }
                }
                if (data == null || data.Length == 0 || data[0] != 0x30)
                {
                    continue;
                }

                int pos = 1;
                int seqLen;
                ReadDerLength(data, ref pos, out seqLen);
                int end = Math.Min(data.Length, pos + seqLen);
                while (pos < end)
                {
                    byte tag = data[pos++];
                    int itemLen;
                    ReadDerLength(data, ref pos, out itemLen);
                    if (itemLen <= 0 || pos + itemLen > data.Length)
                    {
                        break;
                    }
                    if (tag == 0x82)
                    {
                        result.Add(Encoding.ASCII.GetString(data, pos, itemLen));
                    }
                    else if (tag == 0x87 && (itemLen == 4 || itemLen == 16))
                    {
                        var ipBytes = new byte[itemLen];
                        Array.Copy(data, pos, ipBytes, 0, itemLen);
                        result.Add(new IPAddress(ipBytes).ToString());
                    }
                    pos += itemLen;
                }
                break;
            }
            return result;
        }

        private static void ReadDerLength(byte[] data, ref int offset, out int length)
        {
            length = 0;
            if (offset >= data.Length)
            {
                return;
            }
            byte first = data[offset++];
            if ((first & 0x80) == 0)
            {
                length = first;
                return;
            }
            int count = first & 0x7F;
            if (count == 0 || count > 4)
            {
                return;
            }
            for (int i = 0; i < count; i++)
            {
                if (offset >= data.Length)
                {
                    return;
                }
                length = (length << 8) | data[offset++];
            }
        }

        public static string MapTlsVersion(SslProtocols protocol)
        {
            switch ((int)protocol)
            {
                case 0: return "TLS (системный)";
                case 12: return "SSL 2.0";
                case 48: return "SSL 3.0";
                case 192: return "TLS 1.0";
                case 768: return "TLS 1.1";
                case 3072: return "TLS 1.2";
                case 12288: return "TLS 1.3";
                default: return protocol.ToString();
            }
        }

        private static string FormatCipher(SslStream ssl)
        {
            string algorithm = ssl.CipherAlgorithm.ToString();
            int strength = ssl.CipherStrength;
            return strength > 0
                ? algorithm + " " + strength.ToString(CultureInfo.InvariantCulture)
                : algorithm;
        }
    }
}
