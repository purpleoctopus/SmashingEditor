namespace SmashingEditor.App;

/// <summary>Single-line command buffer. While open, EditorGame suppresses editing shortcuts.</summary>
public sealed class CommandPrompt
{
    private readonly List<char> _buffer = [];

    public bool IsOpen { get; private set; }

    public string Text => _buffer.Count == 0 ? string.Empty : new string([.. _buffer]);

    public string? Feedback { get; set; }

    public void Open()
    {
        _buffer.Clear();
        IsOpen = true;
        Feedback = null;
    }

    public void OpenWith(string prefix)
    {
        Open();
        foreach (char c in prefix)
        {
            Append(c);
        }
    }

    public void Cancel()
    {
        _buffer.Clear();
        IsOpen = false;
    }

    public string? Submit()
    {
        if (!IsOpen)
        {
            return null;
        }

        string text = Text;
        _buffer.Clear();
        IsOpen = false;
        return text;
    }

    public void Append(char c)
    {
        if (!IsOpen || char.IsControl(c))
        {
            return;
        }

        _buffer.Add(c);
    }

    public void Backspace()
    {
        if (_buffer.Count > 0)
        {
            _buffer.RemoveAt(_buffer.Count - 1);
        }
    }
}
