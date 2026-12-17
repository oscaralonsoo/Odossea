using System.IO;
using UnityEngine;

// Online state of a WeightPlate: the host sends the weight on it and whether it is open, the
// client shows them (it never measures). Added by NetWorld. Like every scene object it
// writes 12 bytes (NetObject.BasePayloadSize): weight, open, unused.
// It is sent when it changes and once per second anyway, so a lost packet only delays it.
public class NetWeightPlateState : NetObject
{
    const float KeepAliveSeconds = 1f;

    WeightPlate m_plate;
    bool m_isHost;
    int m_lastWeight = -1;
    bool m_lastOpen;
    float m_lastSentTime = -10f;

    public static NetWeightPlateState Attach(WeightPlate plate)
    {
        GameNet net = GameNet.Instance;
        if (net == null) return null;

        NetWeightPlateState state = plate.gameObject.AddComponent<NetWeightPlateState>();
        state.type = SceneObject;
        state.m_plate = plate;
        state.m_isHost = net.IsHost;
        if (!state.m_isHost) plate.SetReplica(true);

        net.RegisterWithId(state, NetWorldObject.ComputeId(plate.transform));
        return state;
    }

    // ------------------------------------------------------------------ Host ---
    public override bool ShouldSend()
    {
        bool changed = m_plate.Weight != m_lastWeight || m_plate.IsOpen != m_lastOpen;
        bool keepAlive = Time.unscaledTime - m_lastSentTime > KeepAliveSeconds;
        if (!changed && !keepAlive) return false;

        m_lastWeight = m_plate.Weight;
        m_lastOpen = m_plate.IsOpen;
        m_lastSentTime = Time.unscaledTime;
        return true;
    }

    public override void Write(BinaryWriter w)
    {
        w.Write((float)m_plate.Weight);
        w.Write(m_plate.IsOpen ? 1f : 0f);
        w.Write(0f);
    }

    // ---------------------------------------------------------------- Client ---
    public override void Read(BinaryReader r)
    {
        int weight = Mathf.RoundToInt(r.ReadSingle());
        bool open = r.ReadSingle() > 0.5f;
        r.ReadSingle();
        if (m_plate != null) m_plate.ApplyRemote(weight, open);
    }
}
