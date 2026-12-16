using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CatManager.Core.Models;

/// <summary>
/// Identity of a cat: the SQLite key of its row in the save's <c>cats</c> table.
/// Names are not unique; always link cats through this id.
/// </summary>
[JsonConverter(typeof(CatIdJsonConverter))]
public readonly record struct CatId(long Value) : IComparable<CatId>
{
    /// <summary>
    /// The game writes -1 where a cat reference is absent (no lover, founder without parents).
    /// Returns null for such values so "no cat" can never be mistaken for a real id.
    /// </summary>
    public static CatId? FromRaw(long raw) => raw < 0 ? null : new CatId(raw);

    public int CompareTo(CatId other) => Value.CompareTo(other.Value);

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

    public static bool operator <(CatId left, CatId right) => left.Value < right.Value;
    public static bool operator >(CatId left, CatId right) => left.Value > right.Value;
    public static bool operator <=(CatId left, CatId right) => left.Value <= right.Value;
    public static bool operator >=(CatId left, CatId right) => left.Value >= right.Value;
}

public sealed class CatIdJsonConverter : JsonConverter<CatId>
{
    public override CatId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => new(reader.GetInt64());

    public override void Write(Utf8JsonWriter writer, CatId value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteNumberValue(value.Value);
    }

    public override CatId ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => new(long.Parse(reader.GetString() ?? throw new JsonException("Missing cat id"), CultureInfo.InvariantCulture));

    public override void WriteAsPropertyName(Utf8JsonWriter writer, CatId value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WritePropertyName(value.ToString());
    }
}
