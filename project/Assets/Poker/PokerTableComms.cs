using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace AllInSect
{
    internal sealed class PokerTableComms : MonoBehaviour
    {
        private const int SampleRate = 16_000;
        private const int FrameSamples = 1_200;
        private const int FrameBytes = FrameSamples * 2;
        private const string ChatRoute = "/table/chat";
        private const string VoiceRoute = "/table/voice";
        private readonly Dictionary<string, Speaker> speakers = new();
        private PokerTableUI ui;
        private Func<string, string, string, UnityWebRequest> createRequest;
        private bool connected, readingChat, sendingChat, readingVoice, sendingVoice, chatSynced;
        private bool voiceOn = true, voiceReady, talkingKey, micFailed, skipBacklog, capturedAudio;
        private long chatCursor, voiceCursor;
        private float nextChat, nextVoice, nextSpeakerCleanup, micStarted, voiceErrorUntil;
        private string activeSpeaker;
        private float speakingUntil;
        private AudioClip microphone;
        private string micDevice;
        private int readFrame, captureFrames;
        private float[] capture;

        internal void Initialize(PokerTableUI view, Func<string, string, string, UnityWebRequest> requestFactory)
        {
            ui = view;
            createRequest = requestFactory;
            ui.ChatRequested += SendChat;
            ui.VoiceToggleRequested += ToggleVoice;
        }

        internal void Connect()
        {
            connected = true;
            skipBacklog = true;
        }

        internal void Disconnect()
        {
            connected = false;
            StopAllCoroutines();
            StopMicrophone();
            ClearSpeakers();
            readingChat = sendingChat = readingVoice = sendingVoice = voiceReady = talkingKey = micFailed = chatSynced = false;
            chatCursor = voiceCursor = 0;
            nextChat = nextVoice = voiceErrorUntil = 0;
            if (ui != null) ui.ResetChat();
        }

        internal void Tick(bool talk)
        {
            if (!connected) return;
            var now = Time.unscaledTime;
            if (!readingChat && now >= nextChat) StartCoroutine(PollChat());
            if (voiceOn && !readingVoice && now >= nextVoice) StartCoroutine(PollVoice());

            bool wantsMic = talk && voiceOn && voiceReady;
            if (wantsMic != talkingKey)
            {
                talkingKey = wantsMic;
                if (wantsMic) StartMicrophone();
                else StopMicrophone();
            }
            if (microphone != null) CaptureVoice(now);

            if (now >= nextSpeakerCleanup)
            {
                nextSpeakerCleanup = now + 2;
                foreach (var name in speakers.Where(pair => now - pair.Value.LastHeard > 4)
                    .Select(pair => pair.Key).ToArray())
                {
                    speakers[name].Dispose();
                    speakers.Remove(name);
                }
            }

            ui.SetVoiceStatus(!voiceOn ? "VOICE OFF" : !voiceReady || now < voiceErrorUntil ? "VOICE UNAVAILABLE"
                : micFailed ? "MIC UNAVAILABLE" : microphone != null ? "TALKING"
                : now < speakingUntil ? activeSpeaker : "HOLD V TO TALK", microphone != null || voiceOn && now < speakingUntil);
        }

        private void ToggleVoice()
        {
            if (!connected) return;
            voiceOn = !voiceOn;
            if (voiceOn)
            {
                skipBacklog = true;
                nextVoice = 0;
            }
            else
            {
                StopMicrophone();
                ClearSpeakers();
            }
        }

        private void SendChat(string text)
        {
            if (!connected || sendingChat || string.IsNullOrWhiteSpace(text)) return;
            StartCoroutine(PostChat(text.Trim()));
        }

        private IEnumerator PostChat(string text)
        {
            sendingChat = true;
            ui.SetChatSending(true);
            using var request = createRequest("POST", ChatRoute, JsonUtility.ToJson(new ChatInput { text = text }));
            yield return request.SendWebRequest();
            sendingChat = false;
            ui.SetChatSending(false);
            if (request.result == UnityWebRequest.Result.Success)
            {
                ui.ChatSent(text);
                nextChat = 0;
            }
            else ui.SetChatError(request.responseCode == 429 ? "Wait a moment and try again." : "Message could not be sent.");
        }

        private IEnumerator PollChat()
        {
            readingChat = true;
            using var request = createRequest("GET", $"{ChatRoute}?after={chatCursor}", null);
            yield return request.SendWebRequest();
            readingChat = false;
            bool ok = request.result == UnityWebRequest.Result.Success;
            nextChat = Time.unscaledTime + (ok ? .65f : 2f);
            if (!ok) yield break;

            var reply = JsonUtility.FromJson<ChatReply>(request.downloadHandler.text);
            if (reply?.messages == null) yield break;
            foreach (var entry in reply.messages)
            {
                if (entry.id <= chatCursor) continue;
                chatCursor = entry.id;
                ui.AddChatMessage(entry.name, entry.text, chatSynced);
            }
            chatSynced = true;
        }

        private IEnumerator PollVoice()
        {
            readingVoice = true;
            using var request = createRequest("GET", $"{VoiceRoute}?after={voiceCursor}", null);
            request.timeout = 2;
            yield return request.SendWebRequest();
            readingVoice = false;
            voiceReady = request.result == UnityWebRequest.Result.Success;
            nextVoice = Time.unscaledTime + (voiceReady ? .085f : 1.5f);
            if (!voiceReady) yield break;

            var reply = JsonUtility.FromJson<VoiceReply>(request.downloadHandler.text);
            if (reply?.frames == null) yield break;
            voiceCursor = reply.cursor;
            if (!voiceOn) yield break;
            if (skipBacklog)
            {
                skipBacklog = false;
                yield break;
            }

            foreach (var frame in reply.frames)
            {
                if (string.IsNullOrEmpty(frame.name) || string.IsNullOrEmpty(frame.samples)) continue;
                byte[] bytes;
                try { bytes = Convert.FromBase64String(frame.samples); }
                catch (FormatException) { continue; }
                if (bytes.Length != FrameBytes) continue;
                if (!speakers.TryGetValue(frame.name, out var speaker))
                {
                    speaker = new Speaker(transform, frame.name);
                    speakers.Add(frame.name, speaker);
                }
                speaker.Append(bytes, Time.unscaledTime);
                activeSpeaker = frame.name + " IS TALKING";
                speakingUntil = Time.unscaledTime + .45f;
            }
        }
        private void StartMicrophone()
        {
            micFailed = true;
            var devices = Microphone.devices;
            if (devices.Length == 0) return;
            micDevice = devices[0];
            Microphone.GetDeviceCaps(micDevice, out var minimum, out var maximum);
            int frequency = maximum > 0 ? Mathf.Clamp(SampleRate, minimum, maximum) : SampleRate;
            microphone = Microphone.Start(micDevice, true, 1, frequency);
            if (microphone == null) return;

            micFailed = false;
            capturedAudio = false;
            micStarted = Time.unscaledTime;
            readFrame = 0;
            captureFrames = Mathf.Max(1, Mathf.RoundToInt((float)FrameSamples * microphone.frequency / SampleRate));
            capture = new float[captureFrames * microphone.channels];
        }

        private void CaptureVoice(float now)
        {
            int write = Microphone.GetPosition(micDevice);
            if (write <= 0 && now - micStarted > 1.2f && (!capturedAudio || !Microphone.IsRecording(micDevice)))
            {
                StopMicrophone();
                micFailed = true;
                return;
            }
            if (write < 0 || sendingVoice) return;

            int total = microphone.samples;
            int available = (write - readFrame + total) % total;
            if (available < captureFrames) return;
            if (available > captureFrames * 3)
                readFrame = (write - captureFrames + total) % total;
            var samples = new byte[FrameBytes];
            if (!microphone.GetData(capture, readFrame)) return;
            capturedAudio = true;
            readFrame = (readFrame + captureFrames) % total;

            int channels = microphone.channels;
            for (int i = 0; i < FrameSamples; i++)
            {
                int start = i * captureFrames / FrameSamples;
                int end = Mathf.Max(start + 1, (i + 1) * captureFrames / FrameSamples);
                float sum = 0;
                for (int frame = start * channels; frame < end * channels; frame++)
                    sum += capture[frame];
                int value = Mathf.RoundToInt(Mathf.Clamp(sum / ((end - start) * channels), -1f, 1f) * 32767);
                samples[2 * i] = (byte)value;
                samples[2 * i + 1] = (byte)(value >> 8);
            }
            StartCoroutine(PostVoice(samples));
        }

        private IEnumerator PostVoice(byte[] samples)
        {
            sendingVoice = true;
            using var request = createRequest("POST", VoiceRoute,
                JsonUtility.ToJson(new VoiceInput { samples = Convert.ToBase64String(samples) }));
            request.timeout = 2;
            yield return request.SendWebRequest();
            sendingVoice = false;
            if (request.result != UnityWebRequest.Result.Success && request.responseCode != 429)
                voiceErrorUntil = Time.unscaledTime + 1;
        }

        private void StopMicrophone()
        {
            if (microphone == null) return;
            Microphone.End(micDevice);
            Destroy(microphone);
            microphone = null;
            capture = null;
        }

        private void ClearSpeakers()
        {
            foreach (var speaker in speakers.Values) speaker.Dispose();
            speakers.Clear();
            speakingUntil = 0;
        }

        private void OnDisable() => Disconnect();

        [Serializable] private sealed class ChatInput { public string text; }
        [Serializable] private sealed class ChatReply { public ChatMessage[] messages; }
        [Serializable] private sealed class ChatMessage { public long id; public string name, text; }
        [Serializable] private sealed class VoiceInput { public string samples; }
        [Serializable] private sealed class VoiceReply { public long cursor; public VoiceFrame[] frames; }
        [Serializable] private sealed class VoiceFrame { public string name, samples; }

        private sealed class Speaker : IDisposable
        {
            private readonly Queue<float> samples = new();
            private readonly AudioSource source;
            private readonly AudioClip clip;
            private bool needsPreroll = true;
            public float LastHeard { get; private set; }

            public Speaker(Transform parent, string name)
            {
                var node = new GameObject("Voice · " + name);
                node.transform.SetParent(parent, false);
                source = node.AddComponent<AudioSource>();
                source.loop = true;
                source.playOnAwake = false;
                source.spatialBlend = 0;
                source.volume = 1;
                clip = AudioClip.Create("Table voice", SampleRate * 2, 1, SampleRate, true, Fill);
                source.clip = clip;
            }

            public void Append(byte[] bytes, float now)
            {
                float gain = GameSession.VoiceVolume / 32768f;
                lock (samples)
                {
                    if (needsPreroll)
                    {
                        for (int i = 0; i < FrameSamples; i++) samples.Enqueue(0);
                        needsPreroll = false;
                    }
                    while (samples.Count > FrameSamples * 3) samples.Dequeue();
                    for (int i = 0; i < bytes.Length; i += 2)
                        samples.Enqueue(Mathf.Clamp(unchecked((short)(bytes[i] | bytes[i + 1] << 8)) * gain, -1, 1));
                }
                LastHeard = now;
                if (!source.isPlaying) source.Play();
            }

            private void Fill(float[] data)
            {
                lock (samples)
                {
                    int count = Math.Min(data.Length, samples.Count);
                    for (int i = 0; i < count; i++) data[i] = samples.Dequeue();
                    Array.Clear(data, count, data.Length - count);
                    if (count < data.Length) needsPreroll = true;
                }
            }

            public void Dispose()
            {
                source.Stop();
                Destroy(clip);
                Destroy(source.gameObject);
            }
        }
    }
}
