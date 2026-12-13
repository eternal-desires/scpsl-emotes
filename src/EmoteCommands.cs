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
    public string Description => "Play an emote: .emote <name> | .emote stop";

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
            response = $"Emotes: {EmoteParsing.List}. Keybinds: Settings > Server-specific.";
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

        bool ok = EmoteController.TryTrigger(player, type, out response);
        response ??= ok ? "OK" : "Can't emote right now.";
        return ok;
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
