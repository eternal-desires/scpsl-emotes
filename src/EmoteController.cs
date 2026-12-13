using System;
using System.Collections.Generic;
using LabApi.Features.Console;
using LabApi.Features.Wrappers;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.FirstPersonControl.Thirdperson.Subcontrollers;
using UnityEngine;
using Logger = LabApi.Features.Console.Logger;

namespace ScpSlEmotes;

/// <summary>One running emote on one player.</summary>
internal sealed class ActiveEmote
{
    public EmoteType Type;
    public float StartTime;
    public Vector3 StartPosition;
    public float BaseYaw;
    public float BasePitch;
    /// <summary>Second press of the same key (More_Emotes' "alternate" emotes: faster clap, both fingers...).</summary>
    public int Variant;
    public EmotionPresetType? PreviousEmotion;
    public float NextSoundTime;
    public readonly List<AdminToy> Toys = new();
    public SpeakerToy Speaker;
}

public static class EmoteController
{
    private static readonly Dictionary<uint, ActiveEmote> Active = new();
    private static readonly Dictionary<uint, float> LastStart = new();
    private static readonly System.Random Rng = new();

    private static EmoteConfig Config => EmotesPlugin.Instance.Config;

    public static bool IsEmoting(Player p) => p != null && Active.ContainsKey(p.ReferenceHub.netId);

    public static EmoteType Current(Player p) =>
        p != null && Active.TryGetValue(p.ReferenceHub.netId, out ActiveEmote e) ? e.Type : EmoteType.None;

    /// <summary>Entry point for keybinds, the "play selected" key and the .emote command.</summary>
    public static bool TryTrigger(Player player, EmoteType type, out string response)
    {
        response = null;
        EmoteDefinition def = EmoteDefinition.Get(type);
        if (player == null || def == null)
        {
            response = "Unknown emote.";
            return false;
        }

        uint id = player.ReferenceHub.netId;

        // Pressing the key of the emote you're doing: alternate variant (More_Emotes double press),
        // or stop for emotes without a variant.
        if (Active.TryGetValue(id, out ActiveEmote running) && running.Type == type)
        {
            if (Time.time - running.StartTime < Config.Cooldown)
                return false;

            if (type is EmoteType.Clap or EmoteType.Dance or EmoteType.Nod or EmoteType.Spin)
            {
                running.Variant++;
                running.StartTime = Time.time;
                if (type == EmoteType.Dance && SkeletonDance.IsDancing(player.ReferenceHub))
                    SkeletonDance.Start(player.ReferenceHub, (byte)Rng.Next(0, 256), !Config.DanceOwnModel, Config.DanceThirdPerson);
                response = $"{def.Label} (variant {running.Variant + 1})";
                return true;
            }

            Stop(player, "toggled off");
            response = $"Stopped {def.Label}.";
            return true;
        }

        if (!CanEmote(player, def, out response))
        {
            player.SendHint($"<size=22><color=#ff7777>{response}</color></size>", 2f);
            return false;
        }

        if (LastStart.TryGetValue(id, out float last) && Time.time - last < Config.Cooldown)
            return false;

        Stop(player, "replaced");
        Start(player, def);
        LastStart[id] = Time.time;
        response = $"Emoting: {def.Label}";
        return true;
    }

    private static bool CanEmote(Player player, EmoteDefinition def, out string reason)
    {
        reason = null;
        if (Config.DisabledEmotes.Contains(def.Type))
        {
            reason = "That emote is disabled on this server.";
            return false;
        }

        if (!player.IsAlive || player.RoleBase is not IFpcRole)
        {
            reason = "You can't emote right now.";
            return false;
        }

        bool human = player.IsHuman;
        if (!human && (def.HumanOnly || !Config.AllowScps))
        {
            reason = $"{def.Label} only works as a human.";
            return false;
        }

        if (Config.InventoryCheck && def.NeedsEmptyHands && player.CurrentItem != null)
        {
            reason = "Holster your item first.";
            return false;
        }

        if (player.IsDisarmed && def.Type != EmoteType.Shy && def.Type != EmoteType.Nod)
        {
            reason = "You're cuffed.";
            return false;
        }

        return true;
    }

    private static void Start(Player player, EmoteDefinition def)
    {
        Vector2 look = player.LookRotation; // (vertical, horizontal)
        var e = new ActiveEmote
        {
            Type = def.Type,
            StartTime = Time.time,
            StartPosition = player.Position,
            BasePitch = look.x,
            BaseYaw = look.y,
        };
        Active[player.ReferenceHub.netId] = e;

        if (player.IsHuman)
        {
            EmotionPresetType? emotion = def.Type switch
            {
                EmoteType.Nod => EmotionPresetType.Happy,
                EmoteType.Rage => EmotionPresetType.Angry,
                EmoteType.Clap => EmotionPresetType.Happy,
                EmoteType.Shy => EmotionPresetType.AwkwardSmile,
                EmoteType.Hop => EmotionPresetType.Happy,
                EmoteType.Salute => EmotionPresetType.Chad,
                EmoteType.Spin => EmotionPresetType.Happy,
                _ => null,
            };
            if (emotion.HasValue)
            {
                e.PreviousEmotion = player.Emotion;
                player.Emotion = emotion.Value;
            }
        }

        switch (def.Type)
        {
            case EmoteType.Dance when Config.SkeletonDance && player.IsHuman:
                SkeletonDance.Start(player.ReferenceHub, (byte)Rng.Next(0, 256), !Config.DanceOwnModel, Config.DanceThirdPerson);
                // Others see SCP-3114's name tag on the skeleton, so float the real name above it.
                if (SkeletonDance.ShowsSkeletonToOthers(player.ReferenceHub))
                    SpawnText(player, e, $"<b><color=#ffd84d>\u266A {player.Nickname} \u266A</color></b>", new Vector3(0f, 1.05f, 0f), 0.07f);
                break;
            case EmoteType.Sign:
                SpawnSign(player, e);
                break;
            case EmoteType.Salute:
                SpawnText(player, e, "<b>o7</b>", new Vector3(0.3f, 0.95f, 0.15f), 0.09f);
                break;
            case EmoteType.Clap:
                e.Speaker = SpawnSpeaker(player);
                break;
        }

        if (Config.Debug)
            Logger.Info($"[Emotes] {player.Nickname} started {def.Label}");
    }

    public static void Stop(Player player, string reason)
    {
        if (player == null || !Active.TryGetValue(player.ReferenceHub.netId, out ActiveEmote e))
            return;
        Active.Remove(player.ReferenceHub.netId);
        Cleanup(player.ReferenceHub, e);
        if (e.PreviousEmotion.HasValue && player.IsAlive && player.IsHuman)
            player.Emotion = e.PreviousEmotion.Value;
        if (Config.Debug)
            Logger.Info($"[Emotes] {player.Nickname} stopped {e.Type} ({reason})");
    }

    private static void Cleanup(ReferenceHub hub, ActiveEmote e)
    {
        PoseOverride.Clear(hub);
        SkeletonDance.Stop(hub);
        foreach (AdminToy toy in e.Toys)
        {
            try { toy?.Destroy(); } catch { /* already gone */ }
        }

        e.Toys.Clear();
        if (e.Speaker != null)
        {
            try { e.Speaker.Stop(); e.Speaker.Destroy(); } catch { /* already gone */ }
            SpeakerIds.Release(e.Speaker.ControllerId);
            e.Speaker = null;
        }
    }

    public static void StopAll()
    {
        foreach (KeyValuePair<uint, ActiveEmote> kv in Active)
        {
            ReferenceHub.TryGetHubNetID(kv.Key, out ReferenceHub hub);
            Cleanup(hub, kv.Value);
        }

        Active.Clear();
        LastStart.Clear();
        PoseOverride.ClearAll();
    }

    public static void Forget(ReferenceHub hub)
    {
        if (hub == null)
            return;
        if (Active.TryGetValue(hub.netId, out ActiveEmote e))
        {
            Cleanup(hub, e);
            Active.Remove(hub.netId);
        }

        LastStart.Remove(hub.netId);
    }

    private static readonly List<uint> ToStop = new();

    /// <summary>Runs every frame, before the position distributor (LateUpdate).</summary>
    public static void Tick()
    {
        ToStop.Clear();
        float now = Time.time;
        foreach (KeyValuePair<uint, ActiveEmote> kv in Active)
        {
            if (!ReferenceHub.TryGetHubNetID(kv.Key, out ReferenceHub hub) || hub.roleManager.CurrentRole is not IFpcRole fpc)
            {
                ToStop.Add(kv.Key);
                continue;
            }

            ActiveEmote e = kv.Value;
            EmoteDefinition def = EmoteDefinition.Get(e.Type);
            float t = now - e.StartTime;

            Vector3 pos = fpc.FpcModule.Position;
            Vector3 delta = pos - e.StartPosition;
            delta.y = 0f;
            if (!def.AllowMoving && delta.magnitude > Config.CancelDistance)
            {
                ToStop.Add(kv.Key);
                continue;
            }

            if (Config.MaxDuration > 0f && t > Config.MaxDuration)
            {
                ToStop.Add(kv.Key);
                continue;
            }

            if (Config.InventoryCheck && def.NeedsEmptyHands && Player.Get(hub)?.CurrentItem != null)
            {
                ToStop.Add(kv.Key);
                continue;
            }

            PoseOverride.Set(hub, ComputePose(e, t, hub));

            if (e.Type == EmoteType.Clap && e.Speaker != null && now >= e.NextSoundTime)
            {
                float interval = e.Variant % 2 == 0 ? 0.42f : 0.2f;
                e.NextSoundTime = now + interval;
                e.Speaker.Play(ClapSound.Next(Rng), queue: false);
            }
        }

        foreach (uint id in ToStop)
        {
            if (ReferenceHub.TryGetHubNetID(id, out ReferenceHub hub))
                Stop(Player.Get(hub), "cancelled");
            else
                Active.Remove(id);
        }
    }

    /// <summary>
    /// Third-person SL humans are animated from look angles, horizontal speed and the grounded flag
    /// only (no crouch pose for remote players), so emotes are built from yaw/pitch, small position
    /// offsets and the airborne pose.
    /// </summary>
    private static PoseFrame ComputePose(ActiveEmote e, float t, ReferenceHub hub)
    {
        const float Tau = Mathf.PI * 2f;
        switch (e.Type)
        {
            case EmoteType.Nod:
                // Variant 0: nod "yes" (pitch). Variant 1: shake "no" (yaw).
                return e.Variant % 2 == 0
                    ? new PoseFrame { Pitch = -20f + 32f * Mathf.Sin(t * Tau * 1.5f), Yaw = e.BaseYaw }
                    : new PoseFrame { Pitch = -8f, Yaw = e.BaseYaw + 35f * Mathf.Sin(t * Tau * 1.7f) };

            case EmoteType.Rage:
            {
                // Head shaking plus angry stomps.
                Hop(t, 0.5f, 0.12f, out float h, out bool g);
                return new PoseFrame
                {
                    Pitch = 12f + 10f * Mathf.Sin(t * Tau * 4.5f),
                    Yaw = e.BaseYaw + 35f * Mathf.Sin(t * Tau * 3.2f),
                    HeightOffset = h,
                    Grounded = g,
                };
            }

            case EmoteType.Clap:
            {
                float rate = e.Variant % 2 == 0 ? 1f / 0.42f : 1f / 0.2f;
                return new PoseFrame { Pitch = 4f + 8f * Mathf.Sin(t * Tau * rate), Yaw = e.BaseYaw };
            }

            case EmoteType.Shy:
                return new PoseFrame
                {
                    Pitch = -60f + 6f * Mathf.Sin(t * Tau * 0.35f),
                    Yaw = e.BaseYaw + 30f * Mathf.Sin(t * Tau * 0.25f),
                };

            case EmoteType.Dance when SkeletonDance.ShowsSkeletonToOthers(hub):
                // The SCP-3114 animation drives the body; hold still and face forward.
                return new PoseFrame { Pitch = 0f, Yaw = e.BaseYaw };

            case EmoteType.Dance:
                return DancePose(e, t);

            case EmoteType.Hop:
            {
                Hop(t, 0.55f, 0.38f, out float h, out bool g);
                return new PoseFrame { Yaw = e.BaseYaw + 25f * Mathf.Sin(t * Tau / 1.1f), Pitch = 8f, HeightOffset = h, Grounded = g };
            }

            case EmoteType.Salute:
            {
                // Snap to attention with a little heel-click hop, then hold.
                float h = t < 0.3f ? 0.12f * Mathf.Sin(t / 0.3f * Mathf.PI) : 0f;
                return new PoseFrame { Pitch = 8f, Yaw = e.BaseYaw, HeightOffset = h, Grounded = h <= 0.02f };
            }

            case EmoteType.Spin:
            {
                float speed = e.Variant % 2 == 0 ? 400f : 900f;
                return new PoseFrame { Yaw = Mathf.Repeat(e.BaseYaw + t * speed, 360f), Pitch = 0f };
            }

            default:
                return new PoseFrame();
        }
    }

    /// <summary>A repeating hop: parabola up to <paramref name="height"/> every <paramref name="period"/> s.</summary>
    /// <summary>The dance others see on the player's own model; pressing Dance again picks the next routine.</summary>
    private static PoseFrame DancePose(ActiveEmote e, float t)
    {
        const float Tau = Mathf.PI * 2f;
        switch (e.Variant % 3)
        {
            case 0:
            {
                // Hop and twist.
                Hop(t, 0.5f, 0.3f, out float h, out bool g);
                return new PoseFrame { Yaw = e.BaseYaw + 60f * Mathf.Sin(t * Tau * 1f), Pitch = 10f, HeightOffset = h, Grounded = g };
            }
            case 1:
            {
                // Groove: side-to-side sway with a head bob on every beat.
                Hop(t, 0.42f, 0.1f, out float h, out bool g);
                return new PoseFrame
                {
                    Yaw = e.BaseYaw + 35f * Mathf.Sin(t * Tau / 0.84f),
                    Pitch = 6f + 14f * Mathf.Abs(Mathf.Sin(t * Tau / 0.84f)),
                    HeightOffset = h,
                    Grounded = g,
                };
            }
            default:
            {
                // Spin-hop: a full turn every two hops.
                Hop(t, 0.6f, 0.35f, out float h, out bool g);
                return new PoseFrame { Yaw = Mathf.Repeat(e.BaseYaw + t * 300f, 360f), Pitch = 0f, HeightOffset = h, Grounded = g };
            }
        }
    }

    private static void Hop(float t, float period, float height, out float offset, out bool grounded)
    {
        float phase = (t % period) / period;
        const float Air = 0.7f; // fraction of the period spent in the air
        offset = phase < Air ? height * 4f * (phase / Air) * (1f - phase / Air) : 0f;
        grounded = offset < 0.03f;
    }

    // ---------------- props ----------------

    private static void SpawnSign(Player player, ActiveEmote e)
    {
        string text = EmoteSettings.GetSignText(player);
        // A cardboard placard held up above the head: a thin board on a stick, text on the audience side.
        var board = new Vector3(0f, 1.05f, 0.3f);
        SpawnBox(player, e, board, new Vector3(0.62f, 0.3f, 0.015f), new Color(0.93f, 0.9f, 0.82f));
        SpawnBox(player, e, new Vector3(0f, 0.72f, 0.3f), new Vector3(0.03f, 0.38f, 0.03f), new Color(0.45f, 0.32f, 0.2f));
        string fitted = WrapSign(text, out int longestLine);
        // Measured in game: a bold glyph is about 0.046 m wide at scale 0.1; keep the text inside the 0.62 m board.
        float scale = Mathf.Clamp(0.56f / (0.46f * Mathf.Max(1, longestLine)), 0.035f, 0.14f);
        SpawnText(player, e, $"<b><color=#1a1a1a>{fitted}</color></b>", board + new Vector3(0f, 0f, 0.012f), scale);
    }

    /// <summary>Breaks long sign text into two lines at the space nearest the middle.</summary>
    internal static string WrapSign(string text, out int longestLine)
    {
        longestLine = text.Length;
        if (text.Length <= 12)
            return text;
        int mid = text.Length / 2, best = -1;
        for (int d = 0; d <= mid; d++)
        {
            if (mid - d > 0 && text[mid - d] == ' ') { best = mid - d; break; }
            if (mid + d < text.Length - 1 && text[mid + d] == ' ') { best = mid + d; break; }
        }
        if (best < 0)
            return text;
        string a = text.Substring(0, best), b = text.Substring(best + 1);
        longestLine = Math.Max(a.Length, b.Length);
        return a + "\n" + b;
    }

    private static void SpawnBox(Player player, ActiveEmote e, Vector3 localPos, Vector3 size, Color color)
    {
        Transform parent = player.GameObject.transform;
        PrimitiveObjectToy box = PrimitiveObjectToy.Create(parent.TransformPoint(localPos), parent.rotation, size, parent);
        if (box == null)
            return;
        box.Type = AdminToys.PrimitiveToyType.Cube;
        box.Color = color;
        box.Flags = AdminToys.PrimitiveFlags.Visible;
        box.Transform.SetLocalPositionAndRotation(localPos, Quaternion.identity);
        e.Toys.Add(box);
    }

    /// <summary>
    /// A one-sided text toy parented to the player. Admin toys sync their LOCAL pose, so it follows the
    /// player's (possibly spoofed) yaw on every client. LabAPI's Create takes a WORLD pose even with a
    /// parent, so the local pose is set after spawning. TMP text reads from the toy's back side, hence 180.
    /// </summary>
    private static void SpawnText(Player player, ActiveEmote e, string text, Vector3 localPos, float scale)
    {
        Transform parent = player.GameObject.transform;
        TextToy toy = TextToy.Create(parent.TransformPoint(localPos), parent.rotation * Quaternion.Euler(0f, 180f, 0f), Vector3.one * scale, parent);
        if (toy == null)
            return;
        toy.Transform.SetLocalPositionAndRotation(localPos, Quaternion.Euler(0f, 180f, 0f));
        toy.TextFormat = text;
        toy.DisplaySize = new Vector2(400f, 60f);
        e.Toys.Add(toy);
    }

    private static SpeakerToy SpawnSpeaker(Player player)
    {
        if (!SpeakerIds.TryRent(out byte id))
            return null;
        SpeakerToy speaker = SpeakerToy.Create(new Vector3(0f, 1.1f, 0.3f), player.GameObject.transform);
        if (speaker == null)
        {
            SpeakerIds.Release(id);
            return null;
        }

        speaker.ControllerId = id;
        speaker.IsSpatial = true;
        speaker.Volume = Mathf.Clamp01(Config.SoundVolume);
        speaker.MinDistance = 1.5f;
        speaker.MaxDistance = 18f;
        return speaker;
    }
}

/// <summary>SpeakerToy controller ids are a shared byte space; keep ours in a high range.</summary>
internal static class SpeakerIds
{
    private static readonly HashSet<byte> InUse = new();

    public static bool TryRent(out byte id)
    {
        for (int i = 200; i < 255; i++)
        {
            if (InUse.Add((byte)i))
            {
                id = (byte)i;
                return true;
            }
        }

        id = 0;
        return false;
    }

    public static void Release(byte id) => InUse.Remove(id);
}

/// <summary>Procedural hand clap (no audio files to ship).</summary>
internal static class ClapSound
{
    private const int Rate = 48000;
    private static float[][] _variants;

    public static float[] Next(System.Random rng)
    {
        _variants ??= Build();
        return _variants[rng.Next(_variants.Length)];
    }

    private static float[][] Build()
    {
        var rng = new System.Random(1234);
        var result = new float[4][];
        for (int v = 0; v < result.Length; v++)
        {
            int len = (int)(Rate * 0.16f);
            var s = new float[len];
            float lp = 0f, prev = 0f;
            float bright = 0.35f + 0.1f * v;
            // A clap is a few very fast noise bursts followed by a short decaying tail.
            int[] bursts = { 0, (int)(Rate * 0.006f), (int)(Rate * 0.013f) };
            for (int i = 0; i < len; i++)
            {
                float env = 0f;
                foreach (int b in bursts)
                {
                    if (i >= b)
                        env = Math.Max(env, Mathf.Exp(-(i - b) / (Rate * 0.0035f)));
                }

                env = Math.Max(env, 0.55f * Mathf.Exp(-(i - bursts[2]) / (Rate * 0.03f)) * (i >= bursts[2] ? 1f : 0f));
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += bright * (n - lp);        // low-pass
                float hp = lp - prev;            // + high-pass = band-pass around ~1-2 kHz
                prev = lp;
                s[i] = Mathf.Clamp(hp * env * 2.4f, -1f, 1f);
            }

            result[v] = s;
        }

        return result;
    }
}
