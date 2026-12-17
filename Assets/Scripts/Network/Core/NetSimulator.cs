using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using UnityEngine;

// The Lab 6 network simulator, in the build. EVERY datagram of the game (lobby and game, host
// and client) goes through Send instead of socket.SendTo. It waits latency +- jitter before
// really sending it, and drops it with probability loss. Jitter can reorder packets.
//
// F2 opens the sliders (NetSimulatorPanel), so the teacher can test any value in the .exe.
// Thread safe: the client's ping thread sends too.
public static class NetSimulator
{
    public static bool enabled = false;
    public static float latencyMs = 100f;       // one way
    public static float jitterMs = 30f;
    public static float lossPercent = 10f;

    public static int sent, dropped;

    struct Delayed
    {
        public long at;
        public Socket socket;
        public byte[] data;
        public EndPoint to;
    }

    static readonly object s_lock = new object();
    static readonly List<Delayed> s_queue = new List<Delayed>();
    static readonly System.Random s_random = new System.Random();

    public static int Pending { get { lock (s_lock) return s_queue.Count; } }

    public static void Send(Socket socket, byte[] data, EndPoint to)
    {
        if (socket == null || to == null || data == null) return;

        lock (s_lock)
        {
            sent++;
            if (!enabled)
            {
                SendNow(socket, data, to);
                return;
            }

            if (s_random.NextDouble() * 100.0 < lossPercent)
            {
                dropped++;
                return;
            }

            double delay = latencyMs + (s_random.NextDouble() * 2.0 - 1.0) * jitterMs;
            Delayed d = new Delayed();
            d.at = NetUtil.NowMs + (long)Math.Max(0.0, delay);
            d.socket = socket;
            d.data = data;
            d.to = to;
            s_queue.Add(d);
        }
    }

    // Goodbyes (LEAVE, CLOSED) skip the simulator: the socket closes right after them.
    public static void SendNow(Socket socket, byte[] data, EndPoint to)
    {
        if (socket == null || to == null) return;
        try { socket.SendTo(data, to); }
        catch (Exception) { }     // closed socket or unreachable: UDP does not promise anything
    }

    // Every frame (NetSimulatorPanel.Update) and from the client's ping thread.
    public static void Flush()
    {
        lock (s_lock)
        {
            long now = NetUtil.NowMs;
            for (int i = 0; i < s_queue.Count;)
            {
                if (s_queue[i].at <= now)
                {
                    Delayed d = s_queue[i];
                    s_queue.RemoveAt(i);
                    SendNow(d.socket, d.data, d.to);
                }
                else i++;
            }
        }
    }

    public static void ResetStats()
    {
        lock (s_lock) { sent = 0; dropped = 0; }
    }
}
