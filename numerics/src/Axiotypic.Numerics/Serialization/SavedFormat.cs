// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>The name and newest version of the object in a file, and the element types that its arrays may use.</summary>
internal sealed class SavedFormat(string name, int version, params SavedElementType[] elementTypes)
{
    public string Name { get; } = name;

    public int Version { get; } = version;

    public bool Uses(SavedElementType type) => Array.IndexOf(elementTypes, type) >= 0;

    /// <summary>Checks the format and version of an object before any of its other fields.</summary>
    /// <returns>The version, from 1 to <see cref="Version"/>.</returns>
    public int Check(SavedField content)
    {
        var name = content.Required("format");
        if (name.Text() != Name)
        {
            throw SavedFileError.Load(SavedFileError.UnknownFormat, $"Expected '{Name}' at {name.Path}.");
        }

        var field = content.Required("version");
        return ReadVersion(field) is { } number && number <= Version
            ? number
            : throw SavedFileError.Load(SavedFileError.UnknownVersion,
                $"This library reads '{Name}' up to version {Version}. See {field.Path}.");
    }

    /// <summary>Reads the format and version of an object, whether or not this library knows them.</summary>
    public static (string Name, int Version) Read(SavedField content)
    {
        // The parser keeps the last of two fields with one name. Another tool could read the first one.
        foreach (var name in new[] { "format", "version" })
        {
            if (content.Members().Count(member => member.Name == name) > 1)
            {
                throw SavedFileError.Load(SavedFileError.RepeatedField, $"Repeated field '{name}' at {content.Path}.");
            }
        }

        var format = content.Required("format").Text();
        var field = content.Required("version");
        return (format, ReadVersion(field) ?? throw SavedFileError.Load(SavedFileError.UnknownVersion,
            $"A version is a whole number from 1. See {field.Path}."));
    }

    /// <summary>Writes the two fields that start the object.</summary>
    public void Write(Utf8JsonWriter writer)
    {
        writer.WriteString("format", Name);
        writer.WriteNumber("version", Version);
    }

    // Gets null for a number that cannot be a version, such as 0 or 1.5.
    private static int? ReadVersion(SavedField field) => field.Value.ValueKind != JsonValueKind.Number
        ? throw field.Invalid("a version number")
        : field.Value.TryGetInt32(out var number) && number >= 1 ? number : null;
}
