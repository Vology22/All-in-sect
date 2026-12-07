# Vivox prototype

The Unity scenes use the poker server for table voice and text chat. This document describes the earlier standalone Vivox component, which is not attached to those scenes.

## Configure Unity

1. Open `project/` in Unity 6. The Vivox and Authentication packages are listed in `Packages/manifest.json`.
2. Link this Unity project to a Unity Cloud project, then enable **Vivox Voice and Text Chat** in the Unity Dashboard.
3. In **Edit > Project Settings > Services**, confirm that the project ID and Vivox credentials are loaded. Do not enable Vivox **Test Mode** in a release build.
4. Request microphone permission before calling `JoinTableAsync` on platforms that require it (Windows, macOS, Android, iOS). On Android, request `RECORD_AUDIO` at runtime.

## Add the component

Create a GameObject named `VoiceChat` in the first scene and attach `VoiceChatManager`. It persists between scenes. After the game has a player name and a table ID, call:

```csharp
await VoiceChatManager.Instance.InitializeAsync(playerName);
await VoiceChatManager.Instance.JoinTableAsync(tableId);
```

The player names are shown in the Vivox roster. Every player at one table must join with the same stable `tableId`; different tables must use different IDs. When the player exits a table, call `LeaveTableAsync`. Bind a mute button to `SetMicrophoneMuted(true/false)`. Listen to `ParticipantJoined` and `ParticipantLeft` to update the roster UI. `SetParticipantMuted(playerId, true/false)` mutes another player only for the local user.

For the repository's current single-table prototype, use the same fixed ID for both clients (for example, `main`). Do not use a player's display name as a table ID.

## Identity and access control

This starter uses Unity Authentication's anonymous sign-in to give Vivox a client identity. It is enough to prototype voice, but it does not connect the Vivox identity to the poker server's bearer token. Before public release, authenticate voice through a trusted backend and issue Vivox Access Tokens (VATs) server-side; never ship Vivox signing secrets in Unity. Have the server authorize which table channel each player may join. Channel names are identifiers, not passwords.

## Troubleshooting

- Confirm both clients use the same Unity Cloud project and the same table ID.
- Check the OS microphone permission and selected input device.
- Confirm the player joined the voice channel after their Unity/Vivox login completed.
- Vivox is a hosted service, so an active internet connection is required even if poker gameplay is running locally.
