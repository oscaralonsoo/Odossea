using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Goes on the Player1 and Player2 prefabs. Online, each PC controls ONE of them (its own) and
// shows the other one as a copy that follows the network.
//
//   local player   plays with its own physics, so it reacts at once to the keys: no round trip.
//                  GameNet sends its STATE (where each of its bones is) once per tick.
//   remote player  is a copy: its bones become kinematic (they ignore forces) and are drawn
//                  where they were at the sender's ShownTick, interpolated between the two states
//                  around it (Lab 9 entity interpolation). They still touch things, so the copy
//                  presses switches, pushes the local player and is seen by the camera.
//
// Why state and not input: the player is a soft body made of joints and forces, so the physics
// of two PCs fed with the same input would drift apart. Sending where the bones are cannot drift.
// The report explains why this replaces prediction and reconciliation for the own player.
[RequireComponent(typeof(PlayerController))]
public class NetPlayerSync : MonoBehaviour
{
    static readonly List<NetPlayerSync> s_all = new List<NetPlayerSync>();

    [Tooltip("0 = Player1 (the host plays it), 1 = Player2 (the client plays it)")]
    [SerializeField] int playerIndex;
    [Tooltip("Farther than this the copy jumps instead of sliding (respawn, teleport)")]
    [SerializeField] float teleportDistance = 4f;

    PlayerController m_player;
    Rigidbody2D[] m_bodies;
    bool m_remote;
    bool m_snapped;
    bool m_wasDead;
    PlayerStateDTO m_shown;             // the state drawn now (a, the one at or before ShownTick)

    public bool IsRemote { get { return m_remote; } }
    public PlayerController Player { get { return m_player; } }

    // The player this PC plays, the one GameNet sends every tick. Null offline or while loading.
    public static NetPlayerSync Local
    {
        get
        {
            if (!NetSession.IsOnline) return null;
            foreach (NetPlayerSync sync in s_all)
            {
                if (!sync.m_remote) return sync;
            }
            return null;
        }
    }

    public static NetPlayerSync Find(int index)
    {
        foreach (NetPlayerSync sync in s_all)
        {
            if (sync.playerIndex == index) return sync;
        }
        return null;
    }

    void Awake()
    {
        m_player = GetComponent<PlayerController>();

        m_bodies = new Rigidbody2D[m_player.bones.Count];
        for (int i = 0; i < m_bodies.Length; i++)
            m_bodies[i] = m_player.bones[i].transform.GetComponent<Rigidbody2D>();

        m_remote = NetSession.IsOnline && NetSession.LocalIndex != playerIndex;
        if (m_remote) MakeRemoteCopy();
    }

    void OnEnable() { s_all.Add(this); }
    void OnDisable() { s_all.Remove(this); }

    void MakeRemoteCopy()
    {
        m_player.isRemote = true;

        // Nobody plays this one on this PC: its input must not read the keyboard or the gamepad.
        PlayerInput input = GetComponent<PlayerInput>();
        if (input != null) input.enabled = false;

        foreach (Rigidbody2D body in m_bodies)
        {
            if (body == null) continue;
            body.bodyType = RigidbodyType2D.Kinematic;
            body.useFullKinematicContacts = true;      // so it still triggers switches and checkpoints
        }

        // The joints keep the bones together by force: a copy that is placed by hand does not need them.
        foreach (Joint2D joint in GetComponentsInChildren<Joint2D>(true)) joint.enabled = false;
    }

    void Start()
    {
        if (!NetSession.IsOnline || m_remote) return;

        // The prefabs start with the Gamepad scheme: without a gamepad the keyboard must be used.
        PlayerInput input = GetComponent<PlayerInput>();
        if (input == null || Gamepad.current != null || Keyboard.current == null) return;

        try
        {
            if (Mouse.current != null) input.SwitchCurrentControlScheme("KeyBoard", Keyboard.current, Mouse.current);
            else input.SwitchCurrentControlScheme("KeyBoard", Keyboard.current);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[NetPlayerSync] no se pudo activar el esquema de teclado: " + e.Message);
        }
    }

    // ------------------------------------------------------------ Local player ---
    public PlayerStateDTO BuildState()
    {
        int count = m_player.bones.Count;

        PlayerStateDTO dto = new PlayerStateDTO();
        dto.playerIndex = (byte)playerIndex;
        dto.growNum = (byte)Mathf.Clamp(m_player.growNum, 0, 255);
        dto.isDead = m_player.isDead;
        dto.isGrounded = m_player.isGrounded;
        dto.verticalVelocity = m_player.AverageVerticalVelocity;
        dto.aimVisible = m_player.mira != null && m_player.mira.gameObject.activeSelf;
        dto.aimDirection = m_player.AimDirection;
        dto.bonePositions = new Vector2[count];
        dto.boneAngles = new float[count];

        for (int i = 0; i < count; i++)
        {
            Transform bone = m_player.bones[i].transform;
            dto.bonePositions[i] = bone.position;
            dto.boneAngles[i] = bone.eulerAngles.z;
        }
        return dto;
    }

    // ----------------------------------------------------------- Remote player ---
    void FixedUpdate()
    {
        if (!m_remote) return;

        GameNet net = GameNet.Instance;
        if (net == null) return;

        RenderClock clock = net.PlayerClock(playerIndex);
        Interpolation<PlayerStateDTO> states = net.PlayerStates(playerIndex);
        if (clock == null || !clock.Started || states.Count == 0) return;

        PlayerStateDTO a, b;
        float t;
        states.Sample(clock.ShownTick, out a, out b, out t);
        ApplyState(a, b, t);
    }

    // a and b are the states around the shown tick, t how far between them.
    void ApplyState(PlayerStateDTO a, PlayerStateDTO b, float t)
    {
        // Things that do not slide (alive, size, animation) come from the older state: what the
        // owner really showed at that moment.
        m_shown = a;
        SetDead(a.isDead);

        if (m_player.growNum != a.growNum) m_player.GrowToNum(a.growNum);
        m_player.SetRemoteAnimation(a.isGrounded, Mathf.Lerp(a.verticalVelocity, b.verticalVelocity, t));
        m_player.SetRemoteAim(a.aimVisible, a.aimDirection);

        if (a.isDead) return;

        // Respawn or teleport between the two states: no sliding across the level, pick the nearest.
        bool jump = b.isDead || Teleported(a, b);
        int count = Mathf.Min(m_bodies.Length, Mathf.Min(a.bonePositions.Length, b.bonePositions.Length));
        for (int i = 0; i < count; i++)
        {
            Vector2 position;
            float angle;
            if (jump)
            {
                PlayerStateDTO nearest = t < 0.5f ? a : b;
                position = nearest.bonePositions[i];
                angle = nearest.boneAngles[i];
            }
            else
            {
                position = Vector2.Lerp(a.bonePositions[i], b.bonePositions[i], t);
                angle = Mathf.LerpAngle(a.boneAngles[i], b.boneAngles[i], t);
            }
            MoveBone(i, position, angle);
        }

        m_snapped = true;
    }

    bool Teleported(PlayerStateDTO a, PlayerStateDTO b)
    {
        if (a.bonePositions.Length == 0 || b.bonePositions.Length == 0) return false;
        return (a.bonePositions[0] - b.bonePositions[0]).sqrMagnitude > teleportDistance * teleportDistance;
    }

    void MoveBone(int i, Vector2 position, float angle)
    {
        Transform bone = m_player.bones[i].transform;
        Rigidbody2D body = m_bodies[i];

        if (body == null)
        {
            bone.position = position;
            return;
        }

        if (!m_snapped || (body.position - position).sqrMagnitude > teleportDistance * teleportDistance)
        {
            body.position = position;
            body.rotation = angle;
            return;
        }

        // MovePosition on a kinematic body gives it a velocity: what it touches is pushed correctly.
        // No extra smoothing on top: the interpolation already gives a smooth path.
        body.MovePosition(position);
        body.MoveRotation(angle);
    }

    // The owner hides the bones while it respawns: the copy does the same.
    void SetDead(bool dead)
    {
        if (dead == m_wasDead) return;
        m_wasDead = dead;

        if (!dead)
        {
            // Put the bones where the owner respawned before showing them.
            for (int i = 0; i < m_bodies.Length && i < m_shown.bonePositions.Length; i++)
                m_player.bones[i].transform.position = m_shown.bonePositions[i];
        }

        m_player.isDead = dead;
        foreach (PlayerController.Bone bone in m_player.bones) bone.transform.gameObject.SetActive(!dead);
        if (!dead) m_snapped = false;       // next frame: jump to the exact position, do not slide
    }
}
