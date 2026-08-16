using System.Numerics;
using ImGuiNET;

namespace SmashingEditor.App;

/// <summary>
/// Full-window dock host with a passthrough centre so the MonoGame viewport stays visible.
/// First-run layout docks Assets to the bottom and leaves Inspector floating.
/// </summary>
internal static class EditorDockSpace
{
    public const string AssetsWindow = "Assets";
    public const string InspectorWindow = "Inspector";

    private static bool _appliedDefault;

    public static void Draw(float menuBarHeight, bool applyDefaultLayout)
    {
        ImGuiViewportPtr viewport = ImGui.GetMainViewport();
        Vector2 pos = viewport.WorkPos;
        Vector2 size = viewport.WorkSize;
        pos.Y += menuBarHeight;
        size.Y = MathF.Max(1f, size.Y - menuBarHeight);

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
        ImGui.PopStyleColor();
        ImGui.PopStyleVar(3);

        uint dockId = ImGui.GetID("MainDock");
        if (applyDefaultLayout && !_appliedDefault)
        {
            _appliedDefault = true;
            ApplyDefault(dockId, size);
        }

        ImGui.DockSpace(dockId, Vector2.Zero, ImGuiDockNodeFlags.PassthruCentralNode);
        ImGui.End();
    }

    private static void ApplyDefault(uint dockId, Vector2 size)
    {
        ImGuiDockBuilder.RemoveNode(dockId);
        ImGuiDockBuilder.AddNode(dockId, ImGuiDockBuilder.DockSpace | ImGuiDockNodeFlags.PassthruCentralNode);
        ImGuiDockBuilder.SetNodeSize(dockId, size);
        ImGuiDockBuilder.SplitNode(dockId, ImGuiDir.Down, 0.28f, out uint bottom, out _);
        ImGuiDockBuilder.DockWindow(AssetsWindow, bottom);
        ImGuiDockBuilder.Finish(dockId);
    }
}
