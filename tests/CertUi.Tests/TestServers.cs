using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using CertUi.Core;

namespace CertUi.Tests
{
    internal sealed class TestServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly Thread _acceptThread;
        private readonly Action<TcpClient> _handler;
        private volatile bool _stopped;

        public int Port { get; private set; }

        private TestServer(Action<TcpClient> handler)
        {
            _handler = handler;
            TcpListener listener = null;
            try
            {
                listener = new TcpListener(IPAddress.IPv6Any, 0);
                listener.Server.DualMode = true;
                listener.Start();
            }
            catch (Exception)
            {
                if (listener != null)
                {
                    try { listener.Stop(); } catch (Exception) { }
                }
                listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
            }
            _listener = listener;
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _acceptThread = new Thread(AcceptLoop) { IsBackground = true };
            _acceptThread.Start();
        }

        public static TestServer StartTls(X509Certificate2 cert)
        {
            return new TestServer(client => ServeTls(client, cert));
        }

        public static TestServer StartStartTls(PortMode mode, X509Certificate2 cert, bool refuse = false)
        {
            return new TestServer(client => ServeStartTls(client, mode, cert, refuse));
        }

        public static TestServer StartRaw(Action<NetworkStream> handler)
        {
            return new TestServer(client =>
            {
                client.ReceiveTimeout = 3000;
                client.SendTimeout = 3000;
                handler(client.GetStream());
            });
        }

        private void AcceptLoop()
        {
            while (!_stopped)
            {
                TcpClient client;
                try
                {
                    client = _listener.AcceptTcpClient();
                }
                catch (Exception)
                {
                    if (_stopped)
                    {
                        break;
                    }
                    continue;
                }
                var thread = new Thread(() => HandleClient(client)) { IsBackground = true };
                thread.Start();
            }
        }

        private void HandleClient(TcpClient client)
        {
            try
            {
                _handler(client);
            }
            catch (Exception)
            {
            }
            finally
            {
                try { client.Close(); } catch (Exception) { }
            }
        }

        private static void ServeTls(TcpClient client, X509Certificate2 cert)
        {
            client.ReceiveTimeout = 3000;
            client.SendTimeout = 3000;
            using (NetworkStream stream = client.GetStream())
            using (var ssl = new SslStream(stream, false))
            {
                try
                {
                    ssl.AuthenticateAsServer(cert, false, SslProtocols.Tls12, false);
                }
                catch (Exception)
                {
                    return;
                }
                try
                {
                    ssl.ReadTimeout = 500;
                    ssl.Read(new byte[1], 0, 1);
                }
                catch (Exception)
                {
                }
            }
        }

        private static void ServeStartTls(TcpClient client, PortMode mode, X509Certificate2 cert, bool refuse)
        {
            client.ReceiveTimeout = 3000;
            client.SendTimeout = 3000;
            NetworkStream stream = client.GetStream();
            string line;

            if (mode == PortMode.Smtp)
            {
                Send(stream, "220 test ESMTP\r\n");
                ReadLine(stream);
                Send(stream, "250-test\r\n250 STARTTLS\r\n");
                line = ReadLine(stream) ?? "";
                if (refuse)
                {
                    Send(stream, "502 Command not implemented\r\n");
                    return;
                }
                if (!line.ToUpperInvariant().StartsWith("STARTTLS", StringComparison.Ordinal))
                {
                    Send(stream, "500 unrecognized\r\n");
                    return;
                }
                Send(stream, "220 ready\r\n");
            }
            else if (mode == PortMode.Imap)
            {
                Send(stream, "* OK ready\r\n");
                line = ReadLine(stream) ?? "";
                if (refuse)
                {
                    Send(stream, "a001 NO\r\n");
                    return;
                }
                if (!line.ToUpperInvariant().StartsWith("A001 STARTTLS", StringComparison.Ordinal))
                {
                    Send(stream, "a001 BAD\r\n");
                    return;
                }
                Send(stream, "a001 OK begin TLS\r\n");
            }
            else if (mode == PortMode.Pop3)
            {
                Send(stream, "+OK ready\r\n");
                line = ReadLine(stream) ?? "";
                if (refuse)
                {
                    Send(stream, "-ERR not supported\r\n");
                    return;
                }
                if (line.Trim().ToUpperInvariant() != "STLS")
                {
                    Send(stream, "-ERR unknown\r\n");
                    return;
                }
                Send(stream, "+OK begin TLS\r\n");
            }

            using (var ssl = new SslStream(stream, false))
            {
                try
                {
                    ssl.AuthenticateAsServer(cert, false, SslProtocols.Tls12, false);
                }
                catch (Exception)
                {
                    return;
                }
                try
                {
                    ssl.ReadTimeout = 500;
                    ssl.Read(new byte[1], 0, 1);
                }
                catch (Exception)
                {
                }
            }
        }

        private static void Send(NetworkStream stream, string text)
        {
            byte[] data = Encoding.ASCII.GetBytes(text);
            stream.Write(data, 0, data.Length);
            stream.Flush();
        }

        private static string ReadLine(NetworkStream stream)
        {
            var bytes = new List<byte>();
            while (true)
            {
                int b = stream.ReadByte();
                if (b < 0)
                {
                    return bytes.Count == 0 ? null : Encoding.ASCII.GetString(bytes.ToArray());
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
                    break;
                }
            }
            return Encoding.ASCII.GetString(bytes.ToArray());
        }

        public void Dispose()
        {
            _stopped = true;
            try { _listener.Stop(); } catch (Exception) { }
        }
    }
}
