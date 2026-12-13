using System;
using System.Linq;
using CommandSystem;
using LabApi.Features.Wrappers;

namespace ScpSlEmotes;

internal static class EmoteParsing
{
    public static string List => string.Join(", ", EmoteDefinition.All.Select(d => d.Label.ToLowerInvariant()));

    public static bool TryParse(string s, out EmoteType type)
    {
        type = EmoteType.None;
        if (string.IsNullOrEmpty(s))
            return false;
        EmoteDefinition d = EmoteDefinition.All.FirstOrDefault(x => x.Label.Equals(s, StringComparison.OrdinalIgnoreCase));
        if (d == null)
            return false;
        type = d.Type;
        return true;
    }
}

/// <summary>Player console (~): <c>.emote clap</c>, <c>.emote stop</c>, <c>.emote</c> to list.</summary>
[CommandHandler(typeof(ClientCommandHandler))]
public sealed class EmoteClientCommand : ICommand
{
    public string Command => "emote";
    public string[] Aliases => new[] { "em" };
    public string Description => "Play an emote: .emote <name> | .emote sign <text> | .emote stop | .emote binds";

    public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
    {
        Player player = Player.Get(sender);
        if (player == null)
        {
            response = "Players only.";
            return false;
        }

        if (arguments.Count == 0)
        {
            response = $"Emotes: {EmoteParsing.List}. Use .emote <name>, .emote stop, or .emote binds to put them on keys.";
            return true;
        }

        if (arguments.At(0).Equals("binds", StringComparison.OrdinalIgnoreCase))
        {
            // The game's own console binder (cmdbind) takes numeric Unity KeyCodes; names like Alpha6 are rejected.
            var sb = new System.Text.StringBuilder("Paste these into this console to bind emotes to keys (cmdbind is part of the game):\n");
            foreach (EmoteDefinition d in EmoteDefinition.All)
                sb.Append("cmdbind ").Append((int)d.SuggestedKey).Append(" .emote ").Append(d.Label.ToLowerInvariant())
                  .Append("   (").Append(d.SuggestedKey).Append(")\n");
            sb.Append("Server-specific settings keybinds also work on game builds that show that tab.");
            response = sb.ToString();
            return true;
        }

        if (arguments.At(0).Equals("stop", StringComparison.OrdinalIgnoreCase))
        {
            EmoteController.Stop(player, "command");
            response = "Stopped.";
            return true;
        }

        if (!EmoteParsing.TryParse(arguments.At(0), out EmoteType type))
        {
            response = $"Unknown emote. Emotes: {EmoteParsing.List}";
            return false;
        }

        if (type == EmoteType.Sign && arguments.Count > 1 && player.UserId != null)
        {
            EmoteSettings.SignTextOverride[player.UserId] = string.Join(" ", arguments.Skip(1));
            EmoteController.Stop(player, "new sign text"); // so the new text shows instead of toggling off
        }

        bool ok = EmoteController.TryTrigger(player, type, out response);
        response ??= ok ? "OK" : "Can't emote right now.";
        return ok;
    }
}

/// <summary>
/// Remote Admin test helper: <c>emoteface &lt;playerId&gt; &lt;viewerId&gt; [distance]</c> puts a player
/// (usually a dummy) in front of the viewer, facing them, so an emote can be watched and recorded.
/// </summary>
[CommandHandler(typeof(RemoteAdminCommandHandler))]
public sealed class EmoteFaceCommand : ICommand
{
    public string Command => "emoteface";
    public string[] Aliases => new string[0];
    public string Description => "Test helper: emoteface <playerId> <viewerId> [distance] - place a player in front of a viewer, facing them.";

    public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
    {
        if (!sender.CheckPermission(PlayerPermissions.PlayersManagement, out response))
            return false;
        if (arguments.Count < 2 || !int.TryParse(arguments.At(0), out int a) || !int.TryParse(arguments.At(1), out int b)
            || Player.Get(a) is not { } actor || Player.Get(b) is not { } viewer)
        {
            response = "Usage: emoteface <playerId> <viewerId> [distance]";
            return false;
        }

        float dist = arguments.Count > 2 && float.TryParse(arguments.At(2), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float d) ? d : 2.2f;
        UnityEngine.Vector3 fwd = viewer.Rotation * UnityEngine.Vector3.forward;
        fwd.y = 0f;
        fwd.Normalize();
        actor.Position = viewer.Position + fwd * dist;
        float yaw = UnityEngine.Quaternion.LookRotation(-fwd).eulerAngles.y;
        actor.LookRotation = new UnityEngine.Vector2(0f, yaw);
        response = $"Placed {actor.Nickname} {dist:0.0} m in front of {viewer.Nickname}.";
        return true;
    }
}

/// <summary>Test helper: <c>emotestage &lt;viewerId&gt; &lt;actorId&gt; [distance]</c> - turn the viewer toward the most open direction and put the actor there, facing the viewer.</summary>
[CommandHandler(typeof(RemoteAdminCommandHandler))]
public sealed class EmoteStageCommand : ICommand
{
    public string Command => "emotestage";
    public string[] Aliases => new string[0];
    public string Description => "Test helper: emotestage <viewerId> <actorId> [distance] - face the viewer down the most open direction and place the actor there.";

    public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
    {
        if (!sender.CheckPermission(PlayerPermissions.PlayersManagement, out response))
            return false;
        if (arguments.Count < 2 || !int.TryParse(arguments.At(0), out int a) || !int.TryParse(arguments.At(1), out int b)
            || Player.Get(a) is not { } viewer || Player.Get(b) is not { } actor)
        {
            response = "Usage: emotestage <viewerId> <actorId> [distance]";
            return false;
        }
        float dist = arguments.Count > 2 && float.TryParse(arguments.At(2), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float d) ? d : 2.6f;

        UnityEngine.Vector3 origin = viewer.Position + UnityEngine.Vector3.up * 0.4f;
        float bestYaw = 0f, bestFree = -1f;
        for (int i = 0; i < 16; i++)
        {
            float yaw = i * 22.5f;
            UnityEngine.Vector3 dir = UnityEngine.Quaternion.Euler(0f, yaw, 0f) * UnityEngine.Vector3.forward;
            float free = UnityEngine.Physics.Raycast(origin + dir * 0.45f, dir, out UnityEngine.RaycastHit hit, 12f, ~0, UnityEngine.QueryTriggerInteraction.Ignore)
                ? hit.distance : 12f;
            if (free > bestFree) { bestFree = free; bestYaw = yaw; }
        }
        UnityEngine.Vector3 fwd = UnityEngine.Quaternion.Euler(0f, bestYaw, 0f) * UnityEngine.Vector3.forward;
        dist = UnityEngine.Mathf.Min(dist, UnityEngine.Mathf.Max(1.2f, bestFree - 0.6f));
        viewer.LookRotation = new UnityEngine.Vector2(0f, bestYaw);
        actor.Position = viewer.Position + fwd * dist;
        actor.LookRotation = new UnityEngine.Vector2(0f, bestYaw + 180f);
        response = $"Viewer yaw {bestYaw:0} (free {bestFree:0.0} m); {actor.Nickname} placed {dist:0.0} m ahead.";
        return true;
    }
}

/// <summary>Test helper: <c>emotetoy &lt;playerId&gt; &lt;scale&gt; &lt;parent 0|1&gt; [height]</c> - spawn a test text toy, or <c>emotetoy clear</c>.</summary>
[CommandHandler(typeof(RemoteAdminCommandHandler))]
public sealed class EmoteToyTestCommand : ICommand
{
    private static readonly System.Collections.Generic.List<TextToy> Spawned = new();
    public string Command => "emotetoy";
    public string[] Aliases => new string[0];
    public string Description => "Test helper: emotetoy <playerId> <scale> <parent 0|1> [height] | emotetoy clear";

    public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
    {
        if (!sender.CheckPermission(PlayerPermissions.PlayersManagement, out response))
            return false;
        if (arguments.Count >= 1 && arguments.At(0) == "clear")
        {
            foreach (TextToy t in Spawned)
                if (t != null && !t.IsDestroyed) t.Destroy();
            Spawned.Clear();
            response = "cleared";
            return true;
        }
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        if (arguments.Count < 3 || !int.TryParse(arguments.At(0), out int id) || Player.Get(id) is not { } p
            || !float.TryParse(arguments.At(1), System.Globalization.NumberStyles.Float, ci, out float scale))
        {
            response = "Usage: emotetoy <playerId> <scale> <parent 0|1> [height]";
            return false;
        }
        bool parent = arguments.At(2) == "1";
        float h = arguments.Count > 3 && float.TryParse(arguments.At(3), System.Globalization.NumberStyles.Float, ci, out float hh) ? hh : 1.25f;
        TextToy toy = parent
            ? TextToy.Create(new UnityEngine.Vector3(0f, h, 0f), UnityEngine.Quaternion.identity, UnityEngine.Vector3.one * scale, p.GameObject.transform)
            : TextToy.Create(p.Position + UnityEngine.Vector3.up * h, p.GameObject.transform.rotation, UnityEngine.Vector3.one * scale, null);
        if (toy == null) { response = "Create returned null"; return false; }
        if (parent)
            toy.Transform.SetLocalPositionAndRotation(new UnityEngine.Vector3(0f, h, 0.3f), UnityEngine.Quaternion.Euler(0f, 180f, 0f));
        toy.DisplaySize = new UnityEngine.Vector2(400f, 60f);
        toy.TextFormat = arguments.Count > 4 ? string.Join(" ", arguments.Skip(4)) : $"<b>TEST {scale}</b>";
        Spawned.Add(toy);
        response = $"toy at {toy.Position} scale {scale} parent={parent} display={toy.DisplaySize}";
        return true;
    }
}

/// <summary>Remote Admin diagnostic: <c>emotesss &lt;playerId&gt;</c> - did this client receive and answer our server-specific settings?</summary>
[CommandHandler(typeof(RemoteAdminCommandHandler))]
public sealed class EmoteSssCommand : ICommand
{
    public string Command => "emotesss";
    public string[] Aliases => new string[0];
    public string Description => "Diagnostic: emotesss <playerId> [resend] - server-specific settings status for a player.";

    public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
    {
        if (!sender.CheckPermission(PlayerPermissions.PlayersManagement, out response))
            return false;
        if (arguments.Count < 1 || !int.TryParse(arguments.At(0), out int id) || Player.Get(id) is not { } p)
        {
            response = "Usage: emotesss <playerId> [resend]";
            return false;
        }
        if (arguments.Count > 1)
            UserSettings.ServerSpecific.ServerSpecificSettingsSync.SendToPlayer(p.ReferenceHub);
        var defined = UserSettings.ServerSpecific.ServerSpecificSettingsSync.DefinedSettings;
        var dict = (System.Collections.Generic.Dictionary<ReferenceHub, System.Collections.Generic.List<UserSettings.ServerSpecific.ServerSpecificSettingBase>>)
            HarmonyLib.AccessTools.Field(typeof(UserSettings.ServerSpecific.ServerSpecificSettingsSync), "ReceivedUserSettings").GetValue(null);
        bool got = dict.TryGetValue(p.ReferenceHub, out var list);
        response = $"defined={defined?.Length ?? -1} version={UserSettings.ServerSpecific.ServerSpecificSettingsSync.GetUserVersion(p.ReferenceHub)} "
                 + $"tabOpen={UserSettings.ServerSpecific.ServerSpecificSettingsSync.IsTabOpenForUser(p.ReferenceHub)} received={(got ? list.Count : -1)} "
                 + $"instanceMode={p.ReferenceHub.authManager.InstanceMode}";
        return true;
    }
}

/// <summary>Remote Admin: <c>emote &lt;playerId|*&gt; &lt;name|stop&gt;</c>, e.g. to make a dummy dance.</summary>
[CommandHandler(typeof(RemoteAdminCommandHandler))]
public sealed class EmoteAdminCommand : ICommand
{
    public string Command => "emote";
    public string[] Aliases => new[] { "forceemote" };
    public string Description => "Make players (or dummies) emote: emote <playerId|*> <name|stop>";

    public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
    {
        if (!sender.CheckPermission(PlayerPermissions.PlayersManagement, out response))
            return false;

        if (arguments.Count < 2)
        {
            response = $"Usage: emote <playerId|*> <name|stop>. Emotes: {EmoteParsing.List}";
            return false;
        }

        var targets = arguments.At(0) == "*"
            ? Player.List.Where(p => p.IsAlive).ToList()
            : int.TryParse(arguments.At(0), out int pid) && Player.Get(pid) is { } one ? new() { one } : new System.Collections.Generic.List<Player>();
        if (targets.Count == 0)
        {
            response = "No such player.";
            return false;
        }

        bool stop = arguments.At(1).Equals("stop", StringComparison.OrdinalIgnoreCase);
        EmoteType type = EmoteType.None;
        if (!stop && !EmoteParsing.TryParse(arguments.At(1), out type))
        {
            response = $"Unknown emote. Emotes: {EmoteParsing.List}";
            return false;
        }

        int done = 0;
        if (type == EmoteType.Sign && arguments.Count > 2)
            foreach (Player p in targets)
                if (p.UserId != null)
                    EmoteSettings.SignTextOverride[p.UserId] = string.Join(" ", arguments.Skip(2));

        foreach (Player p in targets)
        {
            if (stop)
            {
                EmoteController.Stop(p, "admin");
                done++;
            }
            else if (EmoteController.TryTrigger(p, type, out _))
            {
                done++;
            }
        }

        response = $"{(stop ? "Stopped" : type.ToString())} on {done}/{targets.Count} player(s).";
        return done > 0;
    }
}
