using Microsoft.Xna.Framework;
using SmashingEditor.World;

namespace SmashingEditor.World.Runtime;

/// <summary>
/// Applies live component mutations to cached spawn poses and packed lights.
/// Unchanged objects are left alone; call each frame.
/// </summary>
public static class WorldPlayback
{
    public static void Sync(
        LoadedWorld world,
        ref WorldSpawn[] spawns,
        ref PackedLight[] lights,
        out bool cameraDirty)
    {
        WorldObject[] objects = world.Objects;
        for (int i = 0; i < objects.Length; i++)
        {
            objects[i].EnsureComponents();
        }

        bool rebuildAll = spawns.Length != objects.Length;
        if (rebuildAll)
        {
            spawns = new WorldSpawn[objects.Length];
            RebuildPoses(objects, spawns, stale: null);
            lights = WorldLighting.Collect(spawns, world.Settings);
            cameraDirty = true;
            // Clear first: collision events may mark objects dirty for the next Sync.
            ClearDirty(objects);
            WorldCollision.Step(spawns);
            return;
        }

        bool anyTransform = false;
        bool lightsDirty = false;
        cameraDirty = false;
        for (int i = 0; i < objects.Length; i++)
        {
            WorldObject obj = objects[i];
            if (obj.IsDirty(WorldDirty.Transform))
            {
                anyTransform = true;
            }

            if (obj.IsDirty(WorldDirty.Light))
            {
                lightsDirty = true;
            }

            if (obj.IsDirty(WorldDirty.Camera))
            {
                cameraDirty = true;
            }
        }

        if (!anyTransform && !lightsDirty && !cameraDirty)
        {
            WorldCollision.Step(spawns);
            return;
        }

        if (anyTransform)
        {
            bool[] stale = PoseStale(objects);
            RebuildPoses(objects, spawns, stale);
            for (int i = 0; i < objects.Length; i++)
            {
                if (!stale[i])
                {
                    continue;
                }

                WorldObject obj = objects[i];
                if (WorldMath.HasLightComponent(obj))
                {
                    lightsDirty = true;
                }

                if (WorldMath.HasCameraComponent(obj))
                {
                    cameraDirty = true;
                }
            }
        }

        if (lightsDirty)
        {
            lights = WorldLighting.Collect(spawns, world.Settings);
        }

        // Clear first: collision events may mark objects dirty for the next Sync.
        ClearDirty(objects);
        WorldCollision.Step(spawns);
    }

    private static void RebuildPoses(WorldObject[] objects, WorldSpawn[] spawns, bool[]? stale)
    {
        for (int i = 0; i < objects.Length; i++)
        {
            if (stale is not null && !stale[i])
            {
                continue;
            }

            WorldObject obj = objects[i];
            Matrix world = WorldMath.WorldMatrix(obj, objects);
            spawns[i] = new WorldSpawn(obj, world, world.Translation);
        }
    }

    private static bool[] PoseStale(WorldObject[] objects)
    {
        bool?[] memo = new bool?[objects.Length];
        bool[] visiting = new bool[objects.Length];
        bool[] stale = new bool[objects.Length];
        for (int i = 0; i < objects.Length; i++)
        {
            stale[i] = IsPoseStale(objects, i, memo, visiting);
        }

        return stale;
    }

    private static bool IsPoseStale(WorldObject[] objects, int index, bool?[] memo, bool[] visiting)
    {
        if (memo[index] is bool cached)
        {
            return cached;
        }

        if (visiting[index])
        {
            memo[index] = false;
            return false;
        }

        visiting[index] = true;
        WorldObject obj = objects[index];
        bool stale = obj.IsDirty(WorldDirty.Transform);
        if (!stale)
        {
            string parentId = WorldMath.ParentId(obj);
            if (!string.IsNullOrWhiteSpace(parentId))
            {
                int parent = IndexOf(objects, parentId);
                if (parent >= 0)
                {
                    stale = IsPoseStale(objects, parent, memo, visiting);
                }
            }
        }

        visiting[index] = false;
        memo[index] = stale;
        return stale;
    }

    private static int IndexOf(WorldObject[] objects, string id)
    {
        for (int i = 0; i < objects.Length; i++)
        {
            if (objects[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    private static void ClearDirty(WorldObject[] objects)
    {
        for (int i = 0; i < objects.Length; i++)
        {
            objects[i].ClearDirty();
        }
    }
}
