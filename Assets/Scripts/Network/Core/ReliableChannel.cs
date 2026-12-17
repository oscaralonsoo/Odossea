using System;
using System.Collections.Generic;
using System.IO;

// Lab 8: messages that must arrive, every one, once and in order (events: shoot, cube gone,
// scene change). One per connection, used both ways.
//
//   sender:    every message waits in m_unacked until a packet that carried it is acked.
//              Every tick the packet carries the whole list, oldest first, up to 32.
//   receiver:  handles a message only if its id is the next one expected. Copies are skipped.
//
// Positions do NOT use this: a lost position is replaced by the next tick's one.
public class ReliableChannel
{
    const int MaxPerPacket = 32;                // stays well under 1200 bytes

    readonly MsgType m_type;
    readonly List<(int id, byte[] data)> m_unacked = new List<(int, byte[])>();   // oldest first
    readonly Dictionary<int, int> m_lastIdIn = new Dictionary<int, int>();         // packet -> newest message in it
    int m_nextId, m_lastWritten;
    int m_nextExpected;

    public ReliableChannel(MsgType type) { m_type = type; }

    public int Unacked { get { return m_unacked.Count; } }

    public void Send(byte[] data) { m_unacked.Add((m_nextId++, data)); }

    // Once per tick. Null when nothing waits.
    public byte[] WritePacket()
    {
        if (m_unacked.Count == 0) return null;
        int count = Math.Min(m_unacked.Count, MaxPerPacket);

        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);
        writer.Write((byte)m_type);
        writer.Write(count);
        for (int i = 0; i < count; i++)
        {
            writer.Write(m_unacked[i].id);
            writer.Write((ushort)m_unacked[i].data.Length);
            writer.Write(m_unacked[i].data);
        }
        m_lastWritten = m_unacked[count - 1].id;
        return stream.ToArray();
    }

    // With the number the packet got in the header.
    public void OnSent(int packet) { m_lastIdIn[packet] = m_lastWritten; }

    // Its messages are still in m_unacked: the next tick carries them again.
    public void HandleDeliveryFailure(int packet) { m_lastIdIn.Remove(packet); }

    public void HandleDeliverySuccess(int packet)
    {
        int last;
        if (m_lastIdIn.TryGetValue(packet, out last))
        {
            m_lastIdIn.Remove(packet);
            m_unacked.RemoveAll(m => m.id <= last);
        }
    }

    // The MsgType byte was already read.
    public void ReadPacket(BinaryReader reader, Action<byte[]> handle)
    {
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            byte[] data = reader.ReadBytes(reader.ReadUInt16());   // read whole, even to skip it
            if (id < m_nextExpected) continue;                     // a copy, already handled
            m_nextExpected = id + 1;
            handle(data);
        }
    }

    public void Clear()
    {
        m_unacked.Clear();
        m_lastIdIn.Clear();
    }
}
