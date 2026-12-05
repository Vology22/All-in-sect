using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Vivox;
using UnityEngine;

namespace AllInSect.VoiceChat
{
    /// <summary>
    /// Owns the Vivox login and voice channel for the current client.
    /// Keep one instance alive for the lifetime of the game session.
    /// </summary>
    public sealed class VoiceChatManager : MonoBehaviour
    {
        public static VoiceChatManager Instance { get; private set; }

        public event Action<bool> MicrophoneMuteChanged;
        public event Action<VivoxParticipant> ParticipantJoined;
        public event Action<VivoxParticipant> ParticipantLeft;

        public bool IsReady { get; private set; }
        public bool IsMicrophoneMuted { get; private set; }
        public string CurrentChannel { get; private set; }

        private readonly HashSet<string> joiningChannels = new HashSet<string>();
        private bool participantEventsSubscribed;
        private bool vivoxInitialized;
        private Task initializationTask;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        /// <summary>
        /// Call after the game knows the player's display name. Uses a Unity
        /// anonymous identity for this prototype; see VoiceChatSetup.md before
        /// connecting it to the game's account system.
        /// </summary>
        public Task InitializeAsync(string displayName)
        {
            if (IsReady)
                return Task.CompletedTask;

            if (initializationTask != null)
                return initializationTask;

            if (string.IsNullOrWhiteSpace(displayName))
                throw new ArgumentException("Display name cannot be empty.", nameof(displayName));

            initializationTask = InitializeInternalAsync(displayName.Trim());
            return initializationTask;
        }

        private async Task InitializeInternalAsync(string displayName)
        {
            try
            {
                await UnityServices.InitializeAsync();

                if (!AuthenticationService.Instance.IsSignedIn)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();

                if (!vivoxInitialized)
                {
                    await VivoxService.Instance.InitializeAsync();
                    vivoxInitialized = true;
                }

                var options = new LoginOptions
                {
                    DisplayName = displayName.Trim()
                };

                await VivoxService.Instance.LoginAsync(options);
                SubscribeToParticipantEvents();
                IsReady = true;
            }
            catch
            {
                initializationTask = null;
                throw;
            }
        }

        /// <summary>
        /// Joins a non-positional voice channel, suitable for players at one poker table.
        /// Use the same tableId for every player at that table.
        /// </summary>
        public async Task JoinTableAsync(string tableId)
        {
            EnsureReady();
            string channelName = MakeChannelName(tableId);

            if (CurrentChannel == channelName)
                return;

            if (joiningChannels.Contains(channelName))
                return;

            joiningChannels.Add(channelName);
            try
            {
                // Leave the previous table first so players do not hear two tables.
                if (!string.IsNullOrEmpty(CurrentChannel))
                {
                    await VivoxService.Instance.LeaveChannelAsync(CurrentChannel);
                    CurrentChannel = null;
                }

                CurrentChannel = channelName;
                try
                {
                    await VivoxService.Instance.JoinGroupChannelAsync(
                        channelName,
                        ChatCapability.AudioOnly);
                }
                catch
                {
                    CurrentChannel = null;
                    throw;
                }
            }
            finally
            {
                joiningChannels.Remove(channelName);
            }
        }

        public async Task LeaveTableAsync()
        {
            if (!IsReady || string.IsNullOrEmpty(CurrentChannel))
                return;

            string channel = CurrentChannel;
            await VivoxService.Instance.LeaveChannelAsync(channel);
            CurrentChannel = null;
        }

        public void SetMicrophoneMuted(bool muted)
        {
            EnsureReady();

            if (IsMicrophoneMuted == muted)
                return;

            if (muted)
                VivoxService.Instance.MuteInputDevice();
            else
                VivoxService.Instance.UnmuteInputDevice();

            IsMicrophoneMuted = muted;
            MicrophoneMuteChanged?.Invoke(IsMicrophoneMuted);
        }

        /// <summary>
        /// Mutes/unmutes one other player locally. This does not affect what
        /// that player sends to anyone else in the channel.
        /// </summary>
        public void SetParticipantMuted(string playerId, bool muted)
        {
            EnsureReady();
            if (string.IsNullOrEmpty(CurrentChannel) || string.IsNullOrEmpty(playerId))
                return;

            if (!VivoxService.Instance.ActiveChannels.TryGetValue(CurrentChannel, out var participants))
                return;

            foreach (VivoxParticipant participant in participants)
            {
                if (participant.PlayerId != playerId || participant.IsSelf)
                    continue;

                if (muted)
                    participant.MutePlayerLocally();
                else
                    participant.UnmutePlayerLocally();
                return;
            }
        }

        public async Task LogoutAsync()
        {
            if (!IsReady)
                return;

            try
            {
                await VivoxService.Instance.LeaveAllChannelsAsync();
                await VivoxService.Instance.LogoutAsync();
            }
            finally
            {
                CurrentChannel = null;
                IsReady = false;
                initializationTask = null;
                UnsubscribeFromParticipantEvents();
            }
        }

        private void SubscribeToParticipantEvents()
        {
            if (participantEventsSubscribed)
                return;

            VivoxService.Instance.ParticipantAddedToChannel += OnParticipantAdded;
            VivoxService.Instance.ParticipantRemovedFromChannel += OnParticipantRemoved;
            participantEventsSubscribed = true;
        }

        private void UnsubscribeFromParticipantEvents()
        {
            if (!participantEventsSubscribed)
                return;

            VivoxService.Instance.ParticipantAddedToChannel -= OnParticipantAdded;
            VivoxService.Instance.ParticipantRemovedFromChannel -= OnParticipantRemoved;
            participantEventsSubscribed = false;
        }

        private void OnParticipantAdded(VivoxParticipant participant)
        {
            if (participant.ChannelName == CurrentChannel)
                ParticipantJoined?.Invoke(participant);
        }

        private void OnParticipantRemoved(VivoxParticipant participant)
        {
            if (participant.ChannelName == CurrentChannel)
                ParticipantLeft?.Invoke(participant);
        }

        private static string MakeChannelName(string tableId)
        {
            if (string.IsNullOrWhiteSpace(tableId))
                throw new ArgumentException("Table ID cannot be empty.", nameof(tableId));

            // Vivox channel names should be stable, unique IDs rather than user text.
            string normalized = tableId.Trim().ToLowerInvariant();
            foreach (char character in normalized)
            {
                bool allowed = (character >= 'a' && character <= 'z') ||
                               (character >= '0' && character <= '9') ||
                               character == '-' || character == '_';
                if (!allowed)
                    throw new ArgumentException("Table ID may contain only a-z, 0-9, '-' and '_'.", nameof(tableId));
            }

            return "table-" + normalized;
        }

        private void EnsureReady()
        {
            if (!IsReady)
                throw new InvalidOperationException("Call InitializeAsync before using voice chat.");
        }

        private async void OnApplicationQuit()
        {
            if (IsReady)
            {
                try
                {
                    await LogoutAsync();
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"Voice chat shutdown failed: {exception.Message}");
                }
            }
        }

        private void OnDestroy()
        {
            UnsubscribeFromParticipantEvents();
            if (Instance == this)
                Instance = null;
        }
    }
}
