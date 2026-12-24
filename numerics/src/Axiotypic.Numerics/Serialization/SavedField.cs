// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Unicode;

namespace Axiotypic.Numerics.Serialization;

/// <summary>A JSON value in a saved file and its place, with strict checks that name both in an error.</summary>
internal readonly struct SavedField(JsonElement value, SavedPath path, int index = -1, string? member = null)
{
    public JsonElement Value { get; } = value;

    /// <summary>Gets the place of the value, such as <c>$.content.inputs[1].name</c>.</summary>
    /// <remarks>Each call builds the text, so use it only for an error.</remarks>
    public string Path => Place.ToString();

    // An array item, or a field in one, needs no object of its own until something below it needs a place.
    private SavedPath Place => index < 0 ? path : new SavedPath(path, index, member);

    /// <summary>Parses one strict UTF-8 JSON object. It checks the encoding and the depth before it stores any values.</summary>
    /// <param name="json">The text, which the result does not keep.</param>
    /// <param name="maxDepth">The maximum number of nested objects and arrays.</param>
    /// <param name="root">The start of every path below this object.</param>
    /// <param name="place">The name of the text in an error.</param>
    public static SavedField Parse(ReadOnlySpan<byte> json, int maxDepth, string root, string place)
    {
        if (!Utf8.IsValid(json))
        {
            throw SavedFileError.Load(SavedFileError.InvalidText, $"The text of {place} is not valid UTF-8.");
        }

        if (!json.StartsWith("{"u8))
        {
            throw SavedFileError.Load(SavedFileError.InvalidJson, $"The text of {place} does not start with '{{'.");
        }

        try
        {
            // The parser reports too much depth and bad syntax in the same way, so measure the depth first.
            var reader = new Utf8JsonReader(json, new JsonReaderOptions { MaxDepth = maxDepth + 1 });
            while (reader.Read())
            {
                if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray &&
                    reader.CurrentDepth >= maxDepth)
                {
                    throw SavedFileError.Load(SavedFileError.LimitExceeded, $"Values in {place} are nested too deeply.");
                }
            }

            return new SavedField(JsonElement.Parse(json, new JsonDocumentOptions { MaxDepth = maxDepth }), new SavedPath(root));
        }
        catch (JsonException ex)
        {
            // The parser's own message can quote the text.
            throw SavedFileError.Load(SavedFileError.InvalidJson, FormattableString.Invariant(
                $"The text of {place} is not valid JSON at line {ex.LineNumber + 1}, byte {ex.BytePositionInLine + 1}."));
        }
    }

    public FormatException Invalid(string expected) =>
        SavedFileError.Load(SavedFileError.InvalidValue, $"Expected {expected} at {Path}.");

    public SavedField At(int item) => At(Value[item], item);

    /// <summary>Wraps an item that the caller has already read, as when it enumerates a long array.</summary>
    public SavedField At(JsonElement item, int position) => new(item, Place, position);

    public SavedField Required(string name) => Optional(name)
        ?? throw SavedFileError.Load(SavedFileError.MissingField, $"The field '{name}' is missing at {Path}.");

    public SavedField? Optional(string name)
    {
        CheckKind(JsonValueKind.Object, "an object");
        JsonElement field;
        try
        {
            if (!Value.TryGetProperty(name, out field))
            {
                return null;
            }
        }
        catch (InvalidOperationException)
        {
            throw InvalidName();
        }

        return Member(name, field);
    }

    /// <summary>Lists the fields of an object in file order.</summary>
    public IEnumerable<(string Name, SavedField Field)> Members()
    {
        CheckKind(JsonValueKind.Object, "an object");
        foreach (var property in Value.EnumerateObject())
        {
            var name = NameOf(property);
            yield return (name, Member(SafeName(name), property.Value));
        }
    }

    /// <summary>Rejects an unknown, repeated or null field. <see cref="Required"/> rejects a missing one.</summary>
    public void CheckObject(params ReadOnlySpan<string> allowed)
    {
        CheckKind(JsonValueKind.Object, "an object");
        ArgumentOutOfRangeException.ThrowIfGreaterThan(allowed.Length, 64, nameof(allowed));
        var seen = 0UL;
        foreach (var property in Value.EnumerateObject())
        {
            var name = NameOf(property);
            var position = allowed.IndexOf(name);
            if (position < 0)
            {
                throw SavedFileError.Load(SavedFileError.UnknownField, $"Unknown field '{SafeName(name)}' at {Path}.");
            }

            var bit = 1UL << position;
            if ((seen & bit) != 0)
            {
                throw SavedFileError.Load(SavedFileError.RepeatedField, $"Repeated field '{name}' at {Path}.");
            }

            if (property.Value.ValueKind == JsonValueKind.Null)
            {
                throw Member(name, property.Value).Invalid("a value that is not null");
            }

            seen |= bit;
        }
    }

    /// <summary>Checks that the value is an array and gets its length.</summary>
    public int Count()
    {
        CheckKind(JsonValueKind.Array, "an array");
        return Value.GetArrayLength();
    }

    /// <summary>Reads each item of an array, in time that is in proportion to its length.</summary>
    public T[] Items<T>(Func<SavedField, T> read)
    {
        var items = new T[Count()];

        // Make the place once. At would make it again for each item of an array that is itself an item.
        var place = Place;
        var position = 0;
        foreach (var item in Value.EnumerateArray())
        {
            items[position] = read(new SavedField(item, place, position));
            position++;
        }

        return items;
    }

    public string Text()
    {
        CheckKind(JsonValueKind.String, "text");
        try
        {
            return Value.GetString()!;
        }
        catch (InvalidOperationException)
        {
            throw SavedFileError.Load(SavedFileError.InvalidText, $"The text at {Path} is not valid Unicode.");
        }
    }

    public string NonblankText()
    {
        var text = Text();
        return string.IsNullOrWhiteSpace(text) ? throw Invalid("text that is not blank") : text;
    }

    public bool Boolean() => Value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw Invalid("true or false"),
    };

    /// <summary>Reads a number that has no fraction or exponent and fits in <typeparamref name="T"/>.</summary>
    public T Integer<T>() where T : struct, IBinaryInteger<T> =>
        Value.ValueKind == JsonValueKind.Number && T.TryParse(
            JsonMarshal.GetRawUtf8Value(Value), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw Invalid($"a whole number that fits in {typeof(T).Name}");

    /// <summary>Reads a finite number. A number that is too large for a double is an error, not infinity.</summary>
    public double FiniteNumber() =>
        Value.ValueKind == JsonValueKind.Number && Value.TryGetDouble(out var number) && double.IsFinite(number)
            ? number
            : throw Invalid("a finite number");

    /// <summary>Reads a number that may also be the text <c>NaN</c>, <c>Infinity</c> or <c>-Infinity</c>.</summary>
    public double Number() => Value.ValueKind != JsonValueKind.String ? FiniteNumber() : Text() switch
    {
        SavedJson.NaN => double.NaN,
        SavedJson.PositiveInfinity => double.PositiveInfinity,
        SavedJson.NegativeInfinity => double.NegativeInfinity,
        _ => throw Invalid("a number"),
    };

    /// <summary>Reads the array name in an object of the form <c>{ "array": "name" }</c>.</summary>
    public string ArrayName()
    {
        CheckObject(SavedJson.ArrayField);
        return Required(SavedJson.ArrayField).Text();
    }

    private SavedField Member(string name, JsonElement field) => index >= 0 && member is null
        ? new SavedField(field, path, index, name)
        : new SavedField(field, new SavedPath(Place, -1, name));

    private void CheckKind(JsonValueKind kind, string expected)
    {
        if (Value.ValueKind != kind)
        {
            throw Invalid(expected);
        }
    }

    private string NameOf(JsonProperty property)
    {
        try
        {
            return property.Name;
        }
        catch (InvalidOperationException)
        {
            throw InvalidName();
        }
    }

    private FormatException InvalidName() =>
        SavedFileError.Load(SavedFileError.InvalidText, $"A field name at {Path} is not valid Unicode.");

    // An unknown name comes from the file. Do not let it add lines or long text to a log.
    private static string SafeName(string name) => SavedArray.IsName(name) ? name : "?";
}
