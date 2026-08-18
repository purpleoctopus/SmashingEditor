namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Parent-id graph helpers. Transform composition lives in the viewport; this type only
/// walks ids so Core stays free of a math library.
/// </summary>
public static class SceneHierarchy
{
    public const int MaxDepth = 64;

    public static string? Normalize(string? parentId)
    {
        if (string.IsNullOrWhiteSpace(parentId))
        {
            return null;
        }

        string trimmed = parentId.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }

    public static SceneObject? Find(IReadOnlyList<SceneObject> objects, string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        for (int i = 0; i < objects.Count; i++)
        {
            if (string.Equals(objects[i].Id, id, StringComparison.Ordinal))
            {
                return objects[i];
            }
        }

        return null;
    }

    public static bool CreatesCycle(IReadOnlyList<SceneObject> objects, string childId, string? newParentId)
    {
        string? current = Normalize(newParentId);
        HashSet<string> seen = new(StringComparer.Ordinal);
        int depth = 0;
        while (current is not null && depth++ < MaxDepth)
        {
            if (string.Equals(current, childId, StringComparison.Ordinal))
            {
                return true;
            }

            if (!seen.Add(current))
            {
                return true;
            }

            SceneObject? node = Find(objects, current);
            if (node is null)
            {
                return false;
            }

            current = Normalize(node.Parent);
        }

        return current is not null;
    }

    public static bool IsAncestor(IReadOnlyList<SceneObject> objects, string ancestorId, string descendantId)
    {
        if (string.Equals(ancestorId, descendantId, StringComparison.Ordinal))
        {
            return false;
        }

        SceneObject? node = Find(objects, descendantId);
        HashSet<string> seen = new(StringComparer.Ordinal);
        int depth = 0;
        while (node is not null && depth++ < MaxDepth)
        {
            string? parentId = Normalize(node.Parent);
            if (parentId is null)
            {
                return false;
            }

            if (string.Equals(parentId, ancestorId, StringComparison.Ordinal))
            {
                return true;
            }

            if (!seen.Add(parentId))
            {
                return false;
            }

            node = Find(objects, parentId);
        }

        return false;
    }

    public static bool IsSelectionRoot(
        SceneObject obj,
        IReadOnlyList<SceneObject> objects,
        IReadOnlyList<string> selectedIds)
    {
        string? current = Normalize(obj.Parent);
        int depth = 0;
        while (current is not null && depth++ < MaxDepth)
        {
            if (ContainsId(selectedIds, current))
            {
                return false;
            }

            SceneObject? parent = Find(objects, current);
            if (parent is null)
            {
                return true;
            }

            current = Normalize(parent.Parent);
        }

        return true;
    }

    public static void CollectDescendants(
        IReadOnlyList<SceneObject> objects,
        string ancestorId,
        List<SceneObject> destination)
    {
        for (int i = 0; i < objects.Count; i++)
        {
            if (IsAncestor(objects, ancestorId, objects[i].Id))
            {
                destination.Add(objects[i]);
            }
        }
    }

    public static List<SceneObject> RootsInListOrder(IReadOnlyList<SceneObject> objects)
    {
        List<SceneObject> roots = [];
        for (int i = 0; i < objects.Count; i++)
        {
            SceneObject obj = objects[i];
            string? parentId = Normalize(obj.Parent);
            if (parentId is null || Find(objects, parentId) is null)
            {
                roots.Add(obj);
            }
        }

        return roots;
    }

    public static List<SceneObject> DirectChildren(IReadOnlyList<SceneObject> objects, string parentId)
    {
        List<SceneObject> children = [];
        for (int i = 0; i < objects.Count; i++)
        {
            if (string.Equals(Normalize(objects[i].Parent), parentId, StringComparison.Ordinal))
            {
                children.Add(objects[i]);
            }
        }

        return children;
    }

    public static void RewriteParentIds(IReadOnlyList<SceneObject> objects, string oldId, string newId)
    {
        for (int i = 0; i < objects.Count; i++)
        {
            if (string.Equals(Normalize(objects[i].Parent), oldId, StringComparison.Ordinal))
            {
                objects[i].Parent = newId;
            }
        }
    }

    private static bool ContainsId(IReadOnlyList<string> ids, string id)
    {
        for (int i = 0; i < ids.Count; i++)
        {
            if (string.Equals(ids[i], id, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
