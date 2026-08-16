namespace SmashingEditor.App;

/// <summary>
/// Snapshot undo for the active world. Opening or switching worlds clears the stack so undo cannot
/// resurrect a different file. Save does not clear it.
/// </summary>
internal sealed class EditorUndoStack
{
    private readonly List<Entry> _undo = [];
    private readonly List<Entry> _redo = [];
    private string? _coalesceKey;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        _coalesceKey = null;
    }

    public void EndCoalesce() => _coalesceKey = null;

    public void Record(EditorSceneState scene, string? coalesceKey = null)
    {
        if (scene.IsRestoring)
        {
            return;
        }

        if (coalesceKey is not null && coalesceKey == _coalesceKey && _undo.Count > 0)
        {
            return;
        }

        _coalesceKey = coalesceKey;
        _undo.Add(Capture(scene));
        _redo.Clear();
    }

    public bool Undo(EditorSceneState scene)
    {
        if (_undo.Count == 0)
        {
            return false;
        }

        Entry current = Capture(scene);
        Entry previous = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(current);
        _coalesceKey = null;
        scene.Restore(previous.Json, previous.SelectedIds);
        return true;
    }

    public bool Redo(EditorSceneState scene)
    {
        if (_redo.Count == 0)
        {
            return false;
        }

        Entry current = Capture(scene);
        Entry next = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(current);
        _coalesceKey = null;
        scene.Restore(next.Json, next.SelectedIds);
        return true;
    }

    private static Entry Capture(EditorSceneState scene) =>
        new(scene.CaptureJson(), [.. scene.SelectedIds]);

    private readonly record struct Entry(string Json, string[] SelectedIds);
}
