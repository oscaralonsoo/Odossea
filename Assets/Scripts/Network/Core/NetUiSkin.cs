using UnityEngine;

// Look of the IMGUI network UI (F2 simulator, F3 overlay, status box): the same art as the
// game's menus. It only changes how they look, never what they do. If Resources/NetUiSkin is
// missing or incomplete, the IMGUI defaults are used, so the panels always work.
//
// Everything is laid out for a 1080 px high screen and scaled with GUI.matrix.
public static class NetUiSkin
{
    const float RefHeight = 1080f;
    static readonly Color Navy = new Color(0.263f, 0.322f, 0.443f, 1f);

    static bool s_loaded;
    public static bool forceDefault;    // true: always the IMGUI defaults (to compare before/after)
    public static bool Styled { get; private set; }
    public static GUIStyle Panel, Title, Text, Small, Button, Toggle, Track, Thumb, Pill;

    public static float Scale { get { return Mathf.Max(0.5f, Screen.height / RefHeight); } }
    public static float Width { get { return Screen.width / Scale; } }     // in layout units
    public static float Height { get { return Screen.height / Scale; } }

    // At the start of OnGUI. Give the result back to End().
    public static Matrix4x4 Begin()
    {
        Load();
        Matrix4x4 old = GUI.matrix;
        float s = Scale;
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        return old;
    }

    public static void End(Matrix4x4 old) { GUI.matrix = old; }

    // GUI.skin only exists inside OnGUI, so this runs from Begin().
    static void Load()
    {
        if (s_loaded) return;
        s_loaded = true;

        // Defaults first: this is what is used if the skin cannot be loaded.
        Panel = new GUIStyle(GUI.skin.box) { wordWrap = true, alignment = TextAnchor.UpperLeft, fontSize = 16 };
        Panel.normal.textColor = Color.white;
        Title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        Text = new GUIStyle(GUI.skin.label);
        Small = new GUIStyle(GUI.skin.label);
        Button = new GUIStyle(GUI.skin.button);
        Toggle = new GUIStyle(GUI.skin.toggle);
        Track = new GUIStyle(GUI.skin.horizontalSlider);
        Thumb = new GUIStyle(GUI.skin.horizontalSliderThumb);
        Pill = new GUIStyle(GUI.skin.label);

        NetUiSkinData d = null;
        try { d = Resources.Load<NetUiSkinData>("NetUiSkin"); }
        catch (System.Exception) { d = null; }
        if (forceDefault || d == null || d.titleFont == null || d.textFont == null || d.panel == null
            || d.button == null || d.track == null || d.thumb == null) return;

        Panel = new GUIStyle();
        SetBackground(Panel, d.panel, d.panel);
        Panel.border = new RectOffset(36, 36, 36, 36);
        Panel.padding = new RectOffset(34, 34, 26, 26);
        Panel.font = d.textFont;
        Panel.fontSize = 24;
        Panel.fontStyle = FontStyle.Bold;
        Panel.wordWrap = true;
        Panel.alignment = TextAnchor.UpperLeft;
        SetTextColor(Panel, Navy, Navy);

        Title = new GUIStyle();
        Title.font = d.titleFont;
        Title.fontSize = 44;
        Title.alignment = TextAnchor.MiddleLeft;
        Title.margin = new RectOffset(4, 4, 0, 8);
        SetTextColor(Title, Navy, Navy);

        Text = new GUIStyle();
        Text.font = d.textFont;
        Text.fontSize = 22;
        Text.fontStyle = FontStyle.Bold;
        Text.margin = new RectOffset(4, 4, 4, 2);
        SetTextColor(Text, Navy, Navy);

        Small = new GUIStyle(Text);
        Small.fontSize = 19;
        SetTextColor(Small, new Color(Navy.r, Navy.g, Navy.b, 0.8f), new Color(Navy.r, Navy.g, Navy.b, 0.8f));

        Button = new GUIStyle();
        SetBackground(Button, d.button, d.button);
        Button.border = new RectOffset(28, 28, 18, 18);
        Button.padding = new RectOffset(18, 18, 6, 8);
        Button.margin = new RectOffset(4, 4, 10, 4);
        Button.fixedHeight = 60f;
        Button.font = d.textFont;
        Button.fontSize = 22;
        Button.fontStyle = FontStyle.Bold;
        Button.alignment = TextAnchor.MiddleCenter;
        SetTextColor(Button, Color.white, Color.white);
        Button.active.textColor = new Color(0.85f, 0.9f, 1f, 1f);

        // On/off as a pill: white bar when off, blue button when on.
        Toggle = new GUIStyle(Button);
        Toggle.normal.background = Toggle.hover.background = Toggle.active.background = d.track;
        Toggle.normal.textColor = Toggle.hover.textColor = Toggle.active.textColor = Navy;
        Toggle.font = d.textFont;
        Toggle.fontSize = 21;
        Toggle.fontStyle = FontStyle.Bold;
        Toggle.fixedHeight = 54f;

        Track = new GUIStyle();
        SetBackground(Track, d.track, d.track);
        Track.border = new RectOffset(18, 18, 0, 0);
        Track.fixedHeight = 34f;
        Track.margin = new RectOffset(4, 4, 4, 12);

        Thumb = new GUIStyle();
        SetBackground(Thumb, d.thumb, d.thumb);
        Thumb.fixedWidth = 34f;
        Thumb.fixedHeight = 34f;

        Pill = new GUIStyle();
        SetBackground(Pill, d.track, d.track);
        Pill.border = new RectOffset(18, 18, 17, 17);
        Pill.padding = new RectOffset(18, 18, 6, 6);
        Pill.font = d.textFont;
        Pill.fontSize = 20;
        Pill.fontStyle = FontStyle.Bold;
        Pill.alignment = TextAnchor.MiddleCenter;
        SetTextColor(Pill, Navy, Navy);

        Styled = true;
    }

    static void SetBackground(GUIStyle s, Texture2D off, Texture2D on)
    {
        s.normal.background = s.hover.background = s.active.background = s.focused.background = off;
        s.onNormal.background = s.onHover.background = s.onActive.background = s.onFocused.background = on;
    }

    static void SetTextColor(GUIStyle s, Color off, Color on)
    {
        s.normal.textColor = s.hover.textColor = s.active.textColor = s.focused.textColor = off;
        s.onNormal.textColor = s.onHover.textColor = s.onActive.textColor = s.onFocused.textColor = on;
    }
}
