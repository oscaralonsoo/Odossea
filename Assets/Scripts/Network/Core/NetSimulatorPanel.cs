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

    void OnGUI()
    {
        if (!m_visible)
        {
            if (NetSimulator.enabled)
                GUI.Label(new Rect(Screen.width - 330, Screen.height - 24, 320, 22),
                    "SIM " + NetSimulator.latencyMs.ToString("0") + " ms +-" + NetSimulator.jitterMs.ToString("0")
                    + " ms, " + NetSimulator.lossPercent.ToString("0") + " % loss  (F2)");
            return;
        }

        GUILayout.BeginArea(new Rect(Screen.width - 330, 10, 320, 230), GUI.skin.box);
        GUILayout.Label("Network simulator (F2)");
        NetSimulator.enabled = GUILayout.Toggle(NetSimulator.enabled, " Enabled, every packet goes through it");

        GUILayout.Label("Latency (one way): " + NetSimulator.latencyMs.ToString("0") + " ms");
        NetSimulator.latencyMs = Mathf.Round(GUILayout.HorizontalSlider(NetSimulator.latencyMs, 0f, 500f));
        GUILayout.Label("Jitter: +-" + NetSimulator.jitterMs.ToString("0") + " ms");
        NetSimulator.jitterMs = Mathf.Round(GUILayout.HorizontalSlider(NetSimulator.jitterMs, 0f, 200f));
        GUILayout.Label("Loss: " + NetSimulator.lossPercent.ToString("0") + " %");
        NetSimulator.lossPercent = Mathf.Round(GUILayout.HorizontalSlider(NetSimulator.lossPercent, 0f, 50f));

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Class test (100 / 30 / 10 %)"))
        {
            NetSimulator.enabled = true;
            NetSimulator.latencyMs = 100f;
            NetSimulator.jitterMs = 30f;
            NetSimulator.lossPercent = 10f;
        }
        if (GUILayout.Button("Off")) NetSimulator.enabled = false;
        GUILayout.EndHorizontal();

        GUILayout.Label("Sent " + NetSimulator.sent + ", dropped " + NetSimulator.dropped + ", waiting " + NetSimulator.Pending);
        GUILayout.EndArea();
    }
}
