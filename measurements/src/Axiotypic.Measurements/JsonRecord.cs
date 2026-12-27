// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Measurements;

// Scan each object once and reuse the field slots for the next object in the array.
internal sealed class JsonRecord(params string[] names)
{
    private readonly JsonElement[] values = new JsonElement[names.Length];
    private JsonField current;

    /// <summary>Moves to an object, and rejects an unknown, repeated or null field.</summary>
    internal void Read(JsonField item)
    {
        Array.Clear(values);
        item.CheckObject(names, values);
        current = item;
    }

    internal JsonField Required(string name) => Optional(name) ?? throw current.Missing(name);

    internal JsonField? Optional(string name)
    {
        var value = values[Array.IndexOf(names, name)];
        return value.ValueKind == JsonValueKind.Undefined ? null : current.Member(name, value);
    }
}
