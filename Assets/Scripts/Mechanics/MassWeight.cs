using System.Collections.Generic;
using UnityEngine;

// Weight of what rests on an area, shared by WeightPlate and MassBalance:
// the growNum (size) of each live player plus the growNum of each loose mass cube.
// Online only the host calls it: it sees its own player, the copy of the other one (whose
// growNum comes in every PlayerState) and the mass cubes, which belong to the host.
public static class MassWeight
{
    static readonly List<Collider2D> s_hits = new List<Collider2D>();
    static readonly HashSet<PlayerController> s_players = new HashSet<PlayerController>();
    static readonly HashSet<DropableCube> s_cubes = new HashSet<DropableCube>();

    public static int Measure(Vector2 center, Vector2 size, bool countCubes = true)
    {
        ContactFilter2D filter = ContactFilter2D.noFilter;
        filter.useTriggers = true;   // cube bones may be triggers; only players and cubes count anyway
        Physics2D.OverlapBox(center, size, 0f, filter, s_hits);

        s_players.Clear();
        s_cubes.Clear();
        foreach (Collider2D hit in s_hits)
        {
            if (hit == null) continue;

            PlayerController player = hit.GetComponentInParent<PlayerController>();
            if (player != null)
            {
                if (!player.isDead) s_players.Add(player);
                continue;
            }

            // A mass cube is a few bones under the object that has DropableCube.
            DropableCube cube = hit.GetComponentInParent<DropableCube>();
            if (countCubes && cube != null && !cube.collided) s_cubes.Add(cube);
        }

        int weight = 0;
        foreach (PlayerController p in s_players) weight += p.growNum;
        foreach (DropableCube c in s_cubes) weight += c.growNum;
        return weight;
    }

    public static void DrawGizmo(Vector2 center, Vector2 size, Color color)
    {
        Gizmos.color = color;
        Gizmos.DrawWireCube(center, size);
    }
}
