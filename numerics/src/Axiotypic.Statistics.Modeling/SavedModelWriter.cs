// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Writes the fields of a fit or a predictor and collects its arrays.</summary>
internal readonly struct SavedModelWriter
{
    private readonly List<SavedArray> _arrays;

    private SavedModelWriter(Utf8JsonWriter json, List<SavedArray> arrays) => (Json, _arrays) = (json, arrays);

    public Utf8JsonWriter Json { get; }

    /// <summary>Writes one file. The callback writes the fields after the version.</summary>
    public static void Save(Stream destination, SavedFormat format, SavedTrainingData trainingData, SavedFileLimits limits,
        Action<SavedModelWriter> write)
    {
        var content = new ArrayBufferWriter<byte>();
        var arrays = new List<SavedArray>();
        using (var json = new Utf8JsonWriter(content, SavedJson.Options))
        {
            json.WriteStartObject();
            format.Write(json);
            write(new SavedModelWriter(json, arrays));
            json.WriteEndObject();
        }

        SavedFile.Write(destination, format, trainingData, writer => writer.WriteRawValue(content.WrittenSpan), arrays, limits);
    }

    /// <summary>Writes a reference to an array, which is written after the text.</summary>
    public void WriteArray<T>(string field, string name, ReadOnlyMemory<T> values, params ReadOnlySpan<int> shape)
        where T : unmanaged
    {
        SavedJson.WriteReference(Json, field, name);
        _arrays.Add(SavedArray.Create(name, values, shape));
    }

    /// <summary>Writes a reference to an array that the reader accepts only if every value is finite.</summary>
    public void WriteFiniteArray(string field, string name, ReadOnlyMemory<double> values, params ReadOnlySpan<int> shape)
    {
        if (!VectorKernels.AllFinite(values.Span))
        {
            throw SavedFileError.Save(SavedFileError.InvalidValue, $"The array '{name}' must be finite.");
        }

        WriteArray(field, name, values, shape);
    }
}
