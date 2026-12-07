using System;
using System.Collections;
using TMPro;
using UnityEngine;

namespace AllInSect
{
    public sealed partial class MainMenu
    {
        [Header("Home wallet")]
        [SerializeField] private TMP_Text homeBalance;
        [SerializeField] private TMP_Text homeWeeklyTimer;

        private AccountProfile homeProfile;
        private string homeProfileToken;
        private double homeProfileReceived, nextHomeWalletPoll, nextHomeWalletTick;
        private bool homeWalletPending, homeWalletUnavailable, refreshAtWeeklyReset;

        private void TickHomeWallet()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < nextHomeWalletTick) return;
            nextHomeWalletTick = now + .25;
            string token = GameSession.OnlineSessionToken;
            bool signedIn = !string.IsNullOrEmpty(token);
            if (signedIn && !homeWalletPending && now >= nextHomeWalletPoll)
                StartCoroutine(PollHomeWallet(token));

            if (!signedIn || homeProfileToken != token || homeProfile == null)
            {
                homeBalance.text = !signedIn ? "Sign in to view" : homeWalletUnavailable ? "Unavailable" : "Loading…";
                homeWeeklyTimer.text = "—";
                return;
            }

            homeBalance.text = $"{homeProfile.balance:N0} chips";
            if (!homeProfile.brsImported || homeProfile.nextWeekUnixTime == 0)
            {
                homeWeeklyTimer.text = homeProfile.brsImported ? "—" : "Import BRS";
                return;
            }

            double until = homeProfile.nextWeekUnixTime - homeProfile.serverUnixTime - (now - homeProfileReceived);
            if (until <= 0 && refreshAtWeeklyReset)
            {
                refreshAtWeeklyReset = false;
                nextHomeWalletPoll = 0;
            }
            var remaining = TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling(until)));
            homeWeeklyTimer.text = $"{remaining.Days}d {remaining.Hours:00}:{remaining.Minutes:00}:{remaining.Seconds:00}";
        }

        private IEnumerator PollHomeWallet(string token)
        {
            homeWalletPending = true;
            nextHomeWalletPoll = Time.realtimeSinceStartupAsDouble + 10;
            yield return AccountRequest(GameSession.OnlineAddress, "GET", "/me", null, token, body =>
            {
                if (token == GameSession.OnlineSessionToken)
                    UpdateHomeWallet(JsonUtility.FromJson<AccountProfile>(body), token);
            }, (status, _) =>
            {
                if (token != GameSession.OnlineSessionToken) return;
                homeWalletUnavailable = true;
                homeProfile = null;
                if (status == 401) GameSession.ClearOnlineAccount();
            }, () => homeWalletPending = false, timeout: 5);
        }

        private void UpdateHomeWallet(AccountProfile state, string token)
        {
            homeProfile = state;
            homeProfileToken = token;
            homeProfileReceived = Time.realtimeSinceStartupAsDouble;
            homeWalletUnavailable = false;
            refreshAtWeeklyReset = state != null && state.nextWeekUnixTime > state.serverUnixTime;
        }
    }
}
