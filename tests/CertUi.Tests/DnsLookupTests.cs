using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using CertUi.Core;
using Xunit;

namespace CertUi.Tests
{
    public class DnsLookupTests
    {
        private static byte[] Name(string name)
        {
            var bytes = new List<byte>();
            foreach (string label in name.TrimEnd('.').Split('.'))
            {
                byte[] part = Encoding.ASCII.GetBytes(label);
                bytes.Add((byte)part.Length);
                bytes.AddRange(part);
            }
            bytes.Add(0);
            return bytes.ToArray();
        }

        private static byte[] MxRdata(int preference, string exchange, bool compressedToQuestion = true)
        {
            var rdata = new List<byte>
            {
                (byte)(preference >> 8),
                (byte)(preference & 0xFF),
            };
            if (compressedToQuestion)
            {
                byte[] labels = Name(exchange);
                // "mail" + pointer to example.com at offset 12 (0xC00C)
                int dot = exchange.IndexOf('.');
                string first = exchange.Substring(0, dot);
                byte[] firstBytes = Encoding.ASCII.GetBytes(first);
                rdata.Add((byte)firstBytes.Length);
                rdata.AddRange(firstBytes);
                rdata.Add(0xC0);
                rdata.Add(0x0C);
            }
            else
            {
                rdata.AddRange(Name(exchange));
            }
            return rdata.ToArray();
        }

        private static byte[] BuildResponse(ushort id, ushort flags, params byte[][] answers)
        {
            var msg = new List<byte>();
            msg.Add((byte)(id >> 8));
            msg.Add((byte)(id & 0xFF));
            msg.Add((byte)(flags >> 8));
            msg.Add((byte)(flags & 0xFF));
            msg.Add(0); msg.Add(1); // QDCOUNT
            msg.Add(0); msg.Add((byte)answers.Length); // ANCOUNT
            msg.Add(0); msg.Add(0);
            msg.Add(0); msg.Add(0);
            msg.AddRange(Name("example.com"));
            msg.Add(0); msg.Add(15); // MX
            msg.Add(0); msg.Add(1);  // IN
            foreach (byte[] rdata in answers)
            {
                msg.Add(0xC0); msg.Add(0x0C); // name pointer to question
                msg.Add(0); msg.Add(15);      // MX
                msg.Add(0); msg.Add(1);       // IN
                msg.Add(0); msg.Add(0); msg.Add(0); msg.Add(60); // TTL
                msg.Add((byte)(rdata.Length >> 8));
                msg.Add((byte)(rdata.Length & 0xFF));
                msg.AddRange(rdata);
            }
            return msg.ToArray();
        }

        [Fact]
        public void ParseMxResponse_SortsByPreferenceAndReadsCompression()
        {
            byte[] response = BuildResponse(
                0x1234,
                0x8180,
                MxRdata(20, "mail2.example.com", true),
                MxRdata(10, "mail.example.com", false));

            List<MxRecord> records = DnsLookup.ParseMxResponse(response, 0x1234);

            Assert.Equal(2, records.Count);
            Assert.Equal(10, records[0].Preference);
            Assert.Equal("mail.example.com", records[0].Exchange);
            Assert.Equal(20, records[1].Preference);
            Assert.Equal("mail2.example.com", records[1].Exchange);
        }

        [Fact]
        public void ParseMxResponse_RejectsWrongId()
        {
            byte[] response = BuildResponse(0x2222, 0x8180, MxRdata(10, "mail.example.com", false));
            Assert.Throws<FormatException>(() => DnsLookup.ParseMxResponse(response, 0x1234));
        }

        [Fact]
        public void ParseMxResponse_NoAnswers_ReturnsEmpty()
        {
            byte[] response = BuildResponse(0x3333, 0x8180);
            Assert.Empty(DnsLookup.ParseMxResponse(response, 0x3333));
        }

        [Fact]
        public void ParseMxResponse_NullMx_KeepsDotExchange()
        {
            byte[] response = BuildResponse(0x4444, 0x8180, new byte[] { 0x00, 0x00, 0x00 });
            List<MxRecord> records = DnsLookup.ParseMxResponse(response, 0x4444);
            Assert.Single(records);
            Assert.Equal(0, records[0].Preference);
            Assert.Equal(".", records[0].Exchange);
        }

        [Fact]
        public void BuildMxQuery_HasExpectedHeaderAndQuestion()
        {
            byte[] query = DnsLookup.BuildMxQuery("example.com", 0x1234);
            Assert.Equal(0x12, query[0]);
            Assert.Equal(0x34, query[1]);
            Assert.Equal(0x01, query[2]); // RD
            Assert.Equal(0, query[4]);
            Assert.Equal(1, query[5]);    // QDCOUNT = 1
            Assert.Equal(0x00, query[query.Length - 4]); // QTYPE MX high byte
            Assert.Equal(15, query[query.Length - 3]);   // QTYPE MX low byte
            Assert.Equal(1, query[query.Length - 1]);    // QCLASS IN
            Assert.Equal(7, query[12]);                  // first label length "example"
        }

        [Fact]
        public void DnsInfo_FormatsDisplayTexts()
        {
            var info = new DnsInfo
            {
                Host = "example.com",
                Addresses = new List<string> { "93.184.216.34", "2606:2800:220:1:248:1893:25c8:1946" },
                MxRecords = new List<MxRecord>
                {
                    new MxRecord { Preference = 10, Exchange = "mail.example.com" },
                    new MxRecord { Preference = 20, Exchange = "mail2.example.com" },
                },
            };
            Assert.Equal("93.184.216.34, 2606:2800:220:1:248:1893:25c8:1946", info.AddressDisplay);
            Assert.Equal("10 mail.example.com; 20 mail2.example.com", info.MxDisplay);

            var empty = new DnsInfo { Host = "empty.example" };
            Assert.Equal("—", empty.AddressDisplay);
            Assert.Equal("—", empty.MxDisplay);
        }

        [Fact]
        public void DnsInfo_ShortDisplay_LimitsLongLists()
        {
            var info = new DnsInfo
            {
                Host = "many.example",
                Addresses = new List<string> { "1.1.1.1", "2.2.2.2", "3.3.3.3", "4.4.4.4" },
                MxRecords = new List<MxRecord>
                {
                    new MxRecord { Preference = 5, Exchange = "m1.example" },
                    new MxRecord { Preference = 10, Exchange = "m2.example" },
                    new MxRecord { Preference = 20, Exchange = "m3.example" },
                    new MxRecord { Preference = 30, Exchange = "m4.example" },
                    new MxRecord { Preference = 40, Exchange = "m5.example" },
                },
            };
            Assert.Equal("1.1.1.1, 2.2.2.2, 3.3.3.3 … (+1)", info.AddressDisplayShort);
            Assert.Equal("5 m1.example; 10 m2.example; 20 m3.example … (+2)", info.MxDisplayShort);
            Assert.Equal("1.1.1.1, 2.2.2.2, 3.3.3.3, 4.4.4.4", info.AddressDisplay);
            Assert.Equal("5 m1.example; 10 m2.example; 20 m3.example; 30 m4.example; 40 m5.example", info.MxDisplay);

            var small = new DnsInfo
            {
                Host = "small.example",
                Addresses = new List<string> { "1.1.1.1" },
                MxRecords = new List<MxRecord> { new MxRecord { Preference = 10, Exchange = "m1.example" } },
            };
            Assert.Equal("1.1.1.1", small.AddressDisplayShort);
            Assert.Equal("10 m1.example", small.MxDisplayShort);
        }
    }
}
