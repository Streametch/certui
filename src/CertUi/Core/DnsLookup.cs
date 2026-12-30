using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace CertUi.Core
{
    public sealed class MxRecord
    {
        public int Preference { get; set; }
        public string Exchange { get; set; }
    }

    public sealed class DnsInfo
    {
        public string Host { get; set; }
        public List<string> Addresses { get; set; } = new List<string>();
        public List<MxRecord> MxRecords { get; set; } = new List<MxRecord>();
        public string Error { get; set; }

        public string AddressDisplay
        {
            get
            {
                return Addresses == null || Addresses.Count == 0
                    ? "—"
                    : string.Join(", ", Addresses);
            }
        }

        public string MxDisplay
        {
            get
            {
                if (MxRecords == null || MxRecords.Count == 0)
                {
                    return "—";
                }
                return string.Join(
                    "; ",
                    MxRecords.Select(record =>
                        record.Preference.ToString(CultureInfo.InvariantCulture) + " " + record.Exchange));
            }
        }

        public string AddressDisplayShort
        {
            get
            {
                return Shorten(Addresses, ", ");
            }
        }

        public string MxDisplayShort
        {
            get
            {
                if (MxRecords == null || MxRecords.Count == 0)
                {
                    return "—";
                }
                List<string> parts = MxRecords
                    .Select(record =>
                        record.Preference.ToString(CultureInfo.InvariantCulture) + " " + record.Exchange)
                    .ToList();
                return Shorten(parts, "; ");
            }
        }

        private static string Shorten(IList<string> parts, string separator)
        {
            if (parts == null || parts.Count == 0)
            {
                return "—";
            }
            const int visible = 3;
            if (parts.Count <= visible)
            {
                return string.Join(separator, parts);
            }
            string text = string.Join(separator, parts.Take(visible));
            return text + " … (+" + (parts.Count - visible).ToString(CultureInfo.InvariantCulture) + ")";
        }
    }

    public static class DnsLookup
    {
        private static int _nextId = 1000;

        public static DnsInfo Lookup(string host, TimeSpan? timeout = null)
        {
            var info = new DnsInfo { Host = host };
            if (string.IsNullOrEmpty(host))
            {
                info.Error = "Пустой домен";
                return info;
            }

            var errors = new List<string>();
            try
            {
                IPAddress[] addresses = Dns.GetHostAddresses(host);
                var ipv4 = new List<string>();
                var ipv6 = new List<string>();
                foreach (IPAddress address in addresses)
                {
                    string text = address.ToString();
                    if (address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        if (!ipv4.Contains(text))
                        {
                            ipv4.Add(text);
                        }
                    }
                    else if (address.AddressFamily == AddressFamily.InterNetworkV6)
                    {
                        if (!ipv6.Contains(text))
                        {
                            ipv6.Add(text);
                        }
                    }
                }
                info.Addresses.AddRange(ipv4);
                info.Addresses.AddRange(ipv6);
            }
            catch (Exception ex)
            {
                errors.Add("IP: " + ex.Message);
            }

            try
            {
                info.MxRecords = QueryMx(host, timeout);
            }
            catch (Exception ex)
            {
                errors.Add("MX: " + ex.Message);
            }

            if (errors.Count > 0)
            {
                info.Error = string.Join("; ", errors);
            }
            return info;
        }

        public static List<MxRecord> QueryMx(
            string host,
            TimeSpan? timeout = null,
            IEnumerable<IPAddress> servers = null)
        {
            var result = new List<MxRecord>();
            if (string.IsNullOrEmpty(host))
            {
                return result;
            }

            TimeSpan effective = timeout ?? TimeSpan.FromSeconds(3);
            List<IPAddress> dnsServers = servers != null
                ? servers.Where(server => server != null).Distinct().ToList()
                : GetDnsServers();
            if (dnsServers.Count == 0)
            {
                throw new InvalidOperationException("DNS-серверы не найдены");
            }

            ushort id = (ushort)(Interlocked.Increment(ref _nextId) & 0xFFFF);
            if (id == 0)
            {
                id = 1;
            }
            byte[] query = BuildMxQuery(host, id);
            int timeoutMs = Math.Max(200, (int)effective.TotalMilliseconds);
            Exception lastError = null;

            foreach (IPAddress server in dnsServers)
            {
                try
                {
                    using (var udp = new UdpClient(server.AddressFamily))
                    {
                        udp.Client.ReceiveTimeout = timeoutMs;
                        udp.Client.SendTimeout = timeoutMs;
                        udp.Send(query, query.Length, new IPEndPoint(server, 53));
                        IPEndPoint remote = new IPEndPoint(
                            server.AddressFamily == AddressFamily.InterNetworkV6
                                ? IPAddress.IPv6Any
                                : IPAddress.Any,
                            0);
                        byte[] response = udp.Receive(ref remote);
                        if (response.Length < 12)
                        {
                            throw new FormatException("Короткий ответ DNS");
                        }
                        int responseId = (response[0] << 8) | response[1];
                        if (responseId != id)
                        {
                            throw new FormatException("Несовпадение ID ответа DNS");
                        }
                        int flags = (response[2] << 8) | response[3];
                        int rcode = flags & 0x000F;
                        if (rcode == 3)
                        {
                            return result;
                        }
                        if (rcode != 0)
                        {
                            throw new InvalidOperationException("DNS RCODE " + rcode);
                        }
                        if ((flags & 0x0200) != 0)
                        {
                            throw new InvalidOperationException("Усечённый ответ DNS");
                        }
                        return ParseMxResponse(response, id);
                    }
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }

            if (lastError != null)
            {
                throw lastError;
            }
            return result;
        }

        public static List<IPAddress> GetDnsServers()
        {
            var result = new List<IPAddress>();
            try
            {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up)
                    {
                        continue;
                    }
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    {
                        continue;
                    }
                    IPInterfaceProperties properties = nic.GetIPProperties();
                    foreach (IPAddress address in properties.DnsAddresses)
                    {
                        if (address == null
                            || address.Equals(IPAddress.Any)
                            || address.Equals(IPAddress.IPv6Any))
                        {
                            continue;
                        }
                        if (address.AddressFamily != AddressFamily.InterNetwork
                            && address.AddressFamily != AddressFamily.InterNetworkV6)
                        {
                            continue;
                        }
                        if (!result.Contains(address))
                        {
                            result.Add(address);
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            return result
                .OrderBy(address => address.AddressFamily == AddressFamily.InterNetwork ? 0 : 1)
                .ToList();
        }

        public static byte[] BuildMxQuery(string host, int id)
        {
            string asciiHost;
            try
            {
                asciiHost = new IdnMapping().GetAscii((host ?? "").TrimEnd('.'));
            }
            catch (ArgumentException)
            {
                asciiHost = (host ?? "").TrimEnd('.');
            }

            var message = new List<byte>
            {
                (byte)((id >> 8) & 0xFF),
                (byte)(id & 0xFF),
                0x01, 0x00, // RD
                0x00, 0x01, // QDCOUNT
                0x00, 0x00,
                0x00, 0x00,
                0x00, 0x00,
            };

            foreach (string label in asciiHost.Split('.'))
            {
                if (label.Length == 0)
                {
                    continue;
                }
                byte[] bytes = Encoding.ASCII.GetBytes(label);
                if (bytes.Length > 63)
                {
                    throw new FormatException("Метка домена длиннее 63 байт");
                }
                message.Add((byte)bytes.Length);
                message.AddRange(bytes);
            }
            message.Add(0);
            message.Add(0x00);
            message.Add(15); // MX
            message.Add(0x00);
            message.Add(1);  // IN
            return message.ToArray();
        }

        public static List<MxRecord> ParseMxResponse(byte[] response, int expectedId = -1)
        {
            var records = new List<MxRecord>();
            if (response == null || response.Length < 12)
            {
                throw new FormatException("Короткий ответ DNS");
            }
            int id = (response[0] << 8) | response[1];
            if (expectedId >= 0 && id != expectedId)
            {
                throw new FormatException("Несовпадение ID ответа DNS");
            }
            int flags = (response[2] << 8) | response[3];
            if ((flags & 0x8000) == 0)
            {
                throw new FormatException("Ответ DNS не является ответом");
            }
            int qdCount = (response[4] << 8) | response[5];
            int anCount = (response[6] << 8) | response[7];
            int offset = 12;

            for (int i = 0; i < qdCount; i++)
            {
                int next;
                ReadName(response, offset, out next);
                offset = next + 4;
                if (offset > response.Length)
                {
                    throw new FormatException("Повреждён вопрос DNS");
                }
            }

            for (int i = 0; i < anCount; i++)
            {
                int next;
                ReadName(response, offset, out next);
                offset = next;
                if (offset + 10 > response.Length)
                {
                    throw new FormatException("Повреждён ответ DNS");
                }
                int type = (response[offset] << 8) | response[offset + 1];
                int rdLength = (response[offset + 8] << 8) | response[offset + 9];
                int rdataOffset = offset + 10;
                if (rdataOffset + rdLength > response.Length)
                {
                    throw new FormatException("Повреждён ответ DNS");
                }
                if (type == 15 && rdLength >= 3)
                {
                    int preference = (response[rdataOffset] << 8) | response[rdataOffset + 1];
                    int exchangeNext;
                    string exchange = ReadName(response, rdataOffset + 2, out exchangeNext);
                    records.Add(new MxRecord
                    {
                        Preference = preference,
                        Exchange = string.IsNullOrEmpty(exchange) ? "." : exchange.TrimEnd('.'),
                    });
                }
                offset = rdataOffset + rdLength;
            }

            records.Sort((a, b) =>
            {
                int compare = a.Preference.CompareTo(b.Preference);
                return compare != 0
                    ? compare
                    : string.Compare(a.Exchange, b.Exchange, StringComparison.OrdinalIgnoreCase);
            });
            return records;
        }

        private static string ReadName(byte[] message, int offset, out int nextOffset)
        {
            var labels = new List<string>();
            int pos = offset;
            int next = -1;
            int hops = 0;
            while (true)
            {
                if (pos >= message.Length)
                {
                    throw new FormatException("Повреждённое имя DNS");
                }
                int length = message[pos];
                if (length == 0)
                {
                    pos++;
                    nextOffset = next >= 0 ? next : pos;
                    return string.Join(".", labels);
                }
                if ((length & 0xC0) == 0xC0)
                {
                    if (pos + 1 >= message.Length)
                    {
                        throw new FormatException("Повреждён указатель DNS");
                    }
                    int pointer = ((length & 0x3F) << 8) | message[pos + 1];
                    if (next < 0)
                    {
                        next = pos + 2;
                    }
                    if (pointer >= message.Length || ++hops > 64)
                    {
                        throw new FormatException("Цикл или неверный указатель DNS");
                    }
                    pos = pointer;
                    continue;
                }
                if ((length & 0xC0) != 0)
                {
                    throw new FormatException("Повреждённая метка DNS");
                }
                pos++;
                if (pos + length > message.Length)
                {
                    throw new FormatException("Повреждённое имя DNS");
                }
                labels.Add(Encoding.ASCII.GetString(message, pos, length));
                pos += length;
            }
        }
    }
}
