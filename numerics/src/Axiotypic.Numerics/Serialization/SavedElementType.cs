// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics.Serialization;

/// <summary>One of the 12 element types that a saved array can have.</summary>
internal abstract class SavedElementType
{
    public static readonly SavedElementType Float16 = new SavedElementType<Half>("F16");
    public static readonly SavedElementType Float32 = new SavedElementType<float>("F32");
    public static readonly SavedElementType Float64 = new SavedElementType<double>("F64");
    public static readonly SavedElementType Int8 = new SavedElementType<sbyte>("I8");
    public static readonly SavedElementType Int16 = new SavedElementType<short>("I16");
    public static readonly SavedElementType Int32 = new SavedElementType<int>("I32");
    public static readonly SavedElementType Int64 = new SavedElementType<long>("I64");
    public static readonly SavedElementType UInt8 = new SavedElementType<byte>("U8");
    public static readonly SavedElementType UInt16 = new SavedElementType<ushort>("U16");
    public static readonly SavedElementType UInt32 = new SavedElementType<uint>("U32");
    public static readonly SavedElementType UInt64 = new SavedElementType<ulong>("U64");
    public static readonly SavedElementType Bool = new SavedElementType<bool>("BOOL");

    // The closed list. A file can only name one of these, and never a .NET type.
    public static IReadOnlyList<SavedElementType> All { get; } =
        [Float16, Float32, Float64, Int8, Int16, Int32, Int64, UInt8, UInt16, UInt32, UInt64, Bool];

    private protected SavedElementType(string name, int size) => (Name, Size) = (name, size);

    /// <summary>Gets the name in the header.</summary>
    public string Name { get; }

    /// <summary>Gets the number of bytes in one value.</summary>
    public int Size { get; }

    /// <summary>Finds the type with a name, or returns null.</summary>
    public static SavedElementType? Find(string name) => All.FirstOrDefault(type => type.Name == name);

    /// <summary>Gets the type that stores <typeparamref name="T"/>.</summary>
    public static SavedElementType Of<T>() where T : unmanaged =>
        All.FirstOrDefault(type => type is SavedElementType<T>)
            ?? throw new ArgumentException($"{typeof(T).Name} is not an element type of saved arrays.");

    /// <summary>Reads the values of one array.</summary>
    public abstract SavedArray Read(SavedFileInput input, string name, int[] shape, int count);

    /// <summary>Reverses the bytes of each value, to change between the two byte orders.</summary>
    public static void ReverseBytes(Span<byte> bytes, int size)
    {
        // SAFETY: every type is unmanaged, any bytes are a valid integer, and no view outlives this method.
        unsafe
        {
            switch (size)
            {
                case 1:
                    break;
                case 2:
                    var words = MemoryMarshal.Cast<byte, ushort>(bytes);
                    BinaryPrimitives.ReverseEndianness(words, words);
                    break;
                case 4:
                    var doubleWords = MemoryMarshal.Cast<byte, uint>(bytes);
                    BinaryPrimitives.ReverseEndianness(doubleWords, doubleWords);
                    break;
                case 8:
                    var quadWords = MemoryMarshal.Cast<byte, ulong>(bytes);
                    BinaryPrimitives.ReverseEndianness(quadWords, quadWords);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(size));
            }
        }
    }
}

internal sealed class SavedElementType<T>(string name) : SavedElementType(name, Unsafe.SizeOf<T>()) where T : unmanaged
{
    public override SavedArray Read(SavedFileInput input, string name, int[] shape, int count) =>
        new SavedArray<T>(name, this, shape, input.ReadValues<T>(count, name));
}
