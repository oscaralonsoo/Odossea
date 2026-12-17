using UnityEngine;
using UnityEngine.InputSystem;

// Created by itself when the game starts, lives in every scene. Flushes the simulator queue
// every frame and draws its sliders with F2.
public class NetSimulatorPanel : MonoBehaviour
{
    bool m_visible;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateOnStartup()
    {
        GameObject go = new GameObject("NetSimulator");
        DontDestroyOnLoad(go);
        go.AddComponent<NetSimulatorPanel>();
    }

    void Update()
    {
        NetSimulator.Flush();

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.f2Key.wasPressedThisFrame) m_visible = !m_visible;
    }

    // Look: NetUiSkin (same art as the menus, scaled to the screen). Logic unchanged.
    void OnGUI()
    {
        Matrix4x4 oldMatrix = NetUiSkin.Begin();
        DrawPanel();
        NetUiSkin.End(oldMatrix);
    }

    void DrawPanel()
    {
        float w = NetUiSkin.Width, h = NetUiSkin.Height;
        if (!m_visible)
        {
            if (NetSimulator.enabled)
                GUI.Label(new Rect(w - 580, h - 66, 560, 46),
                    "SIM " + NetSimulator.latencyMs.ToString("0") + " ms +-" + NetSimulator.jitterMs.ToString("0")
                    + " ms, " + NetSimulator.lossPercent.ToString("0") + " % loss  (F2)", NetUiSkin.Pill);
            return;
        }

        GUILayout.BeginArea(new Rect(w - 580, 20, 560, 510), NetUiSkin.Panel);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Network simulator", NetUiSkin.Title);
        GUILayout.FlexibleSpace();
        GUILayout.Label("(F2)", NetUiSkin.Small);
        GUILayout.EndHorizontal();
        NetSimulator.enabled = GUILayout.Toggle(NetSimulator.enabled, "Enabled, every packet goes through it", NetUiSkin.Toggle);

        GUILayout.Label("Latency (one way): " + NetSimulator.latencyMs.ToString("0") + " ms", NetUiSkin.Text);
        NetSimulator.latencyMs = Mathf.Round(GUILayout.HorizontalSlider(NetSimulator.latencyMs, 0f, 500f, NetUiSkin.Track, NetUiSkin.Thumb));
        GUILayout.Label("Jitter: +-" + NetSimulator.jitterMs.ToString("0") + " ms", NetUiSkin.Text);
        NetSimulator.jitterMs = Mathf.Round(GUILayout.HorizontalSlider(NetSimulator.jitterMs, 0f, 200f, NetUiSkin.Track, NetUiSkin.Thumb));
        GUILayout.Label("Loss: " + NetSimulator.lossPercent.ToString("0") + " %", NetUiSkin.Text);
        NetSimulator.lossPercent = Mathf.Round(GUILayout.HorizontalSlider(NetSimulator.lossPercent, 0f, 50f, NetUiSkin.Track, NetUiSkin.Thumb));

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Class test (100 / 30 / 10 %)", NetUiSkin.Button))
        {
            NetSimulator.enabled = true;
            NetSimulator.latencyMs = 100f;
            NetSimulator.jitterMs = 30f;
            NetSimulator.lossPercent = 10f;
        }
        if (GUILayout.Button("Off", NetUiSkin.Button, GUILayout.Width(120f))) NetSimulator.enabled = false;
        GUILayout.EndHorizontal();

        GUILayout.Label("Sent " + NetSimulator.sent + ", dropped " + NetSimulator.dropped + ", waiting " + NetSimulator.Pending, NetUiSkin.Small);
        GUILayout.EndArea();
    }
}
