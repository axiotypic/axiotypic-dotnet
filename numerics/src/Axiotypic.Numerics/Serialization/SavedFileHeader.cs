// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>The checked list of arrays at the start of a saved file.</summary>
internal sealed class SavedFileHeader
{
    public const string ManifestName = "manifest";
    public const string ChecksumName = "sha256";
    public const string MetadataName = "__metadata__";

    // The header length comes first, in 8 bytes. The header and the manifest are padded to multiples of 8.
    public const int Alignment = 8;

    private const string LayoutField = "axiotypic";
    private const string LayoutVersion = "1";

    private SavedFileHeader(int manifestLength, Entry[] arrays, long fileLength) =>
        (ManifestLength, Arrays, FileLength) = (manifestLength, arrays, fileLength);

    public int ManifestLength { get; }

    /// <summary>Gets the model's arrays in file order, without the manifest and the checksum.</summary>
    public IReadOnlyList<Entry> Arrays { get; }

    /// <summary>Gets the length of the whole file in bytes.</summary>
    public long FileLength { get; }

    /// <summary>Checks everything in a header that does not depend on the format of the content.</summary>
    public static SavedFileHeader Parse(ReadOnlySpan<byte> json, SavedFileLimits limits)
    {
        // Root, one array and its shape: nothing in a header is nested more deeply.
        const int depth = 3;
        var root = SavedField.Parse(json, depth, "header", "the header");
        CheckLayoutVersion(root);
        var count = root.Value.GetPropertyCount() - 1;
        if (count > limits.MaxArrays)
        {
            throw SavedFileError.Load(SavedFileError.LimitExceeded, "The header lists too many arrays.");
        }

        var arrays = new Entry[Math.Max(count, 0)];
        var names = new HashSet<string>(StringComparer.Ordinal) { MetadataName };
        var position = 0L;
        var index = 0;
        foreach (var (name, field) in root.Members().Skip(1))
        {
            if (!SavedArray.IsName(name))
            {
                throw SavedFileError.Load(SavedFileError.InvalidLayout,
                    FormattableString.Invariant($"Array {index} of the header has an invalid name."));
            }

            if (!names.Add(name))
            {
                throw SavedFileError.Load(SavedFileError.RepeatedField, $"The header repeats the name '{name}'.");
            }

            arrays[index++] = ReadEntry(name, field, ref position);
        }

        CheckOrder(arrays);
        if (arrays[0].Count > limits.MaxManifestBytes)
        {
            throw SavedFileError.Load(SavedFileError.LimitExceeded, "The manifest is too long.");
        }

        return new SavedFileHeader(arrays[0].Count, arrays[1..^1], Alignment + json.Length + position);
    }

    /// <summary>Checks that a format uses the type of every array.</summary>
    /// <remarks>A reader checks the name and version of the format first. A file of another format, or of a later
    /// version, can have other types, and its reader should say so.</remarks>
    public void CheckTypes(SavedFormat format)
    {
        foreach (var array in Arrays)
        {
            if (!format.Uses(array.Type))
            {
                throw UnknownType(array.Name);
            }
        }
    }

    /// <summary>Writes the padded header for a manifest and for arrays that are already in file order.</summary>
    public static ArrayBufferWriter<byte> Write(int manifestLength, IReadOnlyList<SavedArray> arrays)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            var position = 0L;
            writer.WriteStartObject();
            writer.WriteStartObject(MetadataName);
            writer.WriteString(LayoutField, LayoutVersion);
            writer.WriteEndObject();
            WriteEntry(ManifestName, SavedElementType.UInt8, [manifestLength], manifestLength);
            foreach (var array in arrays)
            {
                WriteEntry(array.Name, array.Type, array.Shape, array.ByteLength);
            }

            WriteEntry(ChecksumName, SavedElementType.UInt8, [SHA256.HashSizeInBytes], SHA256.HashSizeInBytes);
            writer.WriteEndObject();

            void WriteEntry(string name, SavedElementType type, IReadOnlyList<int> shape, long length)
            {
                writer.WriteStartObject(name);
                writer.WriteString("dtype", type.Name);
                writer.WriteStartArray("shape");
                foreach (var dimension in shape)
                {
                    writer.WriteNumberValue(dimension);
                }

                writer.WriteEndArray();
                writer.WriteStartArray("data_offsets");
                writer.WriteNumberValue(position);
                writer.WriteNumberValue(position += length);
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
        }

        Pad(buffer);
        return buffer;
    }

    /// <summary>Adds spaces until the length is a multiple of 8.</summary>
    public static void Pad(ArrayBufferWriter<byte> buffer)
    {
        while (buffer.WrittenCount % Alignment != 0)
        {
            buffer.Write(" "u8);
        }
    }

    private static void CheckLayoutVersion(SavedField root)
    {
        var (name, metadata) = root.Members().FirstOrDefault();
        if (name != MetadataName || metadata.Value.ValueKind != JsonValueKind.Object ||
            metadata.Optional(LayoutField) is not { } version)
        {
            throw SavedFileError.Load(SavedFileError.UnknownFormat, "The header does not mark an Axiotypic file.");
        }

        if (version.Text() != LayoutVersion)
        {
            throw SavedFileError.Load(SavedFileError.UnknownVersion,
                $"This library reads version {LayoutVersion} of the file layout.");
        }

        metadata.CheckObject(LayoutField);
    }

    private static Entry ReadEntry(string name, SavedField field, ref long position)
    {
        field.CheckObject("dtype", "shape", "data_offsets");
        var reserved = name is ManifestName or ChecksumName;
        var type = SavedElementType.Find(field.Required("dtype").Text());
        if (type is null || (reserved && type != SavedElementType.UInt8))
        {
            throw UnknownType(name);
        }

        var dimensions = field.Required("shape");
        var rank = dimensions.Count();
        if (rank is 0 or > SavedArray.MaxRank)
        {
            throw dimensions.Invalid("one to eight dimensions");
        }

        var shape = new int[rank];
        for (var i = 0; i < rank; i++)
        {
            var dimension = dimensions.At(i);
            var length = dimension.Integer<long>();
            if (length < 1)
            {
                throw dimension.Invalid("a positive dimension");
            }

            if (length > Array.MaxLength)
            {
                throw TooManyValues(name);
            }

            shape[i] = (int)length;
        }

        var count = SavedArray.CountOf(shape);
        if (count < 0)
        {
            throw TooManyValues(name);
        }

        var offsets = field.Required("data_offsets");
        if (offsets.Count() != 2)
        {
            throw offsets.Invalid("a start and an end");
        }

        var (start, end) = (offsets.At(0).Integer<long>(), offsets.At(1).Integer<long>());
        if (start != position)
        {
            throw SavedFileError.Load(SavedFileError.InvalidLayout,
                $"The array '{name}' leaves a gap or overlaps the one before it.");
        }

        // One array has less than 2^34 bytes, and a header of less than 2^31 bytes lists fewer than 2^26 arrays,
        // so the sum stays below 2^60.
        position += (long)count * type.Size;
        return end == position
            ? new Entry(name, type, shape, count)
            : throw SavedFileError.Load(SavedFileError.DimensionMismatch,
                $"The shape of the array '{name}' does not match its length.");
    }

    private static void CheckOrder(Entry[] arrays)
    {
        if (arrays.Length < 2 || arrays[0].Name != ManifestName || arrays[^1].Name != ChecksumName)
        {
            throw SavedFileError.Load(SavedFileError.InvalidLayout, "The manifest must come first and the checksum last.");
        }

        if (arrays[0].Shape.Count != 1 || arrays[0].Count % Alignment != 0)
        {
            throw SavedFileError.Load(SavedFileError.InvalidLayout, "The manifest must have one dimension, a multiple of 8.");
        }

        if (arrays[^1].Shape.Count != 1 || arrays[^1].Count != SHA256.HashSizeInBytes)
        {
            throw SavedFileError.Load(SavedFileError.InvalidLayout, "The checksum must have 32 values.");
        }

        // The order by size starts after the manifest.
        for (var i = 2; i < arrays.Length; i++)
        {
            if (arrays[i].Type.Size > arrays[i - 1].Type.Size)
            {
                throw SavedFileError.Load(SavedFileError.InvalidLayout, "Arrays with larger values must come first.");
            }
        }
    }

    private static FormatException UnknownType(string name) =>
        SavedFileError.Load(SavedFileError.UnknownType, $"The array '{name}' has a type that this format does not use.");

    private static FormatException TooManyValues(string name) =>
        SavedFileError.Load(SavedFileError.LimitExceeded, $"The array '{name}' has more values than a .NET array can hold.");

    /// <summary>The checked place and shape of an array.</summary>
    internal sealed record Entry(string Name, SavedElementType Type, int[] ShapeValues, int Count)
    {
        public IReadOnlyList<int> Shape => ShapeValues;

        public SavedArray Read(SavedFileInput input) => Type.Read(input, Name, ShapeValues, Count);
    }
}
