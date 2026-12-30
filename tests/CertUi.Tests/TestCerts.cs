using System;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace CertUi.Tests
{
    internal static class TestCerts
    {
        public static X509Certificate2 MakeCa(string cn = "Test CA", string org = null)
        {
            using (RSA key = RSA.Create(2048))
            {
                string dn = "CN=" + cn + (org != null ? ", O=" + org : "");
                var request = new CertificateRequest(
                    new X500DistinguishedName(dn),
                    key,
                    HashAlgorithmName.SHA256,
                    RSASignaturePadding.Pkcs1);
                request.CertificateExtensions.Add(
                    new X509BasicConstraintsExtension(true, false, 0, true));
                request.CertificateExtensions.Add(
                    new X509KeyUsageExtension(
                        X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign | X509KeyUsageFlags.DigitalSignature,
                        true));
                DateTimeOffset now = DateTimeOffset.UtcNow;
                X509Certificate2 cert = request.CreateSelfSigned(now.AddDays(-30), now.AddDays(3650));
                return new X509Certificate2(cert.Export(X509ContentType.Pfx));
            }
        }

        public static X509Certificate2 MakeLeaf(
            X509Certificate2 ca,
            string cn = "localhost",
            string[] sanDns = null,
            string[] sanIps = null,
            DateTimeOffset? notBefore = null,
            DateTimeOffset? notAfter = null)
        {
            using (RSA key = RSA.Create(2048))
            {
                string dn = cn != null ? "CN=" + cn : "O=no-cn";
                var request = new CertificateRequest(
                    new X500DistinguishedName(dn),
                    key,
                    HashAlgorithmName.SHA256,
                    RSASignaturePadding.Pkcs1);
                request.CertificateExtensions.Add(
                    new X509BasicConstraintsExtension(false, false, 0, true));
                request.CertificateExtensions.Add(
                    new X509KeyUsageExtension(
                        X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment,
                        true));
                var eku = new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") };
                request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(eku, false));

                var san = new SubjectAlternativeNameBuilder();
                bool customSan = sanDns != null || sanIps != null;
                if (!customSan)
                {
                    san.AddDnsName("localhost");
                }
                else
                {
                    if (sanDns != null)
                    {
                        foreach (string dns in sanDns)
                        {
                            san.AddDnsName(dns);
                        }
                    }
                    if (sanIps != null)
                    {
                        foreach (string ip in sanIps)
                        {
                            san.AddIpAddress(IPAddress.Parse(ip));
                        }
                    }
                }
                request.CertificateExtensions.Add(san.Build(false));

                DateTimeOffset now = DateTimeOffset.UtcNow;
                DateTimeOffset nb = notBefore ?? now.AddHours(-1);
                DateTimeOffset na = notAfter ?? now.AddDays(31);
                byte[] serial = new byte[] { 0x04, 0xD2 };
                X509Certificate2 signed = request.Create(ca, nb, na, serial);
                X509Certificate2 withKey = signed.CopyWithPrivateKey(key);
                return new X509Certificate2(withKey.Export(X509ContentType.Pfx));
            }
        }

        public static X509Certificate2Collection TrustRoots(X509Certificate2 ca)
        {
            return new X509Certificate2Collection(new X509Certificate2(ca.RawData));
        }
    }
}
