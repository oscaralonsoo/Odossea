using UnityEngine;

// The state of one soft-body player, sent once per tick (unreliable).
// A lost packet does not matter: the next one replaces it. The packet header carries the tick
// it was made at, which is what the interpolation buffer of the receiver uses.
public struct PlayerStateDTO
{
    public byte playerIndex;        // 0 = Player1 (host), 1 = Player2 (client)
    public byte growNum;            // how many cubes of mass the player has
    public bool isDead;
    public bool isGrounded;         // for the animator of the remote copy
    public float verticalVelocity;  // for the animator of the remote copy
    public bool aimVisible;
    public Vector2 aimDirection;
    public Vector2[] bonePositions;
    public float[] boneAngles;      // degrees
}
