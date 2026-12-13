using System.Collections.Generic;
using LabApi.Features.Console;
using Mirror;
using PlayerRoles;
using PlayerRoles.FirstPersonControl.NetworkMessages;
using PlayerRoles.PlayableScps.Scp3114;
using PlayerRoles.Subroutines;
using Utils.Networking;

namespace ScpSlEmotes;

/// <summary>
/// Full-body dancing without a client mod. SCP-3114 already ships dance animations that the server
/// starts with a subroutine RPC. While a human dances, everyone else is told (through the game's
/// own RoleSyncEvent) that the player is an undisguised SCP-3114, and is then sent the 3114 dance RPC.
/// When the dance ends the real role is synced again automatically.
/// </summary>
public static class SkeletonDance
{
    private sealed class Dancer
    {
        public byte DanceId;
        public readonly HashSet<uint> PendingReceivers = new();
        public readonly HashSet<uint> SentReceivers = new();
    }

    private static readonly Dictionary<uint, Dancer> Dancers = new();
    private static byte _danceSyncIndex;
    private static bool _initialized;

    public static bool Available => _danceSyncIndex != 0;

    public static void Init()
    {
        if (_initialized)
            return;
        _initialized = true;

        if (RoleTypeId.Scp3114.TryGetRoleTemplate(out Scp3114Role template)
            && template.SubroutineModule.TryGetSubroutine(out Scp3114Dance dance))
        {
            // Same as SubroutineBase.SyncIndex (index + 1), which can't be read on the role
            // template because the template's subroutines have no Role assigned.
            _danceSyncIndex = (byte)(System.Array.IndexOf(template.SubroutineModule.AllSubroutines, dance) + 1);
            Logger.Info($"[Emotes] SCP-3114 dance subroutine sync index = {_danceSyncIndex}");
        }
        else
        {
            Logger.Warn("[Emotes] Could not find SCP-3114's dance subroutine; the Dance emote will fall back to a pose dance.");
        }

        FpcServerPositionDistributor.RoleSyncEvent += OnRoleSync;
    }

    public static void Shutdown()
    {
        if (!_initialized)
            return;
        FpcServerPositionDistributor.RoleSyncEvent -= OnRoleSync;
        Dancers.Clear();
        _initialized = false;
    }

    public static void Start(ReferenceHub hub, byte danceId)
    {
        if (!Dancers.TryGetValue(hub.netId, out Dancer d))
        {
            d = new Dancer();
            Dancers[hub.netId] = d;
        }

        d.DanceId = danceId;
        // Receivers that already see the skeleton just need the new dance id.
        foreach (uint r in d.SentReceivers)
            d.PendingReceivers.Add(r);
    }

    public static void Stop(ReferenceHub hub)
    {
        if (hub == null || !Dancers.Remove(hub.netId))
            return;
        // Nothing else to do: the next distributor tick sees no spoof, notices the previously sent
        // role differs, and re-sends the real role to every receiver.
    }

    public static bool IsDancing(ReferenceHub hub) => hub != null && Dancers.ContainsKey(hub.netId);

    private static RoleTypeId OnRoleSync(ReferenceHub target, ReferenceHub receiver, RoleTypeId supposedRole, NetworkWriter spoofedData)
    {
        if (!Available || !Dancers.TryGetValue(target.netId, out Dancer d) || receiver == target)
            return supposedRole;

        // Only spoof when the receiver would really see this player (not hidden as a spectator, etc.).
        if (supposedRole != target.GetRoleId())
            return supposedRole;

        if (!target.roleManager.PreviouslySentRole.TryGetValue(receiver.netId, out RoleTypeId prev) || prev != RoleTypeId.Scp3114)
        {
            // The RoleSyncInfo for this receiver goes out right after we return; queue the dance RPC
            // for the next frame so it arrives after the role exists on their client.
            d.PendingReceivers.Add(receiver.netId);
        }

        return RoleTypeId.Scp3114;
    }

    /// <summary>Called once per frame (after the distributor ran) to flush queued dance RPCs.</summary>
    public static void Tick()
    {
        if (!Available)
            return;

        foreach (KeyValuePair<uint, Dancer> kv in Dancers)
        {
            Dancer d = kv.Value;
            if (d.PendingReceivers.Count == 0 || !ReferenceHub.TryGetHubNetID(kv.Key, out ReferenceHub target))
                continue;

            foreach (uint receiverId in d.PendingReceivers)
            {
                if (!ReferenceHub.TryGetHubNetID(receiverId, out ReferenceHub receiver) || receiver.connectionToClient == null)
                    continue;
                if (!target.roleManager.PreviouslySentRole.TryGetValue(receiverId, out RoleTypeId sent) || sent != RoleTypeId.Scp3114)
                    continue;

                SendDanceRpc(receiver, target, true, d.DanceId);
                d.SentReceivers.Add(receiverId);
            }

            d.PendingReceivers.Clear();
        }
    }

    /// <summary>
    /// Hand-built SubroutineMessage (same layout as SubroutineMessage.Write + Scp3114Dance.ServerWriteRpc):
    /// [syncIndex][target player id][role][payload length][isDancing][danceId].
    /// </summary>
    private static void SendDanceRpc(ReferenceHub receiver, ReferenceHub target, bool dancing, byte danceId)
    {
        using NetworkWriterPooled writer = NetworkWriterPool.Get();
        writer.WriteUShort(NetworkMessageId<SubroutineMessage>.Id);
        writer.WriteByte(_danceSyncIndex);
        writer.WriteReferenceHub(target);
        writer.WriteRoleType(RoleTypeId.Scp3114);
        writer.WriteByte(2);
        writer.WriteBool(dancing);
        writer.WriteByte(danceId);
        receiver.connectionToClient.Send(writer.ToArraySegment());
    }
}
