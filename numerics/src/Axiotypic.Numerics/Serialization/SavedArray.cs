// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;

namespace Axiotypic.Numerics.Serialization;

/// <summary>A named block of numbers in a saved file, in row-major order.</summary>
internal abstract class SavedArray
{
    public const int MaxRank = 8;
    private const int MaxNameLength = 200;

    private static readonly SearchValues<char> s_nameCharacters =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789.-_");

    private protected SavedArray(string name, SavedElementType type, int[] shape, int count) =>
        (Name, Type, Shape, Count) = (name, type, shape, count);

    public string Name { get; }

    public SavedElementType Type { get; }

    public IReadOnlyList<int> Shape { get; }

    /// <summary>Gets the number of values, which is the product of <see cref="Shape"/>.</summary>
    public int Count { get; }

    public long ByteLength => (long)Count * Type.Size;

    /// <summary>Describes values to save. The caller must not change them until they are written.</summary>
    public static SavedArray Create<T>(string name, ReadOnlyMemory<T> values, params ReadOnlySpan<int> shape)
        where T : unmanaged
    {
        if (!IsName(name) ||
            name is SavedFileHeader.ManifestName or SavedFileHeader.ChecksumName or SavedFileHeader.MetadataName)
        {
            throw new ArgumentException("Use 1 to 200 ASCII letters, digits, '.', '-' and '_', and no reserved name.",
                nameof(name));
        }

        if (shape.Length is 0 or > MaxRank || CountOf(shape) != values.Length)
        {
            throw new ArgumentException("Supply one to eight positive dimensions that match the values.", nameof(shape));
        }

        return new SavedArray<T>(name, SavedElementType.Of<T>(), shape.ToArray(), values);
    }

    public static bool IsName(string name) =>
        name.Length is > 0 and <= MaxNameLength && !name.AsSpan().ContainsAnyExcept(s_nameCharacters);

    /// <summary>Multiplies the dimensions, or returns -1 if one is not positive or no .NET array is that long.</summary>
    public static int CountOf(ReadOnlySpan<int> shape)
    {
        // Each factor is below 2^31 and so is each earlier product, so a long holds the next one.
        var count = 1L;
        foreach (var length in shape)
        {
            count *= length;
            if (length <= 0 || count > Array.MaxLength)
            {
                return -1;
            }
        }

        return (int)count;
    }

    public abstract void Write(SavedFileOutput output);
}

internal sealed class SavedArray<T>(string name, SavedElementType type, int[] shape, ReadOnlyMemory<T> values)
    : SavedArray(name, type, shape, values.Length) where T : unmanaged
{
    public ReadOnlyMemory<T> Values { get; } = values;

    public override void Write(SavedFileOutput output) => output.WriteValues(Values.Span);
}
