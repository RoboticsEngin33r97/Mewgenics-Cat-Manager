namespace CatManager.SaveParser.Binary;

/// <summary>A structure in the save does not match the expected format.</summary>
public sealed class SaveFormatException : Exception
{
    public SaveFormatException()
    {
    }

    public SaveFormatException(string message)
        : base(message)
    {
    }

    public SaveFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public SaveFormatException(string field, int offset, string message)
        : base($"{field} @ 0x{offset:X}: {message}")
    {
        Field = field;
        Offset = offset;
    }

    public string? Field { get; }
    public int? Offset { get; }
}
