# SCP:SL Emotes — MODLOG

## Goal
Server-side emotes for SCP: Secret Laboratory (public beta), modelled on Sligili's
Lethal Company "More_Emotes" 1.3.3. Done = works on a local server with the real client + short clip.

## Versions / paths
- Client: Steam app 700330, branch `publicbeta`, buildid 27362965, Unity 6000.4.11f1, IL2CPP,
  ships `SL-AC.dll` (client anti-cheat) -> client is OFF LIMITS. Server-side only (user agreed 2026-12-13).
- Dedicated server: app 996560 branch `public-beta` buildid 27344072, installed via SteamCMD to
  `C:\Users\eternity\scpsl-lab\server` (SteamCMD at `C:\Users\eternity\scpsl-lab\steamcmd`;
  old steamcdn-media.akamaihd.net no longer resolves, use cdn.cloudflare.steamstatic.com).
- LabAPI 2.0.0 is built into the server (SCPSL_Data/Managed/LabApi.dll). No extra loader.
- Decompiled (NOT in repo): `~/scpsl-decomp/acs` (Assembly-CSharp), `~/scpsl-decomp/labapi`,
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
