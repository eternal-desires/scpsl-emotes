using System.Collections.Generic;
using HarmonyLib;
using LabApi.Features.Wrappers;
using Mirror;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.FirstPersonControl.NetworkMessages;
using PlayerRoles.PlayableScps.Scp3114;
using PlayerRoles.Subroutines;
using PlayerStatsSystem;
using RelativePositioning;
using UnityEngine;
using Utils.Networking;
using Logger = LabApi.Features.Console.Logger;

namespace ScpSlEmotes;

/// <summary>
/// Full-body dancing without a client mod, borrowed from SCP-3114 (the only model in the game with dance
/// animations). The server role never changes; clients are only told a different story:
///
///  - The dancer's own client is told it is a dancing SCP-3114. 3114's client code then pulls the camera
///    into third person, and a movement key makes it send "stop dancing", which we catch to end the emote.
///    It also gets an "Active" disguise of a tiny hidden ragdoll of the player's own role, and because the
///    client now counts itself as an SCP, the disguise model copies the dancing skeleton's bones:
///    the player watches their own role model dance.
///  - Other players see the real model doing a pose dance (EmoteController) by default. Non-SCP clients
///    only copy skeleton bones into a disguise during the brief equip/reveal transitions, so the full
///    dance in the player's own model can't be shown to them. With <c>own_model: false</c> they get
///    the full dance on SCP-3114's skeleton instead.
/// </summary>
public static class SkeletonDance
{
    private sealed class Dancer
    {
        public byte DanceId;
        public bool SkeletonForOthers;
        public bool OwnerSpoofed;
        public Ragdoll Disguise;
        public byte UnitNameId;
        public readonly HashSet<uint> PendingReceivers = new();
        public readonly HashSet<uint> SentReceivers = new();
    }

    private static readonly Dictionary<uint, Dancer> Dancers = new();
    private static byte _danceSyncIndex;
    private static byte _identitySyncIndex;
    private static bool _initialized;

    public static bool Available => _danceSyncIndex != 0;
    internal static byte DanceSyncIndex => _danceSyncIndex;

    public static void Init()
    {
        if (_initialized)
            return;
        _initialized = true;

        if (RoleTypeId.Scp3114.TryGetRoleTemplate(out Scp3114Role template))
        {
            SubroutineBase[] all = template.SubroutineModule.AllSubroutines;
            // Same as SubroutineBase.SyncIndex (index + 1), which can't be read on the role template.
            if (template.SubroutineModule.TryGetSubroutine(out Scp3114Dance dance))
                _danceSyncIndex = (byte)(System.Array.IndexOf(all, dance) + 1);
            if (template.SubroutineModule.TryGetSubroutine(out Scp3114Identity identity))
                _identitySyncIndex = (byte)(System.Array.IndexOf(all, identity) + 1);
        }

        if (Available)
            Logger.Info($"[Emotes] SCP-3114 dance sync index = {_danceSyncIndex}, identity sync index = {_identitySyncIndex}");
        else
            Logger.Warn("[Emotes] Could not find SCP-3114's dance subroutine; the Dance emote will be a pose dance only.");

        FpcServerPositionDistributor.RoleSyncEvent += OnRoleSync;
    }

    public static void Shutdown()
    {
        if (!_initialized)
            return;
        FpcServerPositionDistributor.RoleSyncEvent -= OnRoleSync;
        foreach (uint netId in new List<uint>(Dancers.Keys))
            if (ReferenceHub.TryGetHubNetID(netId, out ReferenceHub hub))
                Stop(hub);
        Dancers.Clear();
        _initialized = false;
    }

    /// <param name="skeletonForOthers">Show other players SCP-3114's dancing skeleton (instead of the real model's pose dance).</param>
    /// <param name="thirdPerson">Show the dancer their own dance in third person (movement cancels).</param>
    /// <returns>False if there is nothing for this class to do.</returns>
    public static bool Start(ReferenceHub hub, byte danceId, bool skeletonForOthers, bool thirdPerson)
    {
        if (!Available)
            return false;
        thirdPerson &= hub.connectionToClient != null;

        if (!Dancers.TryGetValue(hub.netId, out Dancer d))
        {
            if (!skeletonForOthers && !thirdPerson)
                return false;
            d = new Dancer { SkeletonForOthers = skeletonForOthers };
            Dancers[hub.netId] = d;

            if (thirdPerson)
            {
                // In own-model mode the dancer watches their own role model; in skeleton mode the skeleton,
                // like everyone else.
                if (!skeletonForOthers && _identitySyncIndex != 0)
                {
                    d.UnitNameId = hub.roleManager.CurrentRole is HumanRole human ? human.UnitNameId : (byte)0;
                    // The disguise source: a tiny frozen ragdoll of the player's own role, at their feet.
                    d.Disguise = Ragdoll.SpawnRagdoll(hub.GetRoleId(), hub.transform.position, hub.transform.rotation,
                        new CustomReasonDamageHandler(""), hub.nicknameSync.MyNick, Vector3.one * 0.01f, owner: hub);
                    d.Disguise?.Freeze();
                }

                SendSpoofedRole(hub, hub);
                d.OwnerSpoofed = true;
                d.PendingReceivers.Add(hub.netId);
            }
        }

        d.DanceId = danceId;
        // Receivers that already see the dance just need the new dance id.
        foreach (uint r in d.SentReceivers)
            d.PendingReceivers.Add(r);
        return true;
    }

    public static void Stop(ReferenceHub hub)
    {
        if (hub == null || !Dancers.TryGetValue(hub.netId, out Dancer d))
            return;
        Dancers.Remove(hub.netId);

        // The dancer's own client: back to the real role, and so to first person, right away.
        // Without spawn flags, so the client doesn't play the "YOU ARE ..." intro again.
        if (d.OwnerSpoofed && hub.connectionToClient != null)
        {
            PlayerRoleBase role = hub.roleManager.CurrentRole;
            RoleSpawnFlags flags = role.ServerSpawnFlags;
            role.ServerSpawnFlags = RoleSpawnFlags.None;
            try
            {
                hub.connectionToClient.Send(new RoleSyncInfo(hub, role.RoleTypeId, hub, null));
            }
            finally
            {
                role.ServerSpawnFlags = flags;
            }
        }

        // Everyone else (skeleton mode): the next distributor tick sees no spoof, notices the previously
        // sent role differs and re-sends the real one.
        if (d.Disguise != null && !d.Disguise.IsDestroyed)
            d.Disguise.Destroy();
    }

    public static bool IsDancing(ReferenceHub hub) => hub != null && Dancers.ContainsKey(hub.netId);

    /// <summary>True when other players see this dancer as SCP-3114's skeleton (so the pose dance must hold still).</summary>
    public static bool ShowsSkeletonToOthers(ReferenceHub hub) => hub != null && Dancers.TryGetValue(hub.netId, out Dancer d) && d.SkeletonForOthers;

    private static RoleTypeId OnRoleSync(ReferenceHub target, ReferenceHub receiver, RoleTypeId supposedRole, NetworkWriter spoofedData)
    {
        if (!Dancers.TryGetValue(target.netId, out Dancer d) || !d.SkeletonForOthers || receiver == target)
            return supposedRole;

        // Only spoof when the receiver would really see this player (not hidden as a spectator, etc.).
        if (supposedRole != target.GetRoleId())
            return supposedRole;

        if (!target.roleManager.PreviouslySentRole.TryGetValue(receiver.netId, out RoleTypeId prev) || prev != RoleTypeId.Scp3114)
        {
            // Send our own 3114 RoleSyncInfo (a human's spawn data, e.g. an MTF unit byte, would not parse
            // as 3114's) and mark it sent, so the distributor's own SendRole is skipped this frame.
            SendSpoofedRole(target, receiver);
            target.roleManager.PreviouslySentRole[receiver.netId] = RoleTypeId.Scp3114;
            // The dance RPC goes out next frame, after the role exists on their client.
            d.PendingReceivers.Add(receiver.netId);
        }

        return RoleTypeId.Scp3114;
    }

    /// <summary>Called once per frame to flush queued disguise and dance RPCs.</summary>
    public static void Tick()
    {
        foreach (KeyValuePair<uint, Dancer> kv in Dancers)
        {
            Dancer d = kv.Value;
            if (d.PendingReceivers.Count == 0 || !ReferenceHub.TryGetHubNetID(kv.Key, out ReferenceHub target))
                continue;

            foreach (uint receiverId in d.PendingReceivers)
            {
                if (!ReferenceHub.TryGetHubNetID(receiverId, out ReferenceHub receiver) || receiver.connectionToClient == null)
                    continue;
                bool isOwner = receiver == target;
                if (isOwner ? !d.OwnerSpoofed
                            : !target.roleManager.PreviouslySentRole.TryGetValue(receiverId, out RoleTypeId sent) || sent != RoleTypeId.Scp3114)
                    continue;

                if (isOwner && d.Disguise != null && !d.Disguise.IsDestroyed)
                    SendIdentityRpc(receiver, target, d.Disguise, d.UnitNameId, Scp3114Identity.DisguiseStatus.Active);
                SendDanceRpc(receiver, target, true, d.DanceId);
                d.SentReceivers.Add(receiverId);
            }

            d.PendingReceivers.Clear();
        }
    }

    /// <summary>
    /// RoleSyncInfo as the game writes it, but for SCP-3114: [target netId][role][spawn flags, own client only]
    /// [3114 public spawn data = relative position + horizontal look].
    /// </summary>
    private static void SendSpoofedRole(ReferenceHub target, ReferenceHub receiver)
    {
        using NetworkWriterPooled writer = NetworkWriterPool.Get();
        writer.WriteUShort(NetworkMessageId<RoleSyncInfo>.Id);
        writer.WriteUInt(target.netId);
        writer.WriteRoleType(RoleTypeId.Scp3114);
        if (receiver == target)
            writer.WriteByte((byte)RoleSpawnFlags.None);
        writer.WriteRelativePosition(new RelativePosition(target.transform.position));
        ushort syncH = 0;
        if (target.roleManager.CurrentRole is IFpcRole fpc)
            fpc.FpcModule.MouseLook.GetSyncValues(0, out syncH, out _);
        writer.WriteUShort(syncH);
        receiver.connectionToClient.Send(writer.ToArraySegment());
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

    /// <summary>
    /// Scp3114Identity.ServerWriteRpc layout: [cooldown NextUse][cooldown InitialTime][ragdoll][unit name id][status].
    /// </summary>
    private static void SendIdentityRpc(ReferenceHub receiver, ReferenceHub target, Ragdoll disguise, byte unitNameId, Scp3114Identity.DisguiseStatus status)
    {
        using NetworkWriterPooled payload = NetworkWriterPool.Get();
        payload.WriteDouble(NetworkTime.time + 3600.0);
        payload.WriteDouble(NetworkTime.time);
        payload.WriteNetworkBehaviour(disguise.Base);
        payload.WriteByte(unitNameId);
        payload.WriteByte((byte)status);

        using NetworkWriterPooled writer = NetworkWriterPool.Get();
        writer.WriteUShort(NetworkMessageId<SubroutineMessage>.Id);
        writer.WriteByte(_identitySyncIndex);
        writer.WriteReferenceHub(target);
        writer.WriteRoleType(RoleTypeId.Scp3114);
        writer.WriteByte((byte)payload.Position);
        writer.WriteBytes(payload.buffer, 0, payload.Position);
        receiver.connectionToClient.Send(writer.ToArraySegment());
    }
}

/// <summary>
/// The dancer's own client believes it is a dancing SCP-3114; when the player presses a movement key it
/// sends 3114's "stop dancing" command. The server would ignore it (the real role isn't 3114), so catch it
/// here and end the emote, which also drops the third-person camera.
/// </summary>
[HarmonyPatch(typeof(SubroutineMessage), nameof(SubroutineMessage.ServerApplyTrigger))]
internal static class DanceCancelPatch
{
    private static readonly AccessTools.StructFieldRef<SubroutineMessage, int> IndexRef = AccessTools.StructFieldRefAccess<SubroutineMessage, int>("_subroutineIndex");
    private static readonly AccessTools.StructFieldRef<SubroutineMessage, RoleTypeId> RoleRef = AccessTools.StructFieldRefAccess<SubroutineMessage, RoleTypeId>("_role");

    private static void Prefix(ref SubroutineMessage __instance, NetworkConnection conn)
    {
        if (!SkeletonDance.Available || IndexRef(ref __instance) != SkeletonDance.DanceSyncIndex || RoleRef(ref __instance) != RoleTypeId.Scp3114)
            return;
        if (!ReferenceHub.TryGetHub(conn, out ReferenceHub hub) || !SkeletonDance.IsDancing(hub) || hub.GetRoleId() == RoleTypeId.Scp3114)
            return;
        EmoteController.Stop(Player.Get(hub), "moved");
    }
}
