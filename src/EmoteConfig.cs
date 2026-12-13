using System.Collections.Generic;
using System.ComponentModel;

namespace ScpSlEmotes;

public sealed class EmoteConfig
{
    [Description("Seconds between two emote starts (More_Emotes uses 0.5).")]
    public float Cooldown { get; set; } = 0.5f;

    [Description("Emotes stop on their own after this many seconds. 0 = never.")]
    public float MaxDuration { get; set; } = 20f;

    [Description("Horizontal distance (metres) a player may drift before a non-moving emote is cancelled.")]
    public float CancelDistance { get; set; } = 0.45f;

    [Description("Refuse emotes marked NeedsEmptyHands while an item is held (More_Emotes' InventoryCheck).")]
    public bool InventoryCheck { get; set; } = true;

    [Description("Let SCPs use the pose emotes (nod, rage, hop, spin, sign). Face/skeleton emotes stay human-only.")]
    public bool AllowScps { get; set; } = true;

    [Description("Emotes nobody may use on this server.")]
    public List<EmoteType> DisabledEmotes { get; set; } = new();

    [Description("Use SCP-3114's full-body dance for humans (the dancer's own third-person view, or everyone's view with dance_own_model: false). Off = only the pose dance.")]
    public bool SkeletonDance { get; set; } = true;

    [Description("Others see the dancer's own role model doing a hop/sway/spin dance. False = others see SCP-3114's skeleton doing the full dance.")]
    public bool DanceOwnModel { get; set; } = true;

    [Description("Show the dancer their own model dancing in third person. Pressing a movement key ends the dance and the camera together.")]
    public bool DanceThirdPerson { get; set; } = true;

    [Description("Volume (0-1) of emote sounds such as clapping.")]
    public float SoundVolume { get; set; } = 0.9f;

    [Description("Default sign text, and the max length players may type.")]
    public string DefaultSignText { get; set; } = "Hi!";

    public int SignCharacterLimit { get; set; } = 48;

    [Description("Base id for the server-specific settings this plugin registers; change it if another plugin collides.")]
    public int SettingsIdBase { get; set; } = 47300;

    [Description("Log every emote start/stop to the server console.")]
    public bool Debug { get; set; } = false;
}
