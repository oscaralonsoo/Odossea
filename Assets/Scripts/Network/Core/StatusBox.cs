using UnityEngine;

// A text box at the top of the screen for status and error messages when a scene has no
// TextMeshPro assigned for them. It has no buttons and needs nothing in the scene.
public static class StatusBox
{
    // Look: NetUiSkin.Panel (the options menu panel, or a plain box if the skin is missing).
    public static void Draw(string text)
    {
        if (string.IsNullOrEmpty(text)) return;

        Matrix4x4 oldMatrix = NetUiSkin.Begin();
        GUI.Box(new Rect(20, 20, NetUiSkin.Width - 40, 120), text, NetUiSkin.Panel);
        NetUiSkin.End(oldMatrix);
    }
}
