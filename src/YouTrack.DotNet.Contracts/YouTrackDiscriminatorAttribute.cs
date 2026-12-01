namespace YouTrack.DotNet.Contracts;

/// <summary>
/// Marks a model that YouTrack discriminates with a type property such as
/// <c>$type</c>. Unlike <see cref="System.Text.Json.Serialization.JsonPolymorphicAttribute"/>,
/// the converter does not require the discriminator to be the first JSON property and
/// falls back to the declared type when it is missing.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class YouTrackDiscriminatorAttribute : Attribute
{
    /// <summary>Creates the mapping from discriminator values to CLR types.</summary>
    /// <param name="propertyName">JSON property that carries the type name, usually <c>$type</c>.</param>
    /// <param name="entries">Alternating discriminator values and <see cref="Type"/> objects.</param>
    /// <remarks>
    /// A trailing value without a type, or a pair whose first element is not a string, is ignored.
    /// The map is ordinal and case-sensitive, matching the schema names YouTrack sends.
    /// </remarks>
    public YouTrackDiscriminatorAttribute(string propertyName, params object[] entries)
    {
        PropertyName = propertyName;
        for (var index = 0; index + 1 < entries.Length; index += 2)
        {
            if (entries[index] is string value && entries[index + 1] is Type type)
            {
                Types[value] = type;
            }
        }
    }

    /// <summary>JSON property that carries the type name.</summary>
    public string PropertyName { get; }

    /// <summary>Discriminator value to CLR type map.</summary>
    public Dictionary<string, Type> Types { get; } = new(StringComparer.Ordinal);
}