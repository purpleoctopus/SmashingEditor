using System.Runtime.InteropServices;
using ImGuiNET;
using System.Numerics;

namespace SmashingEditor.App;

/// <summary>
/// P/Invoke for Dear ImGui DockBuilder (cimgui). ImGui.NET 1.91 exposes docking windows but not the builder.
/// </summary>
internal static class ImGuiDockBuilder
{
    private const string Library = "cimgui";

    /// <summary>imgui_internal <c>ImGuiDockNodeFlags_DockSpace</c> (not in the public enum).</summary>
    public const ImGuiDockNodeFlags DockSpace = (ImGuiDockNodeFlags)(1 << 10);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "igDockBuilderAddNode")]
    public static extern uint AddNode(uint nodeId, ImGuiDockNodeFlags flags);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "igDockBuilderRemoveNode")]
    public static extern void RemoveNode(uint nodeId);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "igDockBuilderSetNodeSize")]
    public static extern void SetNodeSize(uint nodeId, Vector2 size);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "igDockBuilderSplitNode")]
    public static extern void SplitNode(
        uint nodeId,
        ImGuiDir splitDir,
        float sizeRatioForNodeAtDir,
        out uint idAtDir,
        out uint idOther);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "igDockBuilderDockWindow")]
    public static extern void DockWindow([MarshalAs(UnmanagedType.LPUTF8Str)] string windowName, uint nodeId);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "igDockBuilderFinish")]
    public static extern void Finish(uint nodeId);
}
