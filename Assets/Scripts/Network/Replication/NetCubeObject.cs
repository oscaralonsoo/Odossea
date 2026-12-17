using System.Collections;
using System.IO;
using UnityEngine;

// Replicated mass cube. Each PC owns the cubes it shoots, like its own player: there it is a
// normal physics object. On the other PC it is a kinematic copy, interpolated between the
// owner's states (Lab 9). Prefab type = 0.
public class NetCubeObject : NetObject
{

    public byte owner;                       // player that shot it, gives the colour

    // The bones move, the root (where DropableCube is) stays where the cube was shot. So the
    // position that travels is the centre of the bones, not transform.position.
    const float OwnerIgnoreSeconds = 0.5f;

    DropableCube m_cube;
    Rigidbody2D[] m_bones;
    readonly Interpolation<Vector2> m_states = new Interpolation<Vector2>();
    bool m_looksApplied;
    bool m_goneRequested;

    public bool IsReplica { get; private set; }
    public override bool OwnedHere { get { return !IsReplica; } }

    void Awake()
    {
        m_cube = GetComponentInChildren<DropableCube>(true);
        m_bones = GetComponentsInChildren<Rigidbody2D>(true);
    }

    Vector2 Center()
    {
        if (m_bones == null || m_bones.Length == 0) return m_cube.transform.position;
        Vector2 sum = Vector2.zero;
        foreach (Rigidbody2D rb in m_bones) sum += rb.position;
        return sum / m_bones.Length;
    }

    // ------------------------------------------------------------------ Host ---
    public override void Write(BinaryWriter w)
    {
        Vector2 p = Center();
        w.Write(owner);
        w.Write((byte)m_cube.growNum);
        w.Write(p.x);
        w.Write(p.y);
    }

    // ---------------------------------------------------------------- Client ---
    public override void OnReplicaCreated()
    {
        IsReplica = true;
        foreach (Rigidbody2D rb in GetComponentsInChildren<Rigidbody2D>(true))
            rb.bodyType = RigidbodyType2D.Kinematic;
    }

    public override void Read(BinaryReader r)
    {
        owner = r.ReadByte();
        int grow = r.ReadByte();
        float x = r.ReadSingle();
        float y = r.ReadSingle();

        // The first state places it at once: a new cube does not slide in from (0, 0).
        if (m_states.Count == 0)
        {
            MoveTo(new Vector2(x, y));
            // Our own shot: the host already ignores the shooter for a moment, do the same here
            // or the copy is absorbed the instant it appears on top of us.
            if (owner == NetSession.LocalIndex) StartCoroutine(IgnoreOwner());
        }
        m_states.Add(GameNet.Instance.PacketTick, new Vector2(x, y));

        while (m_cube.growNum < grow) m_cube.Grow(1);
        if (!m_looksApplied) ApplyOwnerLook();
    }

    void Update()
    {
        if (!IsReplica || m_states.Count == 0) return;

        GameNet net = GameNet.Instance;
        RenderClock clock = net != null ? net.PlayerClock(owner) : null;   // the owner's ticks
        if (clock == null || !clock.Started) return;

        Vector2 a, b;
        float t;
        m_states.Sample(clock.ShownTick, out a, out b, out t);
        MoveTo(Vector2.Lerp(a, b, t));
    }

    // Moves every (kinematic) bone by the same amount, so the copy keeps its shape.
    void MoveTo(Vector2 center)
    {
        Vector2 delta = center - Center();
        if (delta.sqrMagnitude < 1e-8f) return;
        foreach (Rigidbody2D rb in m_bones)
        {
            rb.position += delta;
            rb.transform.position += (Vector3)delta;
        }
    }

    IEnumerator IgnoreOwner()
    {
        NetPlayerSync local = NetPlayerSync.Local;
        if (local == null) yield break;

        Collider2D[] mine = GetComponentsInChildren<Collider2D>(true);
        Collider2D[] player = local.Player.GetComponentsInChildren<Collider2D>(true);
        SetIgnore(mine, player, true);
        yield return new WaitForSeconds(OwnerIgnoreSeconds);
        SetIgnore(mine, player, false);
    }

    static void SetIgnore(Collider2D[] a, Collider2D[] b, bool ignore)
    {
        foreach (Collider2D x in a)
            foreach (Collider2D y in b)
                if (x != null && y != null) Physics2D.IgnoreCollision(x, y, ignore);
    }

    // Client absorbed it: hide it at once (the host's Destroy comes one RTT later) and never
    // let it be absorbed twice, which made the player grow on every contact.
    public void HideUntilDestroyed()
    {
        m_cube.collided = true;
        foreach (Collider2D c in GetComponentsInChildren<Collider2D>(true)) c.enabled = false;
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) r.enabled = false;
    }

    void ApplyOwnerLook()
    {
        NetPlayerSync shooter = NetPlayerSync.Find(owner);
        if (shooter == null) return;

        SpriteRenderer from = shooter.Player.GetComponentInChildren<SpriteRenderer>();
        SpriteRenderer to = GetComponentInChildren<SpriteRenderer>();
        if (from != null && to != null) to.material = new Material(from.material);
        m_looksApplied = true;
    }

    // True only the first time, so the host is asked once.
    public bool TryRequestGone()
    {
        if (m_goneRequested) return false;
        m_goneRequested = true;
        return true;
    }
}
