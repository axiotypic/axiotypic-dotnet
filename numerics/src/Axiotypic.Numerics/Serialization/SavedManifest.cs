// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>The checked JSON part of a saved file.</summary>
internal sealed class SavedManifest
{
    private const string TrainingDataField = "trainingData";
    private const string ContentField = "content";

    private SavedManifest(SavedTrainingData trainingData, SavedField content) =>
        (TrainingData, Content) = (trainingData, content);

    public SavedTrainingData TrainingData { get; }

    public SavedField Content { get; }

    /// <summary>Checks the two top fields, the format, the version and every reference to an array.</summary>
    public static SavedManifest Parse(ReadOnlySpan<byte> json, SavedFormat format, IEnumerable<string> arrays,
        SavedFileLimits limits)
    {
        var root = SavedField.Parse(json, limits.MaxDepth, "$", "the manifest");
        var content = root.Required(ContentField);
        _ = format.Check(content);
        var trainingData = ReadTrainingData(root);
        CheckReferences(content, new HashSet<string>(arrays, StringComparer.Ordinal));
        return new SavedManifest(trainingData, content);
    }

    /// <summary>Reads the format, the version and the top fields, whether or not this library knows the format.</summary>
    /// <remarks>It does not check the references to arrays or the other fields of the content.</remarks>
    public static (string Format, int Version, SavedTrainingData TrainingData) Describe(ReadOnlySpan<byte> json,
        SavedFileLimits limits)
    {
        var root = SavedField.Parse(json, limits.MaxDepth, "$", "the manifest");
        var (format, version) = SavedFormat.Read(root.Required(ContentField));
        return (format, version, ReadTrainingData(root));
    }

    /// <summary>Writes the padded manifest to memory.</summary>
    /// <param name="trainingData">What the file keeps from the training rows.</param>
    /// <param name="writeContent">Writes the content as one JSON object, which starts with its format and version.</param>
    public static ArrayBufferWriter<byte> Write(SavedTrainingData trainingData, Action<Utf8JsonWriter> writeContent)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, SavedJson.Options))
        {
            writer.WriteStartObject();
            writer.WriteString(TrainingDataField, trainingData switch
            {
                SavedTrainingData.None => "none",
                SavedTrainingData.Derived => "derived",
                SavedTrainingData.Rows => "rows",
                _ => throw new ArgumentOutOfRangeException(nameof(trainingData)),
            });
            writer.WritePropertyName(ContentField);
            writeContent(writer);
            writer.WriteEndObject();
        }

        SavedFileHeader.Pad(buffer);
        return buffer;
    }

    private static SavedTrainingData ReadTrainingData(SavedField root)
    {
        root.CheckObject(TrainingDataField, ContentField);
        var field = root.Required(TrainingDataField);
        return field.Text() switch
        {
            "none" => SavedTrainingData.None,
            "derived" => SavedTrainingData.Derived,
            "rows" => SavedTrainingData.Rows,
            _ => throw field.Invalid("none, derived or rows"),
        };
    }

    private static void CheckReferences(SavedField content, HashSet<string> unused)
    {
        Visit(content);
        if (unused.Count != 0)
        {
            throw SavedFileError.Load(SavedFileError.InvalidReference, "The manifest does not use every array exactly once.");
        }

        // The parser has limited the depth of this recursion.
        void Visit(SavedField field)
        {
            if (field.Value.ValueKind == JsonValueKind.Object)
            {
                if (field.Optional(SavedJson.ArrayField) is not null)
                {
                    if (!unused.Remove(field.ArrayName()))
                    {
                        throw SavedFileError.Load(SavedFileError.InvalidReference,
                            $"The array at {field.Path} does not exist or is used twice.");
                    }

                    return;
                }

                foreach (var (_, child) in field.Members())
                {
                    Visit(child);
                }
            }
            else if (field.Value.ValueKind == JsonValueKind.Array)
            {
                var index = 0;
                foreach (var item in field.Value.EnumerateArray())
                {
                    if (item.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                    {
                        Visit(field.At(item, index));
                    }

                    index++;
                }
            }
        }
    }
}
