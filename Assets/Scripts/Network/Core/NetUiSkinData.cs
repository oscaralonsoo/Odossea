using UnityEngine;

// The art of the IMGUI network panels (see NetUiSkin). The asset is Resources/NetUiSkin.
[CreateAssetMenu(menuName = "Odossea/Net UI Skin")]
public class NetUiSkinData : ScriptableObject
{
    public Font titleFont;      // Hydrogen Whiskey, like the menus
    public Font textFont;       // plain font for the numbers (the game font draws 7 like "?")
    public Texture2D panel;     // fondo.audio (options menu panel)
    public Texture2D button;    // boto.audio
    public Texture2D track;     // Barra.volum (slider bar)
    public Texture2D thumb;     // B.Volumen (slider knob)
}
