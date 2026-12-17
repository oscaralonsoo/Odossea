using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

// The room code the host shows instead of its IP, like "K7P2QX".
//
// It is random and new every time a room is opened, even if the IP is the same: it says
// nothing about the IP. The client finds the host by asking the whole local network
// (UDP broadcast) "who has room K7P2QX?" and the host with that code answers. The answer
// comes from the host's address, and that is where the client then sends its JOIN.
//
//   client -> broadcast   FIND:K7P2QX
//   host   -> client      FOUND:K7P2QX
//
// The letters that look alike (0/O, 1/I/L) are left out, so the code is easy to read aloud.
public static class RoomCode
{
    public const int Length = 6;
    const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public static string NewCode()
    {
        byte[] bytes = new byte[Length];
        using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);

        StringBuilder sb = new StringBuilder(Length);
        foreach (byte b in bytes) sb.Append(Alphabet[b % Alphabet.Length]);
        return sb.ToString();
    }

    // The game font (Hydrogen Whiskey) draws 7 like "?" and 2 like "z": the code is shown in
    // TMP's plain default font so nobody misreads it. Rich text tag, for TextMeshPro texts.
    public static string Readable(string code)
    {
        return "<font=\"LiberationSans SDF\"><b>" + code + "</b></font>";
    }

    // "k7p 2qx" or "K7P-2QX" -> "K7P2QX". Null if it is not a valid code.
    public static string Normalize(string raw)
    {
        if (raw == null) return null;
        StringBuilder sb = new StringBuilder();
        foreach (char ch in raw.ToUpperInvariant())
        {
            if (ch == ' ' || ch == '-') continue;
            if (Alphabet.IndexOf(ch) < 0) return null;
            sb.Append(ch);
        }
        return sb.Length == Length ? sb.ToString() : null;
    }

    // Where to send FIND: the broadcast address of every network this PC is on, the general
    // broadcast (some PCs only use one network card for it) and this PC itself (host and
    // client on the same PC).
    public static List<IPEndPoint> SearchTargets(int port)
    {
        List<IPEndPoint> targets = new List<IPEndPoint>();
        targets.Add(new IPEndPoint(IPAddress.Broadcast, port));
        targets.Add(new IPEndPoint(IPAddress.Loopback, port));

        try
        {
            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                foreach (UnicastIPAddressInformation info in nic.GetIPProperties().UnicastAddresses)
                {
                    if (info.Address.AddressFamily != AddressFamily.InterNetwork || info.IPv4Mask == null) continue;

                    byte[] ip = info.Address.GetAddressBytes();
                    byte[] mask = info.IPv4Mask.GetAddressBytes();
                    byte[] broadcast = new byte[4];
                    for (int i = 0; i < 4; i++) broadcast[i] = (byte)(ip[i] | ~mask[i]);

                    IPEndPoint target = new IPEndPoint(new IPAddress(broadcast), port);
                    if (!targets.Contains(target)) targets.Add(target);
                }
            }
        }
        catch (Exception) { }   // some platforms do not list the network cards: the general broadcast is still there

        return targets;
    }
}
