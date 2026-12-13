using System;
using System.Collections.Generic;
using HarmonyLib;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Handlers;
using LabApi.Features.Console;
using LabApi.Loader.Features.Plugins;
using MEC;

namespace ScpSlEmotes;

public sealed class EmotesPlugin : Plugin<EmoteConfig>
{
    public static EmotesPlugin Instance { get; private set; }

    public override string Name => "Emotes";
    public override string Description => "Server-side emotes (nod, clap, dance, sign...) bound to Server-Specific keybinds. Inspired by More_Emotes for Lethal Company.";
    public override string Author => "eternity";
    public override Version Version => new(0, 1, 0);
    public override Version RequiredApiVersion => new(2, 0, 0);

    private Harmony _harmony;
    private CoroutineHandle _tick;

    public override void Enable()
    {
        Instance = this;
        _harmony = new Harmony("eternal-desires.scpsl.emotes");
        _harmony.PatchAll(typeof(EmotesPlugin).Assembly);

        SkeletonDance.Init();
        EmoteSettings.Register();

        PlayerEvents.ChangingRole += OnChangingRole;
        PlayerEvents.ChangedRole += OnChangedRole;
        PlayerEvents.Death += OnDeath;
        PlayerEvents.Left += OnLeft;
        ServerEvents.RoundRestarted += OnRoundRestarted;

        _tick = Timing.RunCoroutine(TickLoop(), Segment.Update);
        Logger.Info($"[Emotes] enabled: {EmoteDefinition.All.Count} emotes, skeleton dance {(SkeletonDance.Available ? "on" : "unavailable")}.");
    }

    public override void Disable()
    {
        Timing.KillCoroutines(_tick);
        PlayerEvents.ChangingRole -= OnChangingRole;
        PlayerEvents.ChangedRole -= OnChangedRole;
        PlayerEvents.Death -= OnDeath;
        PlayerEvents.Left -= OnLeft;
        ServerEvents.RoundRestarted -= OnRoundRestarted;
        EmoteController.StopAll();
        EmoteSettings.Unregister();
        SkeletonDance.Shutdown();
        _harmony?.UnpatchAll(_harmony.Id);
        Instance = null;
    }

    private static IEnumerator<float> TickLoop()
    {
        while (true)
        {
            try
            {
                SkeletonDance.Tick();   // flush dance RPCs queued during last frame's role sync
                EmoteController.Tick(); // update poses before this frame's LateUpdate distribution
            }
            catch (Exception ex)
            {
                Logger.Error($"[Emotes] tick failed: {ex}");
            }

            yield return Timing.WaitForOneFrame;
        }
    }

    private static void OnChangedRole(PlayerChangedRoleEventArgs ev) => EmoteController.Stop(ev.Player, "role changed");

    // Stop before the new role is sent, so it isn't sent as the dance's SCP-3114.
    private static void OnChangingRole(PlayerChangingRoleEventArgs ev) => EmoteController.Stop(ev.Player, "role changing");

    private static void OnDeath(PlayerDeathEventArgs ev) => EmoteController.Stop(ev.Player, "died");

    private static void OnLeft(PlayerLeftEventArgs ev) => EmoteController.Forget(ev.Player?.ReferenceHub);

    private static void OnRoundRestarted() => EmoteController.StopAll();
}
