namespace GopassBwSync;

/// <summary>An error with a message for the user. Never put a secret value into the message.</summary>
internal sealed class SyncException : Exception
{
    public SyncException(string message) : base(message) { }

    public SyncException(string message, Exception inner) : base(message, inner) { }
}
