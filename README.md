# Emotes for SCP: Secret Laboratory

A **server-side** LabAPI plugin that lets players emote: nod, rage, clap, act shy, dance, hop, salute,
spin and hold up a sign with their own text. Players need **no mods**. Everything is done with things
the server already syncs to every client. Built for and tested on the **15.0 public beta**
(dedicated server `public-beta` branch, LabAPI 2.0.0).

The emote set and rules follow Sligili's Lethal Company mod **More_Emotes**:
- quick keys on the number row;
- press an emote again for its variant;
- a short cooldown;
- some emotes need empty hands;
- moving cancels an emote, except Sign.

## Emotes

| Emote | Suggested key | What others see |
|---|---|---|
| Nod | `-` | head nods; press again to shake "no" |
| Rage | `3` | angry face, furious head shake and stomps |
| Clap | `4` | clapping sound from the player (press again to clap faster); empty hands |
| Shy | `5` | awkward smile, looks at their feet and sways (humans) |
| Dance | `6` | full-body dance: you're shown as SCP-3114's skeleton dancing, with your name above; press again for another dance; empty hands |
| Hop | `7` | bounces on the spot |
| Salute | `8` | snaps to attention with an "o7"; empty hands |
| Spin | `9` | spins on the spot; press again to spin faster |
| Sign | `0` | holds up a cardboard sign with your text; you can walk with it |

## How players use it
- Console (`~`): `.emote <name>`, `.emote stop`, `.emote sign <your text>`.
- **Keys:** run `.emote binds` in the console. It prints lines like `cmdbind 54 .emote dance`; paste the
  ones you want. `cmdbind` is the game's own key binder, and it wants numeric key codes.
- On game builds that show the **Settings > Server-specific** tab, the emotes also appear there as
  rebindable keybinds, together with an emote picker and a sign-text box. The 15.0 public-beta client
  doesn't show that tab yet, so use `cmdbind` there.

Admins (Remote Admin): `emote <playerId|*> <name|stop> [sign text]`.

## Install
1. Build (`dotnet build -c Release` in `src/`; set `SlServerDir` to your server folder), or take
   `ScpSlEmotes.dll` from a release.
2. Copy `ScpSlEmotes.dll` to `LabAPI/plugins/global/`. Copy `0Harmony.dll` (Lib.Harmony 2.4.2, net48)
   to `LabAPI/dependencies/global/`. Both live under `%APPDATA%/SCP Secret Laboratory/` or the server's
   `AppData/`, depending on your hoster policy.
3. Restart the server. The config appears at `LabAPI/configs/<port>/Emotes/config.yml`: cooldown, max
   duration, cancel distance, inventory check, SCPs allowed, disabled emotes, skeleton dance on/off,
   sound volume, default sign text and length, settings id base, debug.

## How it works (short)
- **Poses:**
  - A Harmony postfix on `FpcServerPositionDistributor.GetNewSyncData` rewrites the movement data each
    observer receives: yaw, pitch, a height offset and the grounded flag. The emoter's own view is
    untouched.
  - The game has no third-person crouch pose for other players, so Hop uses a real airborne pose.
- **Dance:** for observers, the dancer's role is reported as SCP-3114 and its dance is triggered. The
  real role, health and items never change. Stopping restores the normal model.
- **Props:** name label, "o7" and the sign are admin toys (TextToy and PrimitiveObjectToy) parented to
  the player.
- **Sound:** Clap is a procedural clap played through a SpeakerToy.
- **Mood:** emotions such as Happy, Angry and AwkwardSmile use the game's face sync.

## Known limits
- No arm or hand animations: the server can only drive look direction, position, grounded state and
  face. That's why clap, salute and sign use sound and props.
- The Clap sound wasn't confirmed by recording on the beta: process-audio capture of the client
  returned silence.
- While dancing, other players see the SCP-3114 skeleton and its "SCP-3114" tag, with your name floating
  above it. Turn it off with `skeleton_dance: false`.

## Credits
- Inspired by **More_Emotes** by Sligili (Lethal Company). No code or assets were copied.
- SCP: Secret Laboratory by Northwood Studios. LabAPI by Northwood. Harmony by Andreas Pardeike.
- Built with AI assistance (Claude) and tested on a local server with the real game client.

## License
MIT. See [LICENSE](LICENSE). SCP: Secret Laboratory and its assets belong to Northwood Studios and are not included.
