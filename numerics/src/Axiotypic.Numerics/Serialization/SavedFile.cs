// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>The shared reader and writer for saved models. See <c>docs/saved-files.md</c> for the rules.</summary>
/// <remarks>
/// A file is a header, a JSON manifest, the model's arrays and a checksum, in the safetensors layout. This type checks
/// everything that does not depend on the format of the content. The format reads its own fields from
/// <see cref="Content"/> and its arrays with <see cref="Values{T}"/>.
/// </remarks>
internal sealed class SavedFile
{
    private readonly SavedManifest _manifest;
    private readonly Dictionary<string, SavedArray> _arrays;

    private SavedFile(SavedManifest manifest, Dictionary<string, SavedArray> arrays) =>
        (_manifest, _arrays) = (manifest, arrays);

    /// <summary>Gets what the file says it keeps from the training rows.</summary>
    public SavedTrainingData TrainingData => _manifest.TrainingData;

    /// <summary>Gets the saved object. Its format and version are already checked, and its other fields are not.</summary>
    public SavedField Content => _manifest.Content;

    /// <summary>Writes one complete file and leaves the stream open.</summary>
    /// <param name="destination">Receives nothing until every check has passed.</param>
    /// <param name="format">The format of the content.</param>
    /// <param name="trainingData">What the file keeps from the training rows.</param>
    /// <param name="writeContent">Writes the content as one JSON object. It must refer to each array exactly once.</param>
    /// <param name="arrays">The model's arrays in any order.</param>
    /// <param name="limits">The limits that the file must meet.</param>
    /// <exception cref="NotSupportedException">The content cannot be saved within the limits.</exception>
    public static void Write(Stream destination, SavedFormat format, SavedTrainingData trainingData,
        Action<Utf8JsonWriter> writeContent, IReadOnlyCollection<SavedArray> arrays, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (arrays.Select(array => array.Name).Distinct(StringComparer.Ordinal).Count() != arrays.Count)
        {
            throw new ArgumentException("Give each array its own name.", nameof(arrays));
        }

        // Sorting is stable, so arrays with values of one size keep the caller's order.
        var ordered = arrays.OrderByDescending(array => array.Type.Size).ToArray();
        var manifest = SavedManifest.Write(trainingData, writeContent).WrittenMemory;
        Limit(manifest.Length <= limits.MaxManifestBytes, "The manifest is too long.");
        Limit(ordered.Length + 2L <= limits.MaxArrays, "There are too many arrays.");
        var header = SavedFileHeader.Write(manifest.Length, ordered).WrittenMemory;
        Limit(header.Length <= limits.MaxHeaderBytes, "The header is too long.");
        try
        {
            // Read both parts back with the reader's own checks, so that a file that saves also loads.
            var parsed = SavedFileHeader.Parse(header.Span, limits);
            parsed.CheckTypes(format);
            Limit(parsed.FileLength <= limits.MaxFileBytes, "The file is too long.");
            _ = SavedManifest.Parse(manifest.Span, format, ordered.Select(array => array.Name), limits);
        }
        catch (FormatException ex)
        {
            throw new NotSupportedException(ex.Message, ex);
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var output = new SavedFileOutput(destination, hash);
        output.WriteLength(header.Length);
        output.WriteBytes(header.Span);
        output.WriteBytes(manifest.Span);
        foreach (var array in ordered)
        {
            array.Write(output);
        }

        output.WriteHash();

        static void Limit(bool met, string message)
        {
            if (!met)
            {
                throw SavedFileError.Save(SavedFileError.LimitExceeded, message);
            }
        }
    }

    /// <summary>Reads one complete file from the current position to the end of the stream, and leaves the stream open.</summary>
    /// <remarks>It checks every length before it allocates memory for it, and the checksum before it returns.</remarks>
    /// <exception cref="FormatException">The file is damaged, unknown or larger than a limit.</exception>
    public static SavedFile Read(Stream source, SavedFormat format, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var input = new SavedFileInput(source, hash);

        // 1 to 3. The header, every array in it and the exact length of the file.
        var header = ReadHeader(input, ReadHeaderLength(input, limits), limits);

        // 4. The manifest, including the format, its version and every reference to an array. Then the types of the
        //    arrays, because another format or version can use other types.
        var manifest = SavedManifest.Parse(input.ReadValues<byte>(header.ManifestLength, SavedFileHeader.ManifestName),
            format, header.Arrays.Select(array => array.Name), limits);
        header.CheckTypes(format);

        // 5. The arrays.
        var arrays = new Dictionary<string, SavedArray>(StringComparer.Ordinal);
        foreach (var entry in header.Arrays)
        {
            arrays.Add(entry.Name, entry.Read(input));
        }

        // 6. The checksum. The caller then applies the rules of the format.
        input.CheckHash();
        input.CheckEnd();
        return new SavedFile(manifest, arrays);
    }

    /// <summary>Reads what a file of any format says about itself, and leaves the stream open after the manifest.</summary>
    /// <remarks>It makes the checks of <see cref="Read"/> up to the manifest, except those that need a format.</remarks>
    /// <exception cref="FormatException">The header or the manifest is damaged, or the file is larger than a limit.</exception>
    public static SavedFileInfo Describe(Stream source, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var input = new SavedFileInput(source, hash);
        var headerLength = ReadHeaderLength(input, limits);
        Span<byte> start = stackalloc byte[SavedFileHeader.Alignment];
        BinaryPrimitives.WriteUInt64LittleEndian(start, headerLength);

        // An analysis plan or a public report is JSON with no header. Its text has no zero bytes, but the last byte of a
        // header length that is within any limit is zero.
        if (start[0] == '{' && start[^1] != 0)
        {
            var text = input.ReadText(start, (int)Math.Min(limits.MaxManifestBytes, limits.MaxFileBytes));
            var (textFormat, textVersion) = SavedFormat.Read(SavedField.Parse(text, limits.MaxDepth, "$", "the file"));
            return new SavedFileInfo(textFormat, textVersion, trainingData: null, text.Length);
        }

        var header = ReadHeader(input, headerLength, limits);
        var (format, version, trainingData) = SavedManifest.Describe(
            input.ReadValues<byte>(header.ManifestLength, SavedFileHeader.ManifestName), limits);
        return new SavedFileInfo(format, version, trainingData, header.FileLength);
    }

    /// <summary>Gets the array that a field refers to, whatever its type and shape.</summary>
    public SavedArray Array(SavedField reference) => _arrays[reference.ArrayName()];

    /// <summary>Gets the values that a field refers to, and checks their type and shape.</summary>
    public ReadOnlyMemory<T> Values<T>(SavedField reference, params ReadOnlySpan<int> shape) where T : unmanaged
    {
        var array = Array(reference);
        if (array is not SavedArray<T> typed)
        {
            throw SavedFileError.Load(SavedFileError.UnknownType, $"The array at {reference.Path} has the wrong element type.");
        }

        return array.Shape.SequenceEqual(shape.ToArray())
            ? typed.Values
            : throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"The array at {reference.Path} has the wrong shape.");
    }

    private static ulong ReadHeaderLength(SavedFileInput input, SavedFileLimits limits)
    {
        input.CheckLength(SavedFileHeader.Alignment, limits, complete: false);
        return input.ReadValues<ulong>(1, "header length")[0];
    }

    private static SavedFileHeader ReadHeader(SavedFileInput input, ulong length, SavedFileLimits limits)
    {
        if (length > (ulong)limits.MaxHeaderBytes)
        {
            throw SavedFileError.Load(SavedFileError.LimitExceeded, "The header is too long, or this is not a saved model.");
        }

        if (length == 0 || length % SavedFileHeader.Alignment != 0)
        {
            throw SavedFileError.Load(SavedFileError.InvalidLayout, "The length of the header is not a multiple of 8.");
        }

        input.CheckLength(SavedFileHeader.Alignment + (long)length, limits, complete: false);

        // Parse checks the version of the layout before anything else, and then every array. After that the exact length
        // is known, so compare it with the limit and the stream.
        var header = SavedFileHeader.Parse(input.ReadValues<byte>((int)length, "header"), limits);
        input.CheckLength(header.FileLength, limits, complete: true);
        return header;
    }
}
