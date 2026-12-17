using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Host side, ONE PER CLIENT (each client loses different packets): the game marks changes,
// WritePackets() turns them into bytes once per tick.
//
// Lab 8: instead of Lab 7's blind 1 s repeat of every Create and Destroy, the manager notes what
// each packet carried. Acked: forget the note. Failed: mark those objects again, so the next
// tick sends their state of NOW (not a copy of the old packet).
//
// Packet body (after the header): [MsgType.Replication][int count] then entries
//   Destroy:          [int id][byte action]
//   Create / Update:  [int id][byte action][byte type][object fields]
public class ReplicationManagerServer
{
    const int MaxPacketBytes = 1100;

    public struct OutPacket
    {
        public byte[] data;
        public List<(int id, ReplicationAction action)> carried;
    }

    readonly NetLinkingContext m_linking;
    readonly Dictionary<int, ReplicationAction> m_pending = new Dictionary<int, ReplicationAction>();
    readonly Dictionary<int, List<(int id, ReplicationAction action)>> m_carried =
        new Dictionary<int, List<(int, ReplicationAction)>>();

    public ReplicationManagerServer(NetLinkingContext linking) { m_linking = linking; }

    public void MarkCreate(int id) { m_pending[id] = ReplicationAction.Create; }

    public void MarkDestroy(int id) { m_pending[id] = ReplicationAction.Destroy; }

    // An Update never replaces a pending Create or Destroy.
    public void MarkUpdate(int id)
    {
        if (!m_pending.ContainsKey(id)) m_pending[id] = ReplicationAction.Update;
    }

    public void Reset()
    {
        m_pending.Clear();
        m_carried.Clear();
    }

    // ------------------------------------------------------ delivery results ---
    public void OnSent(int packet, List<(int id, ReplicationAction action)> carried) { m_carried[packet] = carried; }

    public void HandleDeliverySuccess(int packet) { m_carried.Remove(packet); }

    public void HandleDeliveryFailure(int packet)
    {
        List<(int id, ReplicationAction action)> carried;
        if (!m_carried.TryGetValue(packet, out carried)) return;   // not ours (events, player state)
        m_carried.Remove(packet);

        foreach ((int id, ReplicationAction action) in carried)
        {
            if (action == ReplicationAction.Destroy) MarkDestroy(id);       // a lost Destroy always goes again
            else if (m_linking.Find(id) == null) continue;                  // destroyed since: its Destroy is on its way
            else if (action == ReplicationAction.Create) MarkCreate(id);
            else MarkUpdate(id);
        }
    }

    // ----------------------------------------------------------------- writing ---
    public List<OutPacket> WritePackets()
    {
        List<OutPacket> packets = new List<OutPacket>();
        if (m_pending.Count == 0) return packets;

        MemoryStream body = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(body);
        List<(int id, ReplicationAction action)> carried = new List<(int, ReplicationAction)>();

        foreach (KeyValuePair<int, ReplicationAction> entry in m_pending)
        {
            NetObject obj = null;
            if (entry.Value != ReplicationAction.Destroy)
            {
                GameObject go = m_linking.Find(entry.Key);
                if (go == null) continue;
                obj = go.GetComponent<NetObject>();
                if (obj == null) continue;
            }

            writer.Write(entry.Key);
            writer.Write((byte)entry.Value);
            if (obj != null)
            {
                writer.Write(obj.type);
                obj.Write(writer);
            }
            carried.Add((entry.Key, entry.Value));

            if (body.Length >= MaxPacketBytes)
            {
                packets.Add(Finish(body, carried));
                body = new MemoryStream();
                writer = new BinaryWriter(body);
                carried = new List<(int, ReplicationAction)>();
            }
        }
        if (carried.Count > 0) packets.Add(Finish(body, carried));

        m_pending.Clear();
        return packets;
    }

    static OutPacket Finish(MemoryStream body, List<(int id, ReplicationAction action)> carried)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);
        writer.Write((byte)MsgType.Replication);
        writer.Write(carried.Count);
        writer.Write(body.ToArray());
        return new OutPacket { data = stream.ToArray(), carried = carried };
    }
}
