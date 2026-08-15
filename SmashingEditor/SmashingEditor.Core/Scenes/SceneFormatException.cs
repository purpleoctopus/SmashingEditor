namespace SmashingEditor.Core.Scenes;

/// <summary>
/// Thrown when a scene document cannot be loaded: malformed JSON, unsupported version, or
/// failed validation. Callers surface <see cref="Exception.Message"/> directly to the user.
/// </summary>
public sealed class SceneFormatException : Exception
{
    public SceneFormatException(string message) : base(message)
    {
    }

    public SceneFormatException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
