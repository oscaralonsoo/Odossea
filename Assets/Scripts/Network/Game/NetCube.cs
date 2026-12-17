using UnityEngine;

// Mass cubes. Each PC owns the cubes it shoots, like its own player:
//   shoot:    the shooter creates the cube with its own physics and replicates it to the other PC
//   absorb:   a player that touches a copy of the other PC's cube grows, hides the copy and sends
//             CubeGone to the owner, who destroys the cube and replicates the Destroy
public static class NetCube
{
    static bool Online { get { return NetSession.IsOnline && GameNet.Instance != null; } }

    // Shooter: after its own cube was created.
    public static void OnLocalShoot(GameObject cube)
    {
        if (!Online || cube == null) return;

        NetCubeObject obj = cube.GetComponent<NetCubeObject>();
        if (obj == null) return;

        obj.owner = (byte)NetSession.LocalIndex;
        GameNet.Instance.RegisterNew(obj);
    }

    public static bool IsReplica(DropableCube cube)
    {
        if (!Online || cube == null) return false;
        NetCubeObject obj = cube.GetComponentInParent<NetCubeObject>();
        return obj != null && obj.IsReplica;
    }

    // True when the cube is a copy: the owner destroys it, not us.
    public static bool InterceptCollided(DropableCube cube)
    {
        if (!Online) return false;

        NetCubeObject obj = cube.GetComponentInParent<NetCubeObject>();
        if (obj == null || !obj.IsReplica) return false;

        obj.HideUntilDestroyed();
        if (obj.TryRequestGone())
        {
            GameEventDTO ev = new GameEventDTO();
            ev.kind = GameEventKind.CubeGone;
            ev.id = (uint)obj.id;
            GameNet.Instance.SendEvent(ev);
        }
        return true;
    }

    public static void OnEvent(GameEventDTO ev, int sender)
    {
        if (!Online) return;
        if (ev.kind == GameEventKind.CubeGone) RemoveOwnCube((int)ev.id);
    }

    // Only the owner of the cube acts on CubeGone.
    static void RemoveOwnCube(int id)
    {
        if (!GameNet.OwnsId(id)) return;

        GameObject go = GameNet.Instance.Linking.Find(id);
        if (go == null) return;                     // already absorbed here: its Destroy is on its way

        DropableCube cube = go.GetComponentInChildren<DropableCube>();
        if (cube != null && !cube.collided) cube.Collided();
    }
}
