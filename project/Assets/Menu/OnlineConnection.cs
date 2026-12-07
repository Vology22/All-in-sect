using System;
using System.Collections;
using UnityEngine.Networking;

namespace AllInSect
{
    internal static class OnlineConnection
    {
        internal const string Unavailable = "The online server is unavailable. Try again in a moment.";

        internal static IEnumerator Resolve(Action<string> result)
        {
            const string address = GameSession.OnlineAddress;
            using var request = UnityWebRequest.Get(address + "/online");
            request.timeout = 4;
            request.redirectLimit = 0;
            yield return request.SendWebRequest();
            bool usable = request.result == UnityWebRequest.Result.Success &&
                request.GetResponseHeader("Content-Type")?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) == true &&
                request.downloadHandler.text.Contains("\"online\"");
            result(usable ? address : null);
        }
    }
}
