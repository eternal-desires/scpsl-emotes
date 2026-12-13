using System.Collections.Generic;
using UnityEngine;

namespace ScpSlEmotes;

/// <summary>Every emote the plugin knows. Values are stable ids (used in settings ids and commands).</summary>
public enum EmoteType
{
    None = 0,
    Nod = 2,
    Rage = 3,
    Clap = 4,
    Shy = 5,
    Dance = 6,
    Squat = 7,
    Salute = 8,
    Spin = 9,
    Sign = 10,
}

public sealed class EmoteDefinition
{
    public EmoteType Type;
    public string Label;
    public string Hint;
    public KeyCode SuggestedKey;
    /// <summary>Like More_Emotes' "InventoryCheck": the emote is refused while an item is held.</summary>
    public bool NeedsEmptyHands;
    /// <summary>Emote keeps running while the player walks around.</summary>
    public bool AllowMoving;
    /// <summary>Only works on human roles (face emotions, skeleton spoof).</summary>
    public bool HumanOnly;

    public static readonly List<EmoteDefinition> All = new()
    {
        new() { Type = EmoteType.Nod,    Label = "Nod",          SuggestedKey = KeyCode.Alpha2, Hint = "Nod your head. Press again to shake it 'no'." },
        new() { Type = EmoteType.Rage,   Label = "Rage",         SuggestedKey = KeyCode.Alpha3, Hint = "Angry face and a furious head shake." },
        new() { Type = EmoteType.Clap,   Label = "Clap",         SuggestedKey = KeyCode.Alpha4, Hint = "Clap. Press again while clapping to clap faster.", NeedsEmptyHands = true },
        new() { Type = EmoteType.Shy,    Label = "Shy",          SuggestedKey = KeyCode.Alpha5, Hint = "Awkward smile, look at your feet.", HumanOnly = true },
        new() { Type = EmoteType.Dance,  Label = "Dance",        SuggestedKey = KeyCode.Alpha6, Hint = "Bust a move (others see your skeleton dance). Press again for another dance.", NeedsEmptyHands = true, HumanOnly = true },
        new() { Type = EmoteType.Squat,  Label = "Squat",        SuggestedKey = KeyCode.Alpha7, Hint = "Prisyadka-style squats." },
        new() { Type = EmoteType.Salute, Label = "Salute",       SuggestedKey = KeyCode.Alpha8, Hint = "Stand to attention. o7", NeedsEmptyHands = true },
        new() { Type = EmoteType.Spin,   Label = "Spin",         SuggestedKey = KeyCode.Alpha9, Hint = "Spin on the spot." },
        new() { Type = EmoteType.Sign,   Label = "Sign",         SuggestedKey = KeyCode.Alpha0, Hint = "Hold up a sign with the text set below. You can walk with it.", AllowMoving = true },
    };

    public static EmoteDefinition Get(EmoteType type)
    {
        foreach (EmoteDefinition d in All)
        {
            if (d.Type == type)
                return d;
        }

        return null;
    }
}
