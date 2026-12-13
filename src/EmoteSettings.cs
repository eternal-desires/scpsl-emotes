using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using LabApi.Features.Wrappers;
using UnityEngine;
using UserSettings.ServerSpecific;

namespace ScpSlEmotes;

/// <summary>
/// The More_Emotes keybinds and emote wheel, rebuilt with SCP:SL's Server-Specific Settings: they show
/// up for every player under Settings -> Server-specific, rebindable, with no client mod.
/// </summary>
public static class EmoteSettings
{
    private static int Base => EmotesPlugin.Instance.Config.SettingsIdBase;
    private static int SelectedDropdownId => Base + 50;
    private static int PlaySelectedId => Base + 51;
    private static int StopId => Base + 52;
    private static int SignTextId => Base + 53;

    private static ServerSpecificSettingBase[] _ours;
    private static List<EmoteDefinition> _wheel;

    public static void Register()
    {
        EmoteConfig cfg = EmotesPlugin.Instance.Config;
        _wheel = EmoteDefinition.All.Where(d => !cfg.DisabledEmotes.Contains(d.Type)).ToList();

        var list = new List<ServerSpecificSettingBase>
        {
            new SSGroupHeader("Emotes", hint: "Quick-emote keys. Press an emote's key again for its alternate version (or to stop it). Walking cancels most emotes."),
        };
        foreach (EmoteDefinition d in _wheel)
            list.Add(new SSKeybindSetting(Base + (int)d.Type, d.Label, d.SuggestedKey, hint: d.Hint));

        list.Add(new SSGroupHeader("Emote wheel", reducedPadding: true, hint: "Pick an emote here, then press the 'Play selected emote' key."));
        list.Add(new SSDropdownSetting(SelectedDropdownId, "Selected emote", _wheel.Select(d => d.Label).ToArray()));
        list.Add(new SSKeybindSetting(PlaySelectedId, "Play selected emote", KeyCode.B, hint: "Plays the emote chosen above."));
        list.Add(new SSKeybindSetting(StopId, "Stop emote", KeyCode.None, hint: "Stops whatever emote you are doing."));
        list.Add(new SSPlaintextSetting(SignTextId, "Sign text", cfg.DefaultSignText, cfg.SignCharacterLimit, hint: "Text shown on your sign when you use the Sign emote."));

        _ours = list.ToArray();
        ServerSpecificSettingBase[] existing = ServerSpecificSettingsSync.DefinedSettings ?? new ServerSpecificSettingBase[0];
        ServerSpecificSettingsSync.DefinedSettings = existing.Concat(_ours).ToArray();
        ServerSpecificSettingsSync.SendToAll();
        ServerSpecificSettingsSync.ServerOnSettingValueReceived += OnValue;
    }

    public static void Unregister()
    {
        ServerSpecificSettingsSync.ServerOnSettingValueReceived -= OnValue;
        if (_ours != null && ServerSpecificSettingsSync.DefinedSettings != null)
        {
            ServerSpecificSettingsSync.DefinedSettings = ServerSpecificSettingsSync.DefinedSettings.Except(_ours).ToArray();
            ServerSpecificSettingsSync.SendToAll();
        }

        _ours = null;
    }

    private static void OnValue(ReferenceHub hub, ServerSpecificSettingBase setting)
    {
        if (setting is not SSKeybindSetting key || !key.SyncIsPressed)
            return;
        Player player = Player.Get(hub);
        if (player == null)
            return;

        int id = key.SettingId;
        if (EmotesPlugin.Instance.Config.Debug)
            LabApi.Features.Console.Logger.Info($"[Emotes] key {id} pressed by {player.Nickname}");
        if (id == StopId)
        {
            EmoteController.Stop(player, "stop key");
            return;
        }

        if (id == PlaySelectedId)
        {
            int idx = 0;
            if (ServerSpecificSettingsSync.TryGetSettingOfUser(hub, SelectedDropdownId, out SSDropdownSetting dd))
                idx = dd.SyncSelectionIndexRaw;
            if (idx >= 0 && idx < _wheel.Count)
                Trigger(player, _wheel[idx].Type);
            return;
        }

        int typeId = id - Base;
        if (typeId > 0 && typeId < 50 && EmoteDefinition.Get((EmoteType)typeId) != null)
            Trigger(player, (EmoteType)typeId);
    }

    private static void Trigger(Player player, EmoteType type)
    {
        if (!EmoteController.TryTrigger(player, type, out string why) && !string.IsNullOrEmpty(why))
            player.SendHint($"<size=24><color=#ffb347>{why}</color></size>", 2f);
    }

    private static readonly Regex Unsafe = new(@"[{}<>\\]", RegexOptions.Compiled);

    /// <summary>Sign text set with <c>.emote sign &lt;text&gt;</c>, keyed by user id; wins over the settings field.</summary>
    public static readonly Dictionary<string, string> SignTextOverride = new();

    public static string GetSignText(Player player)
    {
        EmoteConfig cfg = EmotesPlugin.Instance.Config;
        string text = null;
        if (player.UserId != null && SignTextOverride.TryGetValue(player.UserId, out string custom))
            text = custom;
        else if (ServerSpecificSettingsSync.TryGetSettingOfUser(player.ReferenceHub, SignTextId, out SSPlaintextSetting s))
            text = s.SyncInputText;
        if (string.IsNullOrWhiteSpace(text))
            text = cfg.DefaultSignText;
        // TextToy text is a format string rendered with rich text: strip braces and tags.
        text = Unsafe.Replace(text, "").Trim();
        if (text.Length > cfg.SignCharacterLimit)
            text = text.Substring(0, cfg.SignCharacterLimit);
        return text.Length == 0 ? "..." : text;
    }
}
