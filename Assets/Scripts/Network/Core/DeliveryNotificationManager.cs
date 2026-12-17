using System;
using System.Collections.Generic;
using System.IO;

// Lab 8: the header of every game packet, one manager per connection.
//
//   sending:    WriteSequenceNumber gives the packet its number and keeps it "in flight",
//               WritePendingAcks adds the oldest range of the other side's packets we received
//   receiving:  ProcessSequenceNumber drops old packets and notes the new one for the ack,
//               ProcessAcks matches the range against our packets in flight
//   every frame ProcessTimedOutPackets: no ack after 'timeout' seconds = the packet failed
//
// The game listens to onDeliverySuccess / onDeliveryFailure: the reliable channel and the
// replication manager decide what to send again.
// Sequence numbers are int, not ushort: at 60 packets per second they last more than a year.
public class DeliveryNotificationManager
{
    // Seconds. NetUtil.NowMs and not Time.time: it also runs while the game is paused.
    public Func<float> clock = () => NetUtil.NowMs / 1000f;

    public float timeout = 0.5f;
    public float rtt;                                           // smoothed round trip, seconds
    public int dispatched, delivered, dropped;                  // statistics for the overlay
    public Action<int> onDeliverySuccess, onDeliveryFailure;

    int m_nextOutgoingSequence;
    int m_nextExpectedSequence;
    readonly List<(int sequence, float timeDispatched)> m_inFlight = new List<(int, float)>();   // oldest first
    readonly List<AckRange> m_pendingAcks = new List<AckRange>();

    public int InFlight { get { return m_inFlight.Count; } }
    public float Loss { get { return dropped + delivered == 0 ? 0f : dropped / (float)(dropped + delivered); } }

    // ------------------------------------------------------------------- sending ---
    public int WriteSequenceNumber(BinaryWriter writer)
    {
        int sequence = m_nextOutgoingSequence++;
        writer.Write(sequence);
        dispatched++;
        m_inFlight.Add((sequence, clock()));
        return sequence;
    }

    // One range per packet, the oldest. Once written it is crossed off.
    public void WritePendingAcks(BinaryWriter writer)
    {
        bool hasAcks = m_pendingAcks.Count > 0;
        writer.Write(hasAcks);
        if (hasAcks)
        {
            m_pendingAcks[0].Write(writer);
            m_pendingAcks.RemoveAt(0);
        }
    }

    // ----------------------------------------------------------------- receiving ---
    // False for an old packet (it arrived after a newer one): the caller drops it.
    public bool ProcessSequenceNumber(BinaryReader reader)
    {
        int sequence = reader.ReadInt32();
        if (sequence < m_nextExpectedSequence) return false;
        m_nextExpectedSequence = sequence + 1;
        AddPendingAck(sequence);
        return true;
    }

    void AddPendingAck(int sequence)
    {
        if (m_pendingAcks.Count == 0 || !m_pendingAcks[m_pendingAcks.Count - 1].ExtendIfShould(sequence))
            m_pendingAcks.Add(new AckRange(sequence));

        // A peer that stops sending must not make this list grow for ever.
        if (m_pendingAcks.Count > 64) m_pendingAcks.RemoveAt(0);
    }

    public void ProcessAcks(BinaryReader reader)
    {
        if (!reader.ReadBoolean()) return;
        int nextAcked = reader.ReadInt32();
        int onePastAcked = nextAcked + reader.ReadByte();

        // Every pass removes a packet or moves nextAcked, so the loop always ends.
        while (nextAcked < onePastAcked && m_inFlight.Count > 0)
        {
            var packet = m_inFlight[0];
            if (packet.sequence < nextAcked)                // older than the range: never acked, lost
            {
                m_inFlight.RemoveAt(0);
                Failure(packet.sequence);
            }
            else if (packet.sequence == nextAcked)          // acked
            {
                m_inFlight.RemoveAt(0);
                Success(packet.sequence, packet.timeDispatched);
                nextAcked++;
            }
            else nextAcked = packet.sequence;               // that one already timed out: skip to ours
        }
    }

    // Every frame. Nothing else notices an ack that never comes.
    public void ProcessTimedOutPackets()
    {
        while (m_inFlight.Count > 0 && clock() - m_inFlight[0].timeDispatched > timeout)
        {
            int sequence = m_inFlight[0].sequence;
            m_inFlight.RemoveAt(0);
            Failure(sequence);
        }
    }

    void Success(int sequence, float timeDispatched)
    {
        delivered++;
        float sample = clock() - timeDispatched;
        rtt = rtt <= 0f ? sample : rtt + (sample - rtt) * 0.1f;     // 10 % toward the new round trip
        if (onDeliverySuccess != null) onDeliverySuccess(sequence);
    }

    void Failure(int sequence)
    {
        dropped++;
        if (onDeliveryFailure != null) onDeliveryFailure(sequence);
    }
}

// "I got your packets start .. start + count - 1". 5 bytes.
public class AckRange
{
    public int start;
    public byte count = 1;

    public AckRange(int sequence) { start = sequence; }

    public bool ExtendIfShould(int sequence)
    {
        if (sequence != start + count || count == 255) return false;
        count++;
        return true;
    }

    public void Write(BinaryWriter writer) { writer.Write(start); writer.Write(count); }
}
