sealed partial class HoldemTable
{
    private const int ChatLimit = 48;
    private const int VoicePacketBytes = 2_400;
    private const int VoiceBatchLimit = 4;
    private const int VoiceFrameIntervalMs = 40;
    private const int VoiceBurstMs = VoiceBatchLimit * VoiceFrameIntervalMs;
    private const int VoiceLifetimeMs = 850;
    private readonly Queue<ChatMessage> chatMessages = new();
    private readonly Queue<VoiceFrame> voiceFrames = new();
    private long chatId, voiceId;

    public object ReadChat(long playerId, long after)
    {
        lock (gate)
        {
            FindSeat(playerId);
            return new { messages = chatMessages.Where(message => message.Id > after).ToArray() };
        }
    }

    public object WriteChat(long playerId, string? text)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 240 || text.Any(char.IsControl))
            throw new TableError("Write a message of 1–240 characters on one line.", 400);

        lock (gate)
        {
            var seat = FindSeat(playerId);
            var now = Environment.TickCount64;
            if (now < seat.NextChatAt) throw new TableError("Wait a moment before sending another message.", 429);
            seat.NextChatAt = now + 650;
            chatMessages.Enqueue(new ChatMessage(++chatId, seat.Name, text));
            if (chatMessages.Count > ChatLimit) chatMessages.Dequeue();
            return new { sent = true };
        }
    }

    public object ReadVoice(long playerId, long after)
    {
        lock (gate)
        {
            FindSeat(playerId);
            PruneVoice(Environment.TickCount64);
            return new
            {
                cursor = voiceId,
                maxBatchFrames = VoiceBatchLimit,
                frames = voiceFrames.Where(frame => frame.Id > after && frame.Sender != playerId)
                    .Select(frame => new { frame.Name, frame.Samples }).ToArray()
            };
        }
    }

    public object WriteVoice(long playerId, byte[]? samples)
    {
        if (samples == null || samples.Length < VoicePacketBytes ||
            samples.Length > VoiceBatchLimit * VoicePacketBytes || samples.Length % VoicePacketBytes != 0)
            throw new TableError("Invalid voice frame.", 400);

        lock (gate)
        {
            var seat = FindSeat(playerId);
            var now = Environment.TickCount64;
            int count = samples.Length / VoicePacketBytes;
            long next = Math.Max(seat.NextVoiceAt, now - VoiceBurstMs) + count * VoiceFrameIntervalMs;
            if (next > now) throw new TableError("Voice frames are arriving too quickly.", 429);
            seat.NextVoiceAt = next;
            PruneVoice(now);
            for (int offset = 0; offset < samples.Length; offset += VoicePacketBytes)
            {
                var frame = count == 1 ? samples : samples.AsSpan(offset, VoicePacketBytes).ToArray();
                voiceFrames.Enqueue(new VoiceFrame(++voiceId, now, playerId, seat.Name, frame));
            }
            return new { sent = true };
        }
    }

    private void PruneVoice(long now)
    {
        while (voiceFrames.TryPeek(out var frame) && now - frame.ReceivedAt >= VoiceLifetimeMs)
            voiceFrames.Dequeue();
    }

    private sealed record ChatMessage(long Id, string Name, string Text);
    private sealed record VoiceFrame(long Id, long ReceivedAt, long Sender, string Name, byte[] Samples);
}
