namespace SmashingEditor.WorldCode;

/// <summary>
/// Thrown when a C# world file cannot be opened or saved. <see cref="Exception.Message"/> is
/// written for the overlay: path, line, and reason.
/// </summary>
public sealed class WorldCodeFormatException : Exception
{
    public WorldCodeFormatException(string filePath, int line, string reason)
        : base(FormatMessage(filePath, line, reason))
    {
        FilePath = filePath;
        Line = line;
        Reason = reason;
    }

    public string FilePath { get; }

    public int Line { get; }

    public string Reason { get; }

    public static string FormatMessage(string filePath, int line, string reason)
    {
        string name = string.IsNullOrWhiteSpace(filePath) ? "(buffer)" : filePath;
        return line > 0 ? $"{name}:{line}: {reason}" : $"{name}: {reason}";
    }
}
