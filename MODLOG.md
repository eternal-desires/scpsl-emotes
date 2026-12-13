# SCP:SL Emotes — MODLOG

## Goal
Server-side emotes for SCP: Secret Laboratory (public beta), modelled on Sligili's
Lethal Company "More_Emotes" 1.3.3. Done = works on a local server with the real client + short clip.

## Versions / paths
- Client: Steam app 700330, branch `publicbeta`, buildid 27362965, Unity 6000.4.11f1, IL2CPP,
  ships `SL-AC.dll` (client anti-cheat) -> client is OFF LIMITS. Server-side only (user agreed 2026-12-13).
- Dedicated server: app 996560 branch `public-beta` buildid 27344072, installed via SteamCMD to
  `~\scpsl-lab\server` (SteamCMD at `~\scpsl-lab\steamcmd`;
  old steamcdn-media.akamaihd.net no longer resolves, use cdn.cloudflare.steamstatic.com).
- LabAPI 2.0.0 is built into the server (SCPSL_Data/Managed/LabApi.dll). No extra loader.
- Decompiled (NOT in repo): `~/scpsl-decomp/nw` (Northwood.SCPSL.dll = the real game code; in 15.0
  Assembly-CSharp.dll is a near-empty stub), `~/scpsl-decomp/labapi`, `~/scpsl-decomp/mirror`,
  `~/scpsl-decomp/lc-moreemotes` (reference mod).
- LabAPI data dir: `%APPDATA%/SCP Secret Laboratory/LabAPI/{plugins,dependencies,configs}` unless
  `hoster_policy.txt` in the server dir contains `gamedir_for_configs: true` -> `<server>/AppData/...`.
  Lab uses the hoster policy so the user's real AppData is untouched.

## Reference: More_Emotes design
- Emotes: Middle Finger(3), Clap(4), Shy(5), Griddy(6), Twerk(7), Salute(8), Prisyadka(9), Sign(0);
  emote wheel on V. Double-press Middle Finger / Clap -> alternate variant (+1000 id).
- InventoryCheck: most emotes need empty hands. 0.5 s cooldown between emotes.
- Emote stops when the player moves / sprints / crouches (CheckConditionsForEmote); Griddy/Prisyadka
  are the exceptions. Sign = text entered by the player, shown on a held sign.

## Route
Server-side LabAPI plugin (C#, net48). Input via Server-Specific Settings (SSKeybindSetting etc.,
shown in client Settings > Server-specific). Output via whatever the server can sync:
TextToy / PrimitiveObjectToy / SpeakerToy(AudioTransmitter) / EmotionSync / FPC sync data.

## Findings (all verified in the real 15.0 beta client unless noted)
1. **No remote crouch pose.** The third-person animator only uses Forward/Strafe/Speed/Grounded and the
   look angles; `UpdateCrouching` only runs for the local player. Spoofing the Crouching movement state
   does nothing visible. Emotes therefore animate with yaw, pitch, a height offset and the grounded bit.
2. **Pose spoofing** = Harmony postfix on private static `FpcServerPositionDistributor.GetNewSyncData`
   (per receiver, skips the emoter's own client), rebuilding FpcSyncData bytes and updating
   `PreviouslySent`. Hop = position +y with grounded=false -> client plays the airborne pose.
3. **Full-body dance** = spoof the emoter's role to Scp3114 for observers via the public static
   `FpcServerPositionDistributor.RoleSyncEvent`, then send a hand-built SubroutineMessage (Scp3114Dance,
   dancing=true, random dance id). The template's `SyncIndex` throws on the server; use
   `Array.IndexOf(AllSubroutines, dance) + 1` (= 13). Observers see the 3114 name tag, so a TextToy
   name label floats above.
4. **Server-specific settings on the 15.0 beta client:** the client receives the pack and answers with
   all values, but the new JankUI settings menu has no Server-specific tab, never sends
   SSSUserStatusReport (version stays 0) and never reports keybind presses. So SSS keybinds do NOT work
   on this beta client (kept in the plugin for clients that show the tab).
5. **Working input on the beta:** client console `.emote <name>` and the game's own `cmdbind`.
   `cmdbind` rejects names like `Alpha6`, accepts numeric Unity KeyCodes (`cmdbind 54 .emote dance`)
   and single letters. `.emote binds` prints ready lines. Default hotkeys of this user: 1, 2, G, X, LCtrl
   (registry.txt CustomHotkeyDefinitions) -> Nod moved off 2 onto Minus.
6. **TextToy:** LabAPI `TextToy.Create(pos, rot, scale, parent)` sets the WORLD pose even with a parent
   (Instantiate(parent) then SetPositionAndRotation). Admin toys sync their LOCAL pose, so set
   `Transform.SetLocalPositionAndRotation` after spawning. Text reads from the toy's back: rotate 180.
   Scale 1 is enormous; ~0.07 is a name tag. A bold glyph is ~0.046 m wide at scale 0.1.
   `<mark>` backgrounds don't render -> the Sign is a PrimitiveObjectToy cube board + stick + text.
7. **Driving the client with computer-use:** very short key taps are missed (Unity polls per frame) ->
   use hold_key 0.15 s, even for Enter in the console. Mouse look works but is very sensitive. Stale
   "Disconnected" dialogs stack after each softrestart; close them all before playing.
8. **Audio capture:** `um win record` process loopback returned pure silence for SCPSL.exe (no ambience
   either), so the Clap SpeakerToy audio could not be verified by recording. Unverified by ear.
9. LocalAdmin under piped stdin needs `--skipHomeCheck --noSetCursor --noTerminalTitle
   --disableTrueColor`; use `softrestart`, not `restart`. RA commands from the console need a `/` prefix.
   Set `afk_time: 0` in the lab's config_gameplay.txt or the idle test client is kicked.
10. **Own-model dance + third-person camera (follow-up request).**
    - Third person: send the dancer's OWN client a hand-built RoleSyncInfo for Scp3114 (flags byte +
      RelativePosition + ushort syncH), then the dance RPC. `Scp3114Dance` on the local player raises the
      camera distance and shows the model. A movement key makes the client send the 3114 "stop dancing"
      cmd. The server's `SubroutineMessage.ServerApplyTrigger` would ignore it (role mismatch), so a
      Harmony prefix catches index 13 + role Scp3114 and stops the emote. Verified: W ends the dance and
      the camera together, server log "stopped Dance (moved)".
    - Restore = `RoleSyncInfo(hub, realRole, hub)` with `role.ServerSpawnFlags` temporarily `None`.
      Otherwise the ShowIntroScreen flag (4) replays the "YOU ARE SCIENTIST" intro.
    - Own model: `Scp3114Identity` RPC payload is [double NextUse][double InitialTime]
      [WriteNetworkBehaviour(BasicRagdoll)][byte UnitNameId][byte Status] (None 0, Equipping 1,
      Active 2); identity sync index = 1. The disguise source is a LabAPI ragdoll of the dancer's role
      (scale 0.01, frozen, owner = dancer; owner null crashes `Scp953GrapplePhysicsSimulator`).
    - `Scp3114FakeModelManager` copies skeleton bones into the disguise model only when `_trackBones`:
      Equipping (lerp by a curve that falls to ~0 by the end: the equip animation rises from a pile
      and ends standing), None after Active (Reveal material, skin dissolves at once), or Active when
      the viewer is an SCP. Non-SCP observers therefore can't see the own-model dance. Tested status
      sequences (1, 01 every 1.5 s, 21 every 0.25 s, 10, 1 then 0) all gave a skeleton, a pulse or a
      standing human.
    - Result: the dancer (now SCP-side on their own client) gets Active and sees their own role model,
      semi-transparent over the skeleton, dancing. Others see the real model doing a pose dance
      (3 routines). `dance_own_model: false` brings back the skeleton for everyone.
    - Dead end: an RA command that reflected over `Scp3114FakeModelManager` fields and evaluated its
      AnimationCurves hung the server main thread (softrestart never ran). Killed it by PID, then
      measured the curves by eye instead.

## Verification (2026-12-13, lab server + real client, dummy as the emoter)
- Dance: full-body 3114 skeleton dance, different poses frame to frame, "♪ Dummy ♪" label; stop restores
  the human model. Spin, Nod, Shy, Rage, Hop (airborne), Salute ("o7"), Sign (placard, short and long
  text wrapping) all seen on screen. `.emote salute` from the client console -> "Emoting: Salute";
  `cmdbind 54 .emote dance` then pressing 6 -> server log "eternity started Dance".
- Clip: `showcase.mp4` (25 s) cut from `captures/showcase-raw.mkv` with `captures/edl.json`.
- Lab helpers (outside repo): `~/scpsl-lab/run-server.sh`, `setup-scene.sh`, `showcase-take.sh`.
- Client bind file backed up to `~/scpsl-lab/backup-client/` and restored after testing.
