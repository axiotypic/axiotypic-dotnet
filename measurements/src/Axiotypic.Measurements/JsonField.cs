// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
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

    private static void WriteDecimal(Utf8JsonWriter writer, decimal value) =>
        writer.WriteRawValue(value.ToString("G29", CultureInfo.InvariantCulture));

    internal static void WriteValue(Utf8JsonWriter writer, string name, object value)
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

    internal static JsonDocument ReadDocument(Stream source, int maxBytes, int maxDepth)
    {
        using var buffer = new MemoryStream();
        Span<byte> chunk = stackalloc byte[4096];
        int remaining = maxBytes;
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

    internal JsonField At(JsonElement item, int index) => new(item, Path, index);

    internal JsonField Required(string name) => Optional(name) ?? throw Error(Path + "." + name, "Required field missing.");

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

        return index >= 0 && member is null
            ? new JsonField(field, path, index, name)
            : new JsonField(field, Path + "." + name);
    }

    internal void CheckObject(params ReadOnlySpan<string> allowed)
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

    internal bool Boolean() => Value.ValueKind is JsonValueKind.False or JsonValueKind.True
        ? Value.GetBoolean() : throw Error(Path, "Expected a boolean.");
    internal byte Byte() => Value.ValueKind == JsonValueKind.Number && Value.TryGetByte(out var value)
        ? value : throw Error(Path, "Expected a byte.");
    internal int Int32() => Value.ValueKind == JsonValueKind.Number && Value.TryGetInt32(out var value)
        ? value : throw Error(Path, "Expected an Int32.");
    internal ulong UInt64() => Value.ValueKind == JsonValueKind.Number && Value.TryGetUInt64(out var value)
        ? value : throw Error(Path, "Expected a UInt64.");
    internal decimal Decimal() => Value.ValueKind == JsonValueKind.Number && ExactDecimal.TryParse(Value.GetRawText(), out var value)
        ? value : throw Error(Path, "Expected an exact decimal.");
}
