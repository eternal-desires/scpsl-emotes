using System.Collections.Generic;
using HarmonyLib;
using Mirror;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.FirstPersonControl.NetworkMessages;
using RelativePositioning;
using UnityEngine;

namespace ScpSlEmotes;

/// <summary>What other players should see an emoting player doing this tick.</summary>
public struct PoseFrame
{
    public PlayerMovementState? State;
    public float? Yaw;
    public float? Pitch;
    /// <summary>Metres to raise the player as seen by others (hops).</summary>
    public float HeightOffset;
    /// <summary>Override the grounded bit; false makes the remote model play its airborne pose.</summary>
    public bool? Grounded;
}

/// <summary>
/// Server-side pose spoofing. The server re-sends every player's position, look angles and movement
/// state to every other client (<see cref="FpcServerPositionDistributor"/>). While a player emotes we
/// swap in a fake frame for all receivers except the player themself, so their own camera never moves.
/// </summary>
public static class PoseOverride
{
    private static readonly Dictionary<uint, PoseFrame> Frames = new();

    public static void Set(ReferenceHub hub, PoseFrame frame) => Frames[hub.netId] = frame;

    public static void Clear(ReferenceHub hub)
    {
        if (hub != null)
            Frames.Remove(hub.netId);
    }

    public static void ClearAll() => Frames.Clear();

    public static bool TryGet(uint netId, out PoseFrame frame) => Frames.TryGetValue(netId, out frame);

    public static FpcSyncData Build(FirstPersonMovementModule fpmm, PoseFrame pose)
    {
        PlayerMovementState state = pose.State ?? fpmm.SyncMovementState;
        RelativePosition rel = pose.HeightOffset != 0f
            ? new RelativePosition(fpmm.Position + Vector3.up * pose.HeightOffset)
            : fpmm.RelativePosition;
        float yaw = pose.Yaw ?? fpmm.MouseLook.CurrentHorizontal;
        float pitch = Mathf.Clamp(pose.Pitch ?? fpmm.MouseLook.CurrentVertical, -88f, 88f);

        // Same maths as FpcMouseLook.GetSyncValues.
        float relYaw = WaypointBase.GetRelativeRotation(rel.WaypointId, Quaternion.Euler(Vector3.up * yaw)).eulerAngles.y;
        ushort syncH = (ushort)Mathf.RoundToInt(Mathf.InverseLerp(0f, 360f, relYaw) * 65535f);
        ushort syncV = (ushort)Mathf.RoundToInt(Mathf.InverseLerp(-88f, 88f, pitch) * 65535f);

        // Same wire layout as FpcSyncData.Write, with the position and mouse-look bits always set,
        // then parsed back through FpcSyncData's own reader constructor.
        Misc.ByteToBools((byte)state, out bool b1, out bool b2, out bool b3, out bool b4, out bool b5, out _, out _, out _);
        using NetworkWriterPooled writer = NetworkWriterPool.Get();
        writer.WriteByte(Misc.BoolsToByte(b1, b2, b3, b4, b5, true, true, pose.Grounded ?? fpmm.IsGrounded));
        writer.WriteRelativePosition(rel);
        writer.WriteUShort(syncH);
        writer.WriteUShort(syncV);
        using NetworkReaderPooled reader = NetworkReaderPool.Get(writer.ToArraySegment());
        return new FpcSyncData(reader);
    }
}

[HarmonyPatch(typeof(FpcServerPositionDistributor), "GetNewSyncData")]
internal static class GetNewSyncDataPatch
{
    private static Dictionary<uint, Dictionary<uint, FpcSyncData>> _previouslySent;

    private static void Postfix(ReferenceHub receiver, ReferenceHub target, FirstPersonMovementModule fpmm, bool isInvisible, ref FpcSyncData __result)
    {
        if (isInvisible || !PoseOverride.TryGet(target.netId, out PoseFrame pose))
            return;

        __result = PoseOverride.Build(fpmm, pose);

        _previouslySent ??= (Dictionary<uint, Dictionary<uint, FpcSyncData>>)AccessTools
            .Field(typeof(FpcServerPositionDistributor), "PreviouslySent").GetValue(null);
        if (_previouslySent.TryGetValue(receiver.netId, out Dictionary<uint, FpcSyncData> perReceiver))
            perReceiver[target.netId] = __result;
    }
}
