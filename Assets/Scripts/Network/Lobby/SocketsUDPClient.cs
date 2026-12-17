using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// The client: join screen, waiting room and chat in one scene, and, once the host starts the
// game, the other end of every game message.
//
// UDP does not guarantee anything, so the JOIN is repeated until the host answers, and a PING
// goes out every second so the host knows we are still here.
public class SocketsUDPClient : NetLink
{
    public TMP_InputField inputName;
    public TMP_InputField inputIP;
    public TMP_InputField inputChat;
    public TextMeshProUGUI playersListText;
    public TextMeshProUGUI chatHistoryText;
    public int port = 9050;

    [Header("Paneles")]
    public GameObject joinPanel;                     // name + IP + Join button
    public GameObject roomPanel;                     // players + chat + Leave button

    [Header("Partida")]
    public TextMeshProUGUI statusText;               // status and error messages
    public ScrollRect chatScroll;                    // optional: the chat scrolls down by itself
    public string gameSceneName = "Level0";
    public string joinSceneName = "S_JoinGame_UDP";
    public string menuSceneName = "MainMenu";

    // Long on purpose: the host cannot send while it loads a scene (its main thread is busy).
    const int HostTimeoutMs = 10000;

    readonly ConcurrentQueue<NetPacket> m_inbox = new ConcurrentQueue<NetPacket>();
    readonly Dictionary<string, int> m_pings = new Dictionary<string, int>();
    Socket m_socket;
    EndPoint m_serverEndPoint;
    volatile bool m_running;
    volatile bool m_confirmed;          // the host already answered us
    volatile bool m_lost;               // the receive thread died without us asking
    bool m_gameStarted;
    int m_localIndex;
    string m_playerName = "";
    string[] m_names = new string[0];
    int m_maxPlayers;
    long m_lastJoinMs;
    int m_joinAttempts;
    long m_lastHeardMs;
    long m_lastPingMs;
    string m_searchCode;                // room code we are looking for, null once found (or with an IP)
    long m_searchStartMs;
    long m_lastFindMs;
    List<IPEndPoint> m_searchTargets;
    const int SearchSeconds = 6;
    bool m_hostHeartbeat;               // the host sends SPING: from then on we watch for its silence
    bool m_historyReceived;             // the chat from before we joined already arrived (HISTORY)
    string m_status = "";

    // ---------------------------------------------------------------- NetLink ---
    public override bool IsHost { get { return false; } }
    public override int LocalIndex { get { return m_localIndex; } }

    static readonly int[] s_hostOnly = { 0 };
    public override IList<int> Peers { get { return s_hostOnly; } }

    public override void SendGameTo(int peer, byte[] data) { SendRaw(data); }

    public override void Shutdown()
    {
        if (!m_running) return;
        SendLeaveNow();
        m_running = false;
        CloseConnection();
    }

    // -------------------------------------------------------------- Life cycle ---
    void Start()
    {
        Application.runInBackground = true;
        ShowRoom(false);

        if (!string.IsNullOrEmpty(NetSession.LastMessage))
        {
            SetStatus(NetSession.LastMessage);
            NetSession.LastMessage = "";
        }
    }

    void ShowRoom(bool inRoom)
    {
        if (joinPanel != null) joinPanel.SetActive(!inRoom);
        if (roomPanel != null) roomPanel.SetActive(inRoom);
    }

    // Button "Unirse". The field takes the room code the host shows (K7P2QX). An IP still works,
    // in case the network blocks the broadcast that finds the room.
    public void ConnectToServer()
    {
        if (m_running) return;

        string entered = inputIP != null ? inputIP.text.Trim() : "";
        string rawName = inputName != null ? inputName.text.Trim() : "";

        if (entered.Length == 0 || rawName.Length == 0)
        {
            SetStatus("Escribe tu nombre y el codigo de la sala");
            return;
        }

        if (entered.ToLower() == "localhost") entered = "127.0.0.1";

        IPAddress address = null;
        string code = null;
        if (!IPAddress.TryParse(entered, out address))
        {
            address = null;
            code = RoomCode.Normalize(entered);
            if (code == null)
            {
                SetStatus("El codigo '" + entered + "' no es valido: son " + RoomCode.Length + " letras y numeros, como K7P2QX");
                return;
            }
        }

        try
        {
            m_socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            // On Windows a UDP socket must be bound BEFORE it receives. Without this the receive
            // thread dies at once and the host removes us by timeout.
            m_socket.Bind(new IPEndPoint(IPAddress.Any, 0));
            m_socket.EnableBroadcast = true;       // to look for the room code on the whole network
            NetUtil.DisableUdpConnReset(m_socket);
            m_serverEndPoint = address != null ? new IPEndPoint(address, port) : null;
        }
        catch (Exception e)
        {
            SetStatus("No se pudo crear el socket: " + e.Message);
            return;
        }

        m_playerName = NetUtil.CleanName(rawName, 16);
        m_confirmed = false;
        m_historyReceived = false;
        m_lost = false;
        m_joinAttempts = 0;
        m_lastJoinMs = -1000;           // the first JOIN goes out in the next Update
        m_hostHeartbeat = false;
        m_lastHeardMs = NetUtil.NowMs;
        m_searchCode = code;
        m_searchStartMs = NetUtil.NowMs;
        m_lastFindMs = -1000;
        m_searchTargets = code != null ? RoomCode.SearchTargets(port) : null;
        m_running = true;
        SetStatus(code != null ? "Buscando la sala " + RoomCode.Readable(code) + " en tu red..." : "Conectando a " + entered + ":" + port + " ...");

        Socket socket = m_socket;
        NetUtil.StartThread(delegate { ReceiveLoop(socket); });
    }

    // Until a host answers FOUND, ask the whole network twice per second, for SearchSeconds.
    void SearchRoom()
    {
        long now = NetUtil.NowMs;
        if (now - m_searchStartMs > SearchSeconds * 1000)
        {
            Disconnected("No hay ninguna sala con el codigo " + RoomCode.Readable(m_searchCode) + " en tu red. Revisa el codigo, que esteis en la misma red y el firewall (UDP " + port + ")", false);
            return;
        }
        if (now - m_lastFindMs < 500) return;

        m_lastFindMs = now;
        byte[] find = Serializer.Text("FIND:" + m_searchCode);
        foreach (IPEndPoint target in m_searchTargets) NetSimulator.Send(m_socket, find, target);
    }

    void ReceiveLoop(Socket socket)
    {
        byte[] buffer = new byte[NetUtil.MaxPacketSize];

        while (m_running)
        {
            EndPoint from = new IPEndPoint(IPAddress.Any, 0);
            int received;
            try { received = socket.ReceiveFrom(buffer, ref from); }
            catch (ObjectDisposedException) { return; }
            catch (SocketException e)
            {
                if (!m_running) return;
                if (e.SocketErrorCode == SocketError.ConnectionReset) continue;
                m_lost = true;
                return;
            }
            catch (Exception)
            {
                if (m_running) m_lost = true;     // the thread must not die in silence
                return;
            }

            if (received <= 0) continue;

            byte[] data = new byte[received];
            Array.Copy(buffer, data, received);
            m_inbox.Enqueue(new NetPacket { from = from, data = data, ms = NetUtil.NowMs });
        }
    }


    void Update()
    {
        NetPacket packet;
        int guard = 0;
        while (guard++ < 2000 && m_inbox.TryDequeue(out packet))
        {
            if (m_running) HandlePacket(packet);
        }

        if (!m_running) return;

        if (m_lost)
        {
            m_lost = false;
            Disconnected("Se ha perdido la conexion con el servidor", false);
            return;
        }

        if (m_hostHeartbeat && NetUtil.NowMs - m_lastHeardMs > HostTimeoutMs)
        {
            Disconnected("El servidor ha dejado de responder", false);
            return;
        }

        if (m_searchCode != null) SearchRoom();
        else if (!m_confirmed) RetryJoin();
        else if (NetUtil.NowMs - m_lastPingMs >= 1000)
        {
            // Once per second, so the host knows we are still here. In Update and not in its own
            // thread (as before): one thread less, and it goes through the simulator like the rest.
            m_lastPingMs = NetUtil.NowMs;
            SendText("PING:");
            // The host sends HISTORY when we join; if that datagram was lost, ask again.
            if (!m_historyReceived) SendText("GETHISTORY:");
        }
    }

    void RetryJoin()
    {
        long now = NetUtil.NowMs;
        if (now - m_lastJoinMs < 1000) return;

        if (m_joinAttempts >= 5)
        {
            Disconnected("El servidor no responde. Revisa la IP, el firewall (UDP " + port + ") y que ambos esteis en la misma red", false);
            return;
        }

        m_joinAttempts++;
        m_lastJoinMs = now;
        SendText("JOIN:" + m_playerName);
    }

    // ------------------------------------------------------------ Receiving ---
    void HandlePacket(NetPacket packet)
    {
        if (packet.data.Length == 0) return;

        // Still looking for the room: only the host with our code matters, and its address is
        // where the JOIN goes from now on.
        if (m_searchCode != null)
        {
            string answer = null;
            try { if (Serializer.TypeOf(packet.data) == MsgType.Text) answer = Serializer.ReadText(packet.data); }
            catch (Exception) { }
            if (answer != "FOUND:" + m_searchCode) return;

            m_serverEndPoint = packet.from;
            m_searchCode = null;
            m_lastJoinMs = -1000;
            SetStatus("Sala encontrada. Conectando...");
            return;
        }

        // Only the host talks to us. The FIND goes to several addresses, so the host answers
        // FOUND several times: before, the second FOUND counted as "the host answered the JOIN",
        // the JOIN was never sent and the host kicked our first PING. It looked like a ban.
        if (m_serverEndPoint == null || !m_serverEndPoint.Equals(packet.from)) return;
        if (IsText(packet.data, "FOUND:")) return;

        // The timestamp is the one of the network thread: a long frame (loading a scene)
        // does not look like "the host stopped talking".
        m_lastHeardMs = packet.ms;

        if (!m_confirmed)
        {
            m_confirmed = true;
            SetStatus("Conectado");
            ShowRoom(true);
        }

        if (Serializer.TypeOf(packet.data) != MsgType.Text)
        {
            if (m_gameStarted) RaiseGameMessage(packet.data, 0);
            return;
        }

        string text;
        try { text = Serializer.ReadText(packet.data); }
        catch (Exception) { return; }

        HandleText(text);
    }

    void HandleText(string text)
    {
        if (text.StartsWith("PLAYERS:"))
        {
            m_names = ParseList(text.Substring(8));
            RefreshPlayers();
        }
        else if (text.StartsWith("PINGS:"))
        {
            foreach (string entry in text.Substring(6).Split(','))
            {
                int eq = entry.LastIndexOf('=');
                int value;
                if (eq > 0 && int.TryParse(entry.Substring(eq + 1), out value))
                    m_pings[entry.Substring(0, eq).Trim()] = value;
            }
            RefreshPlayers();
        }
        else if (text.StartsWith("MAX:"))
        {
            int max;
            if (int.TryParse(text.Substring(4), out max)) m_maxPlayers = max;
            RefreshPlayers();
        }
        else if (text.StartsWith("CHAT:"))
        {
            AddChat(text.Substring(5));
        }
        else if (text.StartsWith("HISTORY:"))
        {
            // Only the first one counts (the host may answer several GETHISTORY).
            if (!m_historyReceived)
            {
                m_historyReceived = true;
                AddHistory(text.Substring(8));
            }
        }
        else if (text.StartsWith("SPING:"))
        {
            m_hostHeartbeat = true;
            SendText("SPONG:" + text.Substring(6));
        }
        else if (text.StartsWith("START:"))
        {
            int index;
            if (int.TryParse(text.Substring(6), out index)) OnStart(index);
        }
        else if (text.StartsWith("KICK:"))
        {
            Disconnected("Has sido expulsado de la sala", false);
        }
        else if (text.StartsWith("CLOSED:"))
        {
            Disconnected("El host ha cerrado la sala", false);
        }
        else if (text.StartsWith("FULL:"))
        {
            Disconnected("La sala esta llena o la partida ya ha empezado", false);
        }
    }

    // ------------------------------------------------------------ Start game ---
    void OnStart(int index)
    {
        SendText("READY:");                 // always: the host repeats START until it hears this
        if (m_gameStarted) return;

        if (!Application.CanStreamedLevelBeLoaded(gameSceneName))
        {
            SetStatus("El host ha iniciado la partida pero la escena '" + gameSceneName + "' no esta en Build Settings");
            return;
        }

        m_gameStarted = true;
        m_localIndex = index;

        NetSession.IsOnline = true;
        NetSession.IsHost = false;
        NetSession.LocalIndex = index;
        NetSession.LocalName = m_playerName;
        NetSession.PlayerNames = m_names;

        DontDestroyOnLoad(gameObject);      // the socket stays open in the game scene
        GameNet.Create(this);
        SceneManager.LoadScene(gameSceneName);
    }

    // --------------------------------------------------------------- Leaving ---
    // Button "Salir" of the room panel.
    public void LeaveRoom() { Disconnected(null, true); }

    // Button "Volver" of the join panel: back to the main menu.
    public void BackToMenu()
    {
        Shutdown();
        NetSession.Reset();
        SceneManager.LoadScene(menuSceneName);
    }

    void Disconnected(string message, bool sendLeave)
    {
        if (!m_running) return;
        if (sendLeave) SendLeaveNow();

        m_running = false;
        CloseConnection();

        m_names = new string[0];
        m_pings.Clear();
        m_maxPlayers = 0;
        m_hostHeartbeat = false;

        // In a game GameNet shows the message and takes us to the menu.
        if (m_gameStarted)
        {
            RaiseLinkClosed(message ?? "Has salido de la partida");
            return;
        }

        NetSession.LastMessage = message ?? "";
        if (playersListText != null) playersListText.text = "";
        // On joining again the host sends the whole chat (HISTORY): keeping this one would repeat it.
        if (chatHistoryText != null) chatHistoryText.text = "";
        ShowRoom(false);

        if (SceneManager.GetActiveScene().name != joinSceneName && Application.CanStreamedLevelBeLoaded(joinSceneName))
        {
            SceneManager.LoadScene(joinSceneName);
            Destroy(gameObject);
            return;
        }
        SetStatus(string.IsNullOrEmpty(message) ? "Has salido de la sala" : message);
    }

    void CloseConnection()
    {
        NetUtil.CloseSocket(m_socket);
        m_socket = null;
    }

    void OnDestroy()
    {
        m_running = false;
        CloseConnection();
    }

    void OnApplicationQuit()
    {
        if (m_running) SendLeaveNow();
        m_running = false;
        CloseConnection();
    }

    // --------------------------------------------------------------- Sending ---
    // Every datagram goes through the simulator (F2).
    void SendRaw(byte[] data)
    {
        NetSimulator.Send(m_socket, data, m_serverEndPoint);
    }

    // Not through the simulator: the socket closes right after this.
    void SendLeaveNow()
    {
        NetSimulator.SendNow(m_socket, Serializer.Text("LEAVE:"), m_serverEndPoint);
    }

    void SendText(string text) { SendRaw(Serializer.Text(text)); }

    // Button "Enviar".
    public void SendChatMessage()
    {
        if (inputChat == null || string.IsNullOrEmpty(inputChat.text)) return;

        string text = inputChat.text.Trim();
        inputChat.text = "";
        if (text.Length == 0) return;
        SendText("CHAT:" + text);
    }

    // -------------------------------------------------------------------- UI ---
    static bool IsText(byte[] data, string prefix)
    {
        try { return Serializer.TypeOf(data) == MsgType.Text && Serializer.ReadText(data).StartsWith(prefix); }
        catch (Exception) { return false; }
    }

    static string[] ParseList(string s)
    {
        if (s.Trim().Length == 0) return new string[0];
        string[] parts = s.Split(',');
        for (int i = 0; i < parts.Length; i++) parts[i] = parts[i].Trim();
        return parts;
    }

    // The chat from before we joined goes ABOVE what we already show: a CHAT line can arrive
    // before the HISTORY. The host's snapshot ends just before our "se ha unido", so no line
    // shows up twice.
    void AddHistory(string block)
    {
        if (chatHistoryText == null || block.Length == 0) return;
        string earlier = "\n" + block.Replace("\r", "");
        chatHistoryText.text = earlier + chatHistoryText.text;
        if (chatScroll != null)
        {
            Canvas.ForceUpdateCanvases();
            chatScroll.verticalNormalizedPosition = 0f;
        }
    }

    void AddChat(string line)
    {
        if (chatHistoryText == null) return;
        chatHistoryText.text += "\n" + line;
        if (chatScroll != null)
        {
            Canvas.ForceUpdateCanvases();
            chatScroll.verticalNormalizedPosition = 0f;
        }
    }

    void RefreshPlayers()
    {
        if (playersListText == null) return;

        StringBuilder sb = new StringBuilder("<size=115%>Jugadores");
        if (m_maxPlayers > 0) sb.Append(' ').Append(m_names.Length).Append('/').Append(m_maxPlayers);
        sb.Append("</size>");

        foreach (string name in m_names)
        {
            sb.Append('\n').Append(name);
            int ping;
            if (m_pings.TryGetValue(name, out ping) && ping >= 0) sb.Append(" - ").Append(ping).Append(" ms");
        }
        playersListText.text = sb.ToString();
    }

    void SetStatus(string text)
    {
        m_status = text;
        if (statusText != null) statusText.text = text;
        Debug.Log(text);
    }

    void OnGUI()
    {
        if (statusText == null && !m_gameStarted) StatusBox.Draw(m_status);
    }
}
