using System;
using System.Collections;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using UnityEngine.Networking;

namespace AllInSect
{
    internal static class OnlineConnection
    {
        internal const string CampusAddress = "https://10.133.23.11";
        private const string CampusCertificateHash = "jhM/Ilf3f9SvS7q8YTtbI3QaorOXAOYsFpAFzXbF+cE=";
        internal const string Unavailable = "Online server unreachable. Connect to the SFEDU network or VPN and try again.";

        internal static IEnumerator Resolve(Action<string> result)
        {
            foreach (var address in new[] { GameSession.OnlineAddress, CampusAddress })
            {
                using var request = UnityWebRequest.Get(address + "/online");
                request.timeout = 4;
                request.redirectLimit = 0;
                ConfigureTls(request, address);
                yield return request.SendWebRequest();
                if (request.result == UnityWebRequest.Result.Success &&
                    request.GetResponseHeader("Content-Type")?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) == true &&
                    request.downloadHandler.text.Contains("\"online\""))
                {
                    result(address);
                    yield break;
                }
            }
            result(null);
        }

        internal static void ConfigureTls(UnityWebRequest request, string address)
        {
            if (address == CampusAddress) request.certificateHandler = new CampusCertificateHandler();
        }

        private sealed class CampusCertificateHandler : CertificateHandler
        {
            protected override bool ValidateCertificate(byte[] certificateData)
            {
                try
                {
                    using var certificate = new X509Certificate2(certificateData);
                    using var sha256 = SHA256.Create();
                    var now = DateTime.UtcNow;
                    return now >= certificate.NotBefore.ToUniversalTime() && now <= certificate.NotAfter.ToUniversalTime()
                        && Convert.ToBase64String(sha256.ComputeHash(certificate.RawData)) == CampusCertificateHash;
                }
                catch (CryptographicException)
                {
                    return false;
                }
            }
        }
    }
}
