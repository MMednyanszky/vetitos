namespace HymnProjector.Services;

/// <summary>Felhasználónak szánt, magyar nyelvű hibaüzenetet hordozó kivétel.</summary>
public sealed class HymnFormatException : Exception
{
    public HymnFormatException(string message) : base(message) { }
}
