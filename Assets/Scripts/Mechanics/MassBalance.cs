using UnityEngine;

// Mass balance: two platforms hanging from a pulley. The side with more weight on it goes
// down and the other one goes up the same distance (see MassWeight for what weighs). The
// platforms are kinematic and move towards a target height at a fixed speed, so the balance
// is stable and carries whoever stands on it.
//
// Online: the host measures and moves both platforms. NetWorld registers each platform as a
// NetWorldObject (like the moving platforms), so this component is disabled on the client,
// which only draws the platforms interpolated between the host's states.
public class MassBalance : MonoBehaviour
{
    [SerializeField] Rigidbody2D leftPlatform;
    [SerializeField] Rigidbody2D rightPlatform;
    [Tooltip("How far a side goes down for each point of weight more than the other side")]
    [SerializeField] float unitsPerWeight = 1f;
    [SerializeField] float maxTravel = 4f;
    [SerializeField] float speed = 2.5f;
    [Tooltip("Height of the area over each platform where things count")]
    [SerializeField] float areaHeight = 3f;

    Vector2 m_leftRest;
    Vector2 m_rightRest;
    float m_offset;                     // > 0: left side down, right side up

    public Rigidbody2D LeftPlatform { get { return leftPlatform; } }
    public Rigidbody2D RightPlatform { get { return rightPlatform; } }
    public int LeftWeight { get; private set; }
    public int RightWeight { get; private set; }
    public float MaxTravel { get { return maxTravel; } }

    void Awake()
    {
        m_leftRest = leftPlatform.position;
        m_rightRest = rightPlatform.position;
    }

    void FixedUpdate()
    {
        LeftWeight = Measure(leftPlatform);
        RightWeight = Measure(rightPlatform);

        float target = Mathf.Clamp((LeftWeight - RightWeight) * unitsPerWeight, -maxTravel, maxTravel);
        m_offset = Mathf.MoveTowards(m_offset, target, speed * Time.fixedDeltaTime);

        leftPlatform.MovePosition(m_leftRest + Vector2.down * m_offset);
        rightPlatform.MovePosition(m_rightRest + Vector2.up * m_offset);
    }

    Vector2 AreaCenter(Rigidbody2D platform, out Vector2 size)
    {
        Bounds b = platform.GetComponent<Collider2D>().bounds;
        size = new Vector2(b.size.x * 0.95f, areaHeight);
        return new Vector2(b.center.x, b.max.y + areaHeight * 0.5f);
    }

    int Measure(Rigidbody2D platform)
    {
        Vector2 size;
        Vector2 center = AreaCenter(platform, out size);
        return MassWeight.Measure(center, size);
    }

    void OnDrawGizmosSelected()
    {
        if (leftPlatform == null || rightPlatform == null) return;
        Vector2 size;
        MassWeight.DrawGizmo(AreaCenter(leftPlatform, out size), size, Color.cyan);
        MassWeight.DrawGizmo(AreaCenter(rightPlatform, out size), size, Color.cyan);
    }
}
