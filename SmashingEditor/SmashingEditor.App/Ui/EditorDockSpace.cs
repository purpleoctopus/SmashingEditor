using System.Numerics;
using ImGuiNET;

namespace SmashingEditor.App;

/// <summary>
/// Full-window dock host with a passthrough centre so the MonoGame viewport stays visible.
/// First-run layout docks Assets to the bottom, Worlds above Objects on the left, and leaves Inspector floating.
/// </summary>
internal static class EditorDockSpace
{
    public const string AssetsWindow = "Assets";
    public const string InspectorWindow = "Inspector";
    public const string WorldsWindow = "Worlds";
    public const string ObjectsWindow = "Objects";

    private static bool _appliedDefault;

    public static void Draw(bool applyDefaultLayout)
    {
        ImGuiViewportPtr viewport = ImGui.GetMainViewport();
        Vector2 pos = viewport.WorkPos;
        Vector2 size = viewport.WorkSize;

        ImGui.SetNextWindowPos(pos);
        ImGui.SetNextWindowSize(size);
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, new Vector4(0f, 0f, 0f, 0f));
        ImGuiWindowFlags flags =
            ImGuiWindowFlags.NoTitleBar
            | ImGuiWindowFlags.NoCollapse
            | ImGuiWindowFlags.NoResize
            | ImGuiWindowFlags.NoMove
            | ImGuiWindowFlags.NoBringToFrontOnFocus
            | ImGuiWindowFlags.NoNavFocus
            | ImGuiWindowFlags.NoDocking
            | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoBackground;
        ImGui.Begin("##EditorDockHost", flags);

        uint dockId = ImGui.GetID("MainDock");
        if (applyDefaultLayout && !_appliedDefault)
        {
            _appliedDefault = true;
            ApplyDefault(dockId, size);
        }

        ImGui.DockSpace(dockId, Vector2.Zero, ImGuiDockNodeFlags.PassthruCentralNode);
        ImGui.End();
        ImGui.PopStyleColor();
        ImGui.PopStyleVar(3);
    }

    private static void ApplyDefault(uint dockId, Vector2 size)
    {
        ImGuiDockBuilder.RemoveNode(dockId);
        ImGuiDockBuilder.AddNode(dockId, ImGuiDockBuilder.DockSpace | ImGuiDockNodeFlags.PassthruCentralNode);
        ImGuiDockBuilder.SetNodeSize(dockId, size);
        ImGuiDockBuilder.SplitNode(dockId, ImGuiDir.Down, 0.28f, out uint bottom, out uint remaining);
        ImGuiDockBuilder.SplitNode(remaining, ImGuiDir.Left, 0.20f, out uint left, out _);
        ImGuiDockBuilder.SplitNode(left, ImGuiDir.Up, 0.38f, out uint worlds, out uint objects);
        ImGuiDockBuilder.DockWindow(AssetsWindow, bottom);
        ImGuiDockBuilder.DockWindow(WorldsWindow, worlds);
        ImGuiDockBuilder.DockWindow(ObjectsWindow, objects);
        ImGuiDockBuilder.Finish(dockId);
    }
}
