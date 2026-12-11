using System.Text.Json.Serialization;

namespace Relay;

/// <summary>
/// What Relay remembers for the person between runs. The properties have <c>set</c>, not <c>init</c>, accessors: the generated JSON code gives a property
/// that is missing from an older file its type's default instead of the initialiser's value when it can only be initialised.
/// </summary>
public sealed record RelaySettings
{
    /// <summary>True or false when the person chose a theme; null to follow the system's.</summary>
    public bool? Dark { get; set; }

    /// <summary>The accent colour: blue, green, violet or neutral.</summary>
    public string Accent { get; set; } = "blue";

    /// <summary>The language tag the person chose (<c>en</c>, <c>ar</c>); null to follow the system's.</summary>
    public string? Language { get; set; }
}

/// <summary>The generated serialisation metadata for <see cref="RelaySettings"/>, so saving reads and writes with no reflection.</summary>
[JsonSourceGenerationOptions(WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(RelaySettings))]
public sealed partial class RelayJson : JsonSerializerContext
{
}
