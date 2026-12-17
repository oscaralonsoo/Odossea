// First byte of every datagram: it says what follows.
//
// Lobby datagrams are a single Text message. Every game datagram starts with Packet, then the
// Lab 8 header (sequence number and acks), the sender's tick, and one more MsgType that says
// what the rest of the packet is:
//
//   [Packet][int sequence][bool hasAcks (int start, byte count)][int tick][MsgType][payload]
public enum MsgType : byte
{
    Text = 1,          // lobby and chat: "JOIN:Anna", "CHAT:hello", "START:1"...
    PlayerState = 2,   // unreliable, every tick: the bones of one player (each PC sends its own)
    Event = 4,         // ReliableChannel: shoot request, cube gone, scene change (every one, once, in order)
    Replication = 6,   // host to client, every tick: world state (Create/Update/Destroy), re-marked on failure
    Packet = 7,        // a game datagram: the Lab 8 header follows (see GameNet.SendPacket)
    KeepAlive = 8      // nothing to say this tick: sent anyway so the acks keep flowing (Lab 8 slide 22)
}
