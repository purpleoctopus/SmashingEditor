using Microsoft.Xna.Framework;
using SmashingEditor.World;

namespace SmashingEditor.World.Runtime;

public readonly record struct WorldSpawn(WorldObject Source, Matrix World, Vector3 Origin);

public static class WorldSpawner
{
    public static WorldSpawn[] Build(WorldObject[] objects)
    {
        WorldSpawn[] spawns = new WorldSpawn[objects.Length];
        for (int i = 0; i < objects.Length; i++)
        {
            WorldObject obj = objects[i];
            obj.EnsureComponents();
            Matrix world = WorldMath.WorldMatrix(obj, objects);
            spawns[i] = new WorldSpawn(obj, world, world.Translation);
        }

        return spawns;
    }
}
