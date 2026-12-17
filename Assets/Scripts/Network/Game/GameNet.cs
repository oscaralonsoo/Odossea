using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

// Network of the game scenes, created by the lobby when the host presses Start.
//
// Every tick (20 per second) each PC sends, to every peer, at least one packet:
//   player state   unreliable: the bones of its own player. Lost? The next tick has a newer one
//   replication    host only, unreliable, but what a failed packet carried is marked again (Lab 8)
//   events         ReliableChannel: every one, once, in order (shoot, cube gone, scene change)
//   keep alive     only when there is nothing else, so the acks keep flowing
//
// Every packet carries the Lab 8 header (sequence + ack range) and the sender's tick. The tick
// feeds the RenderClock of that peer, which the remote objects use to interpolate (Lab 9).
// Only the host changes scenes; the client asks with a SceneRequest.
public class GameNet : MonoBehaviour
{
    public static GameNet Instance { get; private set; }

    public const float TickRate = 20f;
    public const float TickSeconds = 1f / TickRate;

    public string menuSceneName = "MainMenu";

    // Everything this PC keeps about one other PC.
    public class Peer
    {
        public int index;
        public readonly DeliveryNotificationManager delivery = new DeliveryNotificationManager();
        public readonly ReliableChannel events = new ReliableChannel(MsgType.Event);
        public readonly RenderClock clock = new RenderClock();
        public ReplicationManagerServer replication;            // host only, one per client (Lab 8)
        public int bytesThisSecond, bytesLastSecond, packetsThisSecond, packetsLastSecond;
    }

    NetLink m_link;
    readonly Dictionary<int, Peer> m_peers = new Dictionary<int, Peer>();
    readonly Dictionary<int, Interpolation<PlayerStateDTO>> m_playerStates = new Dictionary<int, Interpolation<PlayerStateDTO>>();
    readonly Dictionary<int, int> m_playerSource = new Dictionary<int, int>();   // player index -> peer it came from

    public readonly NetLinkingContext Linking = new NetLinkingContext();
    ReplicationManagerClient m_repClient;

    int m_tick;
    float m_nextTick;
    float m_statsAt;
    bool m_showStats = true;
    string m_requestedScene = "";
    string m_banner = "";
    float m_bannerUntil;

    public bool IsHost { get { return m_link != null && m_link.IsHost; } }
    public bool IsConnected { get { return m_link != null; } }

    // Tick of the packet being read right now: NetObject.Read stores its state with it.
    public int PacketTick { get; private set; }

    public static GameNet Create(NetLink link)
    {
        GameObject go = new GameObject("GameNet");
        DontDestroyOnLoad(go);
        GameNet net = go.AddComponent<GameNet>();
        net.Init(link);
        return net;
    }

    public void Init(NetLink link)
    {
        Instance = this;
        m_link = link;
        link.Game = this;
        m_repClient = new ReplicationManagerClient(Linking, NetPrefabTable.Load());
        link.GameMessage += OnGameMessage;
        link.LinkClosed += OnLinkClosed;
        SceneManager.sceneLoaded += OnSceneLoaded;
        m_nextTick = Time.unscaledTime;
    }

    void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (m_link != null)
        {
            m_link.GameMessage -= OnGameMessage;
            m_link.LinkClosed -= OnLinkClosed;
        }
        if (Instance == this) Instance = null;
    }

    // ------------------------------------------------------------------- Peers ---
    Peer GetPeer(int index)
    {
        Peer peer;
        if (m_peers.TryGetValue(index, out peer)) return peer;

        peer = new Peer();
        peer.index = index;
        // Every PC replicates what it owns: the host the level, each PC its own cubes.
        peer.replication = new ReplicationManagerServer(Linking);
        // A late peer must get every object that already exists.
        foreach (int id in Linking.IdsSnapshot()) if (OwnsId(id)) peer.replication.MarkCreate(id);

        // Every delivery result goes to everything that may have written into that packet.
        // Each one only reacts to packets it knows (Lab 8 slide 28).
        Peer p = peer;
        peer.delivery.onDeliverySuccess = seq =>
        {
            p.events.HandleDeliverySuccess(seq);
            if (p.replication != null) p.replication.HandleDeliverySuccess(seq);
        };
        peer.delivery.onDeliveryFailure = seq =>
        {
            p.events.HandleDeliveryFailure(seq);
            if (p.replication != null) p.replication.HandleDeliveryFailure(seq);
        };

        m_peers[index] = peer;
        return peer;
    }

    // Client: the host is peer 0. Host: the one client in a 2-player game.
    public RenderClock ClockOf(int peerIndex)
    {
        Peer peer;
        return m_peers.TryGetValue(peerIndex, out peer) ? peer.clock : null;
    }

    // The clock of the host, for the replicated objects on the client.
    public RenderClock HostClock { get { return ClockOf(0); } }

    // ------------------------------------------------------------------ Update ---
    void Update()
    {
        if (m_link == null) return;

        foreach (int index in m_link.Peers) GetPeer(index);

        foreach (Peer peer in m_peers.Values)
        {
            peer.delivery.ProcessTimedOutPackets();
            peer.clock.Update(Time.unscaledDeltaTime, TickSeconds);
        }

        // Fixed rate, not "every 50 ms after the last frame": the receivers' render clocks
        // assume 20 ticks per second. If we fall far behind (loading a scene) we do not catch up.
        float now = Time.unscaledTime;
        if (now - m_nextTick > 0.5f) m_nextTick = now;
        int guard = 0;
        while (now >= m_nextTick && guard++ < 3)
        {
            m_nextTick += TickSeconds;
            Tick();
        }

        if (UnityEngine.InputSystem.Keyboard.current != null
            && UnityEngine.InputSystem.Keyboard.current.f3Key.wasPressedThisFrame) m_showStats = !m_showStats;

        if (Time.unscaledTime >= m_statsAt)
        {
            m_statsAt = Time.unscaledTime + 1f;
            foreach (Peer peer in m_peers.Values)
            {
                peer.bytesLastSecond = peer.bytesThisSecond;
                peer.packetsLastSecond = peer.packetsThisSecond;
                peer.bytesThisSecond = 0;
                peer.packetsThisSecond = 0;
            }
        }
    }

    void Tick()
    {
        m_tick++;
        MarkReplicationUpdates();

        byte[] playerState = BuildLocalPlayerState();

        foreach (Peer peer in m_peers.Values)
        {
            bool sentSomething = false;

            if (peer.replication != null)
            {
                foreach (ReplicationManagerServer.OutPacket packet in peer.replication.WritePackets())
                {
                    peer.replication.OnSent(SendPacket(peer, packet.data), packet.carried);
                    sentSomething = true;
                }
            }

            byte[] events = peer.events.WritePacket();
            if (events != null)
            {
                peer.events.OnSent(SendPacket(peer, events));
                sentSomething = true;
            }

            if (playerState != null)
            {
                SendPacket(peer, playerState);
                sentSomething = true;
            }

            // Both sides send every tick, or the acks stop and everything looks lost (Lab 8 slide 22).
            if (!sentSomething) SendPacket(peer, new byte[] { (byte)MsgType.KeepAlive });
        }
    }

    // [Packet][sequence][acks][tick][body: MsgType + payload]. Returns the sequence number.
    int SendPacket(Peer peer, byte[] body)
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);
        writer.Write((byte)MsgType.Packet);
        int sequence = peer.delivery.WriteSequenceNumber(writer);
        peer.delivery.WritePendingAcks(writer);
        writer.Write(m_tick);
        writer.Write(body);

        byte[] data = stream.ToArray();
        m_link.SendGameTo(peer.index, data);
        peer.bytesThisSecond += data.Length;
        peer.packetsThisSecond++;
        return sequence;
    }

    // ------------------------------------------------------------ Replication ---
    void MarkReplicationUpdates()
    {
        foreach (int id in Linking.IdsSnapshot())
        {
            if (!OwnsId(id)) continue;

            GameObject go = Linking.Find(id);
            if (go == null)
            {
                Linking.Unregister(id);
                ForEachReplication(r => r.MarkDestroy(id));
                continue;
            }
            NetObject obj = go.GetComponent<NetObject>();
            if (obj != null && obj.OwnedHere && obj.ShouldSend()) ForEachReplication(r => r.MarkUpdate(id));
        }
    }

    void ForEachReplication(Action<ReplicationManagerServer> action)
    {
        foreach (Peer peer in m_peers.Values)
            if (peer.replication != null) action(peer.replication);
    }

    // Scene objects (negative IDs) belong to the host, spawned ones to the PC in their top byte.
    public static bool OwnsId(int id)
    {
        if (id < 0) return NetSession.IsHost;
        return (id >> 24) == NetSession.LocalIndex;
    }

    public int RegisterNew(NetObject obj)
    {
        int id = Linking.RegisterNew(obj.gameObject);
        obj.id = id;
        ForEachReplication(r => r.MarkCreate(id));
        return id;
    }

    public void RegisterWithId(NetObject obj, int id)
    {
        obj.id = id;
        Linking.Register(obj.gameObject, id);
        if (IsHost) ForEachReplication(r => r.MarkCreate(id));
    }

    public void NetObjectDestroyed(NetObject obj)
    {
        Linking.Unregister(obj.id);
        if (OwnsId(obj.id)) ForEachReplication(r => r.MarkDestroy(obj.id));
    }

    // ---------------------------------------------------------------- Sending ---
    byte[] BuildLocalPlayerState()
    {
        NetPlayerSync local = NetPlayerSync.Local;
        if (local == null) return null;

        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);
        writer.Write((byte)MsgType.PlayerState);
        Serializer.Write(writer, local.BuildState());
        return stream.ToArray();
    }

    // Host: to every client. Client: to the host. Goes out with the next tick.
    public void SendEvent(GameEventDTO ev)
    {
        if (m_link == null) return;
        foreach (int index in m_link.Peers) GetPeer(index).events.Send(Serializer.Serialize(ev));
    }

    // -------------------------------------------------------------- Receiving ---
    // The states of a remote player, oldest first, with the tick they were made at.
    public Interpolation<PlayerStateDTO> PlayerStates(int playerIndex)
    {
        Interpolation<PlayerStateDTO> buffer;
        if (!m_playerStates.TryGetValue(playerIndex, out buffer))
        {
            buffer = new Interpolation<PlayerStateDTO>();
            m_playerStates[playerIndex] = buffer;
        }
        return buffer;
    }

    // The clock that goes with PlayerStates(playerIndex).
    public RenderClock PlayerClock(int playerIndex)
    {
        int source;
        return m_playerSource.TryGetValue(playerIndex, out source) ? ClockOf(source) : null;
    }

    void OnGameMessage(byte[] data, int sender)
    {
        try
        {
            if (Serializer.TypeOf(data) != MsgType.Packet) return;

            BinaryReader reader = new BinaryReader(new MemoryStream(data));
            reader.ReadByte();

            Peer peer = GetPeer(sender);
            if (!peer.delivery.ProcessSequenceNumber(reader)) return;   // old packet: dropped, never acked
            peer.delivery.ProcessAcks(reader);

            int tick = reader.ReadInt32();
            peer.clock.OnPacket(tick);
            PacketTick = tick;

            switch ((MsgType)reader.ReadByte())
            {
                case MsgType.PlayerState:
                    HandlePlayerState(Serializer.ReadPlayerState(reader), sender, tick);
                    break;
                case MsgType.Replication:
                    m_repClient.ReadPacket(reader);   // the host's level objects or the other PC's cubes
                    break;
                case MsgType.Event:
                    peer.events.ReadPacket(reader, message => HandleEvent(Serializer.DeserializeEvent(message), sender));
                    break;
                case MsgType.KeepAlive:
                    break;
            }
        }
        catch (Exception e)
        {
            // Unreadable messages are dropped, the game goes on.
            Debug.LogWarning("[GameNet] mensaje ilegible: " + e.Message);
        }
    }

    void HandlePlayerState(PlayerStateDTO dto, int sender, int tick)
    {
        // The host does not trust the index inside the packet.
        if (IsHost) dto.playerIndex = (byte)sender;
        if (dto.playerIndex == NetSession.LocalIndex) return;

        m_playerSource[dto.playerIndex] = sender;
        PlayerStates(dto.playerIndex).Add(tick, dto);
    }

    void HandleEvent(GameEventDTO ev, int sender)
    {
        switch (ev.kind)
        {
            case GameEventKind.SceneRequest:
                if (IsHost) RequestScene(ev.text);
                break;
            case GameEventKind.SceneLoad:
                if (!IsHost)
                {
                    m_requestedScene = ev.text;
                    LoadSceneLocal(ev.text);
                }
                break;
            default:
                NetCube.OnEvent(ev, sender);
                break;
        }
    }

    // ---------------------------------------------------------- Scene changes ---
    // Returns true when the caller must not load the scene by itself.
    public bool InterceptSceneLoad(string sceneName)
    {
        if (m_link == null) return false;

        if (m_link.IsHost)
        {
            // Five bones enter the trigger: only the first counts.
            if (sceneName == m_requestedScene) return true;
            m_requestedScene = sceneName;

            GameEventDTO ev = new GameEventDTO();
            ev.kind = GameEventKind.SceneLoad;
            ev.text = sceneName;
            SendEvent(ev);
            return false;
        }

        if (sceneName != m_requestedScene)
        {
            m_requestedScene = sceneName;
            GameEventDTO ev = new GameEventDTO();
            ev.kind = GameEventKind.SceneRequest;
            ev.text = sceneName;
            SendEvent(ev);
        }
        return true;
    }

    void RequestScene(string sceneName)
    {
        if (SceneTransitionManager.Instance != null) SceneTransitionManager.Instance.LoadScene(sceneName);
        else SceneManager.LoadScene(sceneName);
    }

    void LoadSceneLocal(string sceneName)
    {
        if (SceneTransitionManager.Instance != null) SceneTransitionManager.Instance.LoadSceneLocal(sceneName);
        else SceneManager.LoadScene(sceneName);
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (m_link == null) return;
        m_requestedScene = "";
        Linking.Clear();
        ForEachReplication(r => r.Reset());

        // States of the old level: the players start somewhere else now.
        foreach (Interpolation<PlayerStateDTO> buffer in m_playerStates.Values) buffer.Clear();

        if (scene.name == menuSceneName)
        {
            EndSession("");
            return;
        }
        NetWorld.RegisterSceneObjects();
    }

    // ------------------------------------------------------------ End of game ---
    void OnLinkClosed(string reason)
    {
        EndSession(reason);
        SceneManager.LoadScene(menuSceneName);
    }

    void EndSession(string reason)
    {
        if (m_link == null) return;

        NetLink link = m_link;
        m_link = null;
        link.GameMessage -= OnGameMessage;
        link.LinkClosed -= OnLinkClosed;
        link.Shutdown();
        Destroy(link.gameObject);

        NetSession.Reset();
        m_peers.Clear();
        m_playerStates.Clear();

        if (!string.IsNullOrEmpty(reason))
        {
            m_banner = reason;
            m_bannerUntil = Time.unscaledTime + 5f;
            NetSession.LastMessage = reason;
        }
        Destroy(gameObject, 5f);
    }

    // ---------------------------------------------------------------- Overlay ---
    void OnGUI()
    {
        if (m_banner.Length > 0 && Time.unscaledTime < m_bannerUntil) StatusBox.Draw(m_banner);

        // F3: RTT and loss measured by the acks (Lab 8 slide 32), to compare with the simulator (F2)
        if (!m_showStats || m_link == null) return;

        List<string> lines = new List<string>();
        lines.Add((IsHost ? "HOST" : "CLIENT") + "   tick " + m_tick + "   " + Linking.Count + " replicated objects");
        foreach (Peer peer in m_peers.Values)
        {
            lines.Add("peer " + peer.index
                + "   RTT " + (peer.delivery.rtt * 1000f).ToString("0") + " ms"
                + "   loss " + (peer.delivery.Loss * 100f).ToString("0.0") + " %"
                + "   in flight " + peer.delivery.InFlight);
            lines.Add("      events waiting " + peer.events.Unacked
                + "   " + peer.bytesLastSecond + " B/s, " + peer.packetsLastSecond + " pkt/s"
                + "   render " + (peer.clock.Started ? (peer.clock.newestTick - peer.clock.ShownTick).ToString("0.0") + " ticks behind" : "-"));
        }
        DrawStats(lines);
    }

    // The F3 panel (look: NetUiSkin). Static so it can be drawn with sample data too.
    public static void DrawStats(List<string> lines)
    {
        Matrix4x4 oldMatrix = NetUiSkin.Begin();
        float lineHeight = NetUiSkin.Styled ? 32f : 22f;
        float height = (NetUiSkin.Styled ? 130f : 60f) + lines.Count * lineHeight;
        GUILayout.BeginArea(new Rect(20, 20, 960, height), NetUiSkin.Panel);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Network", NetUiSkin.Title);
        GUILayout.FlexibleSpace();
        GUILayout.Label("(F3 hides, F2 simulator)", NetUiSkin.Small);
        GUILayout.EndHorizontal();
        foreach (string line in lines) GUILayout.Label(line, NetUiSkin.Text);
        GUILayout.EndArea();
        NetUiSkin.End(oldMatrix);
    }
}
