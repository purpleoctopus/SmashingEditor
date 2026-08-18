using Microsoft.Xna.Framework;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>
/// Picks the nearest object whose world bounds the cursor ray hits. Linear scan is enough at MVP
/// scale; a spatial index is a later concern.
/// </summary>
internal static class ObjectPicker
{
    public static bool TryPick(
        Ray ray,
        IReadOnlyList<SceneObject> objects,
        Vector3 cameraPosition,
        Func<SceneObject, PreviewSlot> preview,
        float pixelsPerUnit,
        out string id)
    {
        id = string.Empty;
        float nearest = float.MaxValue;
        bool hit = false;

        for (int i = 0; i < objects.Count; i++)
        {
            SceneObject obj = objects[i];
            if (!obj.Render.Visible)
            {
                continue;
            }

            PreviewSlot slot = preview(obj);
            Vector3? scale = slot.Status == PreviewStatus.Ready
                ? ObjectTransform.VisualScale(obj, slot.PixelSize, pixelsPerUnit, slot.PipelineScale)
                : ObjectTransform.VisualScale(obj, null, pixelsPerUnit, slot.PipelineScale);
            BoundingBox bounds = ObjectTransform.WorldBounds(obj, cameraPosition, scale, slot.LocalBounds, objects);
            float? distance = ray.Intersects(bounds);
            if (distance is float d && d >= 0f && d < nearest)
            {
                nearest = d;
                id = obj.Id;
                hit = true;
            }
        }

        return hit;
    }
}
