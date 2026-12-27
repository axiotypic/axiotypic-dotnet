// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Axiotypic.Measurements;

// Shared by the catalog, typed batch and dataset readers in this family.
internal readonly struct JsonField(JsonElement element, string path, int index = -1, string? member = null)
{
    internal JsonElement Value { get; } = element;

    // Delay formatting the common array[index].member path until an error needs it.
    internal string Path => index < 0 ? path : member is null
        ? FormattableString.Invariant($"{path}[{index}]")
        : FormattableString.Invariant($"{path}[{index}].{member}");

    // Utf8JsonWriter replaces unpaired surrogates, which can change a key or merge distinct codes.
    internal static void CheckText(string? text)
    {
        if (text is null) return;
        for (int i = 0; i < text.Length; i++)
        {
            if (!char.IsSurrogate(text[i])) continue;
            if (!char.IsSurrogatePair(text, i))
            {
                throw new JsonException("Cannot export an unpaired UTF-16 surrogate.");
            }

            i++;
        }
    }

    // Omits redundant fractional zeros.
    private static void WriteDecimal(Utf8JsonWriter writer, decimal value)
    {
        // A decimal has at most 29 significant digits. This is ample for them and a sign, a point, zeros or an exponent.
        Span<byte> text = stackalloc byte[64];
        _ = value.TryFormat(text, out int length, "G29", CultureInfo.InvariantCulture);
        writer.WriteRawValue(text[..length]);
    }

    // Typed batches pass the value directly. Catalog descriptions already hold boxed codes and bounds.
    internal static void WriteValue<T>(Utf8JsonWriter writer, string name, T value) where T : notnull
    {
        switch (value)
        {
            case byte number: writer.WriteNumber(name, (int)number); break;
            case int number: writer.WriteNumber(name, number); break;
            case ulong number: writer.WriteNumber(name, number); break;
            case decimal number:
                writer.WritePropertyName(name);
                WriteDecimal(writer, number);
                break;
            case bool flag: writer.WriteBoolean(name, flag); break;
            case string text: writer.WriteString(name, text); break;
            default: throw new NotSupportedException("UnsupportedDomain.");
        }
    }

    internal static JsonException Error(string path, string message, Exception? inner = null) =>
        new(message, path, null, null, inner);

    // For writers we own, flush between entries once about 64 KiB has accumulated.
    internal static void FlushIfNeeded(Utf8JsonWriter writer)
    {
        if (writer.BytesPending < 64 * 1024) return;
        try
        {
            writer.Flush();
        }
        catch
        {
            // Dispose would retry the failed write or flush and could hide the original exception.
            writer.Reset(Stream.Null);
            throw;
        }
    }

    internal static JsonDocument ReadDocument(Stream source, int maxBytes, int maxDepth)
    {
        // Reject a known oversize document before allocating a buffer. Still enforce the limit as we read,
        // since a stream can grow or have no known length.
        long known = source.CanSeek ? source.Length - source.Position : 0;
        int remaining = Math.Min(maxBytes, Array.MaxLength);
        if (known > remaining)
        {
            throw Error("$", "JSON byte limit exceeded.");
        }

        using var buffer = new MemoryStream((int)Math.Max(known, 0));
        Span<byte> chunk = stackalloc byte[4096];
        while (remaining > 0)
        {
            int count = source.Read(chunk[..Math.Min(remaining, chunk.Length)]);
            if (count == 0)
            {
                break;
            }

            buffer.Write(chunk[..count]);
            remaining -= count;
        }

        if (remaining == 0 && source.ReadByte() != -1)
        {
            throw Error("$", "JSON byte limit exceeded.");
        }

        var bytes = buffer.GetBuffer().AsMemory(0, (int)buffer.Length);
        // Count a leading UTF-8 signature in the byte budget, then skip it once.
        if (bytes.Span.StartsWith("\uFEFF"u8))
        {
            bytes = bytes[3..];
        }

        return JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = maxDepth });
    }

    /// <summary>Lists the items of an array that <see cref="Count"/> has checked.</summary>
    internal IEnumerable<JsonField> Items()
    {
        // Format the path of the array once, and not for every item.
        string array = Path;
        int position = 0;
        foreach (var item in Value.EnumerateArray())
        {
            yield return new JsonField(item, array, position++);
        }
    }

    internal JsonField Member(string name, JsonElement field) => index >= 0 && member is null
        ? new JsonField(field, path, index, name)
        : new JsonField(field, Path + "." + name);

    internal JsonException Missing(string name) => Error(Path + "." + name, "Required field missing.");

    internal JsonField Required(string name) => Optional(name) ?? throw Missing(name);

    internal JsonField? Optional(string name)
    {
        if (Value.ValueKind != JsonValueKind.Object)
        {
            throw Error(Path, "Expected an object.");
        }

        JsonElement field;
        try
        {
            if (!Value.TryGetProperty(name, out field)) return null;
        }
        catch (InvalidOperationException ex)
        {
            // The lookup decodes escaped names, which can fail before CheckObject has seen them.
            throw Error(Path, "Invalid Unicode property name.", ex);
        }

        return Member(name, field);
    }

    internal void CheckObject(params ReadOnlySpan<string> allowed) => CheckObject(allowed, default);

    /// <summary>Also stores each field at the position of its name, unless <paramref name="fields"/> is empty.</summary>
    internal void CheckObject(ReadOnlySpan<string> allowed, Span<JsonElement> fields)
    {
        if (Value.ValueKind != JsonValueKind.Object)
        {
            throw Error(Path, "Expected an object.");
        }

        // Every schema has a small fixed set of keys. Compare against the decoded name
        // without allocating a string or a set for each successful row.
        ArgumentOutOfRangeException.ThrowIfGreaterThan(allowed.Length, 64, nameof(allowed));
        ulong seen = 0;
        try
        {
            foreach (var property in Value.EnumerateObject())
            {
                int position = 0;
                while (position < allowed.Length && !property.NameEquals(allowed[position]))
                {
                    position++;
                }

                ulong bit = 1UL << position;
                if (position == allowed.Length || (seen & bit) != 0 || property.Value.ValueKind == JsonValueKind.Null)
                {
                    throw Error(Path + "." + SafeName(property.Name), "Unknown, duplicate or null field.");
                }

                seen |= bit;
                if (!fields.IsEmpty) fields[position] = property.Value;
            }
        }
        catch (InvalidOperationException ex)
        {
            // Both NameEquals and Name can fail while decoding malformed Unicode.
            throw Error(Path, "Invalid Unicode property name.", ex);
        }
    }

    // An unknown name comes from the file. Do not let it add lines, terminal commands or long text to a log.
    private static string SafeName(string name) =>
        name.Length <= 64 && !name.AsSpan().ContainsAnyExceptInRange(' ', '~') ? name : "?";

    internal int Count(int maximum)
    {
        if (Value.ValueKind != JsonValueKind.Array || Value.GetArrayLength() > maximum)
        {
            throw Error(Path, "Expected an array within the reader limit.");
        }

        return Value.GetArrayLength();
    }

    internal string Nonblank()
    {
        string text = Text();
        return !string.IsNullOrWhiteSpace(text) ? text : throw Error(Path, "Expected nonblank text.");
    }

    internal DefinitionId ReadId()
    {
        var revision = Required("revision");
        int number = revision.Int32();
        if (number < 1)
        {
            throw Error(revision.Path, "A positive revision is required.");
        }

        return new DefinitionId(Required("key").Nonblank(), number);
    }

    internal string Text()
    {
        if (Value.ValueKind != JsonValueKind.String)
        {
            throw Error(Path, "Expected a string.");
        }

        try
        {
            return Value.GetString()!;
        }
        catch (InvalidOperationException ex)
        {
            throw Error(Path, "Invalid Unicode text.", ex);
        }
    }

    /// <summary>Gets the text as UTF-8, and copies it only if the file escaped a character.</summary>
    internal ReadOnlySpan<byte> RawText()
    {
        if (Value.ValueKind != JsonValueKind.String)
        {
            throw Error(Path, "Expected a string.");
        }

        var quoted = JsonMarshal.GetRawUtf8Value(Value);
        return quoted.Contains((byte)'\\') ? Encoding.UTF8.GetBytes(Text()) : quoted[1..^1];
    }

    internal bool Boolean() => Value.ValueKind is JsonValueKind.False or JsonValueKind.True
        ? Value.GetBoolean() : throw Error(Path, "Expected a boolean.");
    internal byte Byte() => Value.ValueKind == JsonValueKind.Number && Value.TryGetByte(out var value)
        ? value : throw Error(Path, "Expected a byte.");
    internal int Int32() => Value.ValueKind == JsonValueKind.Number && Value.TryGetInt32(out var value)
        ? value : throw Error(Path, "Expected an Int32.");
    internal ulong UInt64() => Value.ValueKind == JsonValueKind.Number && Value.TryGetUInt64(out var value)
        ? value : throw Error(Path, "Expected a UInt64.");
    internal decimal Decimal() => Value.ValueKind == JsonValueKind.Number && ExactDecimal.TryParse(JsonMarshal.GetRawUtf8Value(Value), out var value)
        ? value : throw Error(Path, "Expected an exact decimal.");
}
