using System.Collections.Generic;
using UnityEngine;

// Weight plate: keeps its door open only while what rests on it weighs at least
// requiredWeight (see MassWeight: size of each player + each loose mass cube). A row of
// lights over the plate shows the weight on it against the weight it needs.
//
// Online: the host measures and opens or closes the door (doors are already replicated by
// NetWorld). The client measures nothing: NetWeightPlateState sends it the weight and the
// state, and the client only draws them.
public class WeightPlate : MonoBehaviour
{
    [SerializeField] DoorBehaviour door;
    [SerializeField] int requiredWeight = 4;
    [Tooltip("Area over the plate where things count, relative to the plate")]
    [SerializeField] Vector2 areaOffset = new Vector2(0f, 1.8f);
    [SerializeField] Vector2 areaSize = new Vector2(3.2f, 3.2f);
    [Tooltip("Seconds under the weight before the door closes again")]
    [SerializeField] float releaseDelay = 0.4f;
    [Tooltip("Off: only the players count, so loose cubes cannot replace one of them")]
    [SerializeField] bool countCubes = true;

    [Header("Looks")]
    [SerializeField] Transform pad;
    [SerializeField] float padTravel = 0.2f;
    [SerializeField] Sprite lightSprite;
    [SerializeField] float lightSize = 0.45f;
    [SerializeField] float lightsHeight = 1.4f;

    static readonly Color Off = new Color(0.263f, 0.322f, 0.443f, 0.85f);    // navy of the menus
    static readonly Color On = new Color(0.478f, 0.631f, 0.945f, 1f);        // blue "2" of the logo
    static readonly Color Done = new Color(0.62f, 0.93f, 0.62f, 1f);

    readonly List<SpriteRenderer> m_lights = new List<SpriteRenderer>();
    Vector3 m_padRest;
    bool m_open;
    float m_belowSince = -1f;
    bool m_replica;

    public int Weight { get; private set; }
    public int RequiredWeight { get { return requiredWeight; } }
    public bool IsOpen { get { return m_open; } }
    public DoorBehaviour Door { get { return door; } }

    void Awake()
    {
        if (pad != null) m_padRest = pad.localPosition;
        BuildLights();
    }

    // ----------------------------------------------------------------- network ---
    public void SetReplica(bool replica) { m_replica = replica; }

    public void ApplyRemote(int weight, bool open)
    {
        Weight = weight;
        m_open = open;
    }

    // ---------------------------------------------------------------- host/local ---
    void FixedUpdate()
    {
        if (m_replica) return;

        Weight = MassWeight.Measure(AreaCenter, areaSize, countCubes);

        if (Weight >= requiredWeight)
        {
            m_belowSince = -1f;
            if (!m_open)
            {
                m_open = true;
                if (door != null) door.SetDoor(true);
                SFXManager.PlaySound(SoundType.SWITCH);
            }
        }
        else if (m_open)
        {
            if (m_belowSince < 0f) m_belowSince = Time.time;
            else if (Time.time - m_belowSince >= releaseDelay)
            {
                m_open = false;
                m_belowSince = -1f;
                if (door != null) door.SetDoor(false);
            }
        }
    }

    Vector2 AreaCenter { get { return (Vector2)transform.position + areaOffset; } }

    // ------------------------------------------------------------------- looks ---
    void Update()
    {
        float fill = requiredWeight > 0 ? Mathf.Clamp01((float)Weight / requiredWeight) : 1f;
        if (pad != null)
            pad.localPosition = Vector3.Lerp(pad.localPosition, m_padRest + Vector3.down * padTravel * fill, Time.deltaTime * 10f);

        for (int i = 0; i < m_lights.Count; i++)
            m_lights[i].color = m_open ? Done : (i < Weight ? On : Off);
    }

    void BuildLights()
    {
        if (lightSprite == null || requiredWeight <= 0) return;

        Transform row = new GameObject("Lights").transform;
        row.SetParent(transform, false);
        row.localPosition = Vector3.zero;
        float gap = lightSize * 1.35f;
        float start = -(requiredWeight - 1) * gap * 0.5f;
        Vector3 lossy = transform.lossyScale;

        for (int i = 0; i < requiredWeight; i++)
        {
            GameObject go = new GameObject("Light" + i);
            go.transform.SetParent(row, false);
            // Sizes are in world units whatever the scale of the plate.
            go.transform.position = transform.position + new Vector3(start + i * gap, lightsHeight, 0f);
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = lightSprite;
            Vector2 spriteSize = lightSprite.bounds.size;
            go.transform.localScale = new Vector3(lightSize / (spriteSize.x * lossy.x), lightSize / (spriteSize.y * lossy.y), 1f);
            sr.sortingOrder = 5;
            sr.color = Off;
            m_lights.Add(sr);
        }
    }

    void OnDrawGizmosSelected()
    {
        MassWeight.DrawGizmo(AreaCenter, areaSize, Color.cyan);
    }
}
