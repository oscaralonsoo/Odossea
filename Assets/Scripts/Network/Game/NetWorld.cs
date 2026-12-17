using UnityEngine;

// Registers the platforms, doors, mass balances and weight plates of a level for replication.
// Crushers are not replicated.
public static class NetWorld
{
    public static void RegisterSceneObjects()
    {
        foreach (MovingPlatform platform in Object.FindObjectsByType<MovingPlatform>(FindObjectsSortMode.None))
            NetWorldObject.Attach(platform.gameObject, platform);

        foreach (PlataformaMovil platform in Object.FindObjectsByType<PlataformaMovil>(FindObjectsSortMode.None))
            NetWorldObject.Attach(platform.gameObject, platform);

        foreach (DoorBehaviour door in Object.FindObjectsByType<DoorBehaviour>(FindObjectsSortMode.None))
            NetWorldObject.Attach(door.gameObject, door);

        // Mass balance: the host moves both platforms, the client draws them interpolated.
        foreach (MassBalance balance in Object.FindObjectsByType<MassBalance>(FindObjectsSortMode.None))
        {
            NetWorldObject.Attach(balance.LeftPlatform.gameObject, balance);
            NetWorldObject.Attach(balance.RightPlatform.gameObject, balance);
        }

        // Weight plates: the host measures, the client shows the weight it receives.
        foreach (WeightPlate plate in Object.FindObjectsByType<WeightPlate>(FindObjectsSortMode.None))
            NetWeightPlateState.Attach(plate);
    }
}
