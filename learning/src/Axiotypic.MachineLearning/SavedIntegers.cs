// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>Saves integers of any size as the arrays that the rules for saved files describe.</summary>
/// <remarks>One array holds the bytes, two's complement and little-endian. The other gives where each integer starts.</remarks>
internal static class SavedIntegers
{
    private const string StartsSuffix = ".starts";

    public static void Write(StepWriter writer, string field, string name, BigInteger[] values)
    {
        var starts = new long[values.Length];
        var length = 0L;
        for (var i = 0; i < values.Length; i++)
        {
            starts[i] = length;
            length += values[i].GetByteCount();
        }

        if (length > Array.MaxLength)
        {
            throw SavedFileError.Save(SavedFileError.LimitExceeded, "The exact numbers of the ridge step are too long.");
        }

        var bytes = new byte[length];
        for (var i = 0; i < values.Length; i++)
        {
            _ = values[i].TryWriteBytes(bytes.AsSpan((int)starts[i]), out _);
        }

        writer.Json.WriteStartObject(field);
        writer.WriteArray("starts", name + StartsSuffix, starts);
        writer.WriteArray("bytes", name, bytes);
        writer.Json.WriteEndObject();
    }

    /// <summary>Reads integers of at most <paramref name="maxBits"/> bits.</summary>
    /// <param name="file">The file that holds the arrays.</param>
    /// <param name="field">The object that <see cref="Write"/> wrote.</param>
    /// <param name="count">The number of integers, or null to take it from the array of starts.</param>
    /// <param name="maxBits">The most bits that a fit can give one of them.</param>
    public static BigInteger[] Read(SavedFile file, SavedField field, int? count, long maxBits)
    {
        field.CheckObject("starts", "bytes");
        var (startField, byteField) = (field.Required("starts"), field.Required("bytes"));
        var starts = file.Values<long>(startField, count ?? file.Array(startField).Count).Span;
        var bytes = file.Values<byte>(byteField, file.Array(byteField).Count).Span;
        var values = new BigInteger[starts.Length];
        if (starts[0] != 0)
        {
            throw startField.Invalid("a first start of 0");
        }

        for (var i = 0; i < values.Length; i++)
        {
            var end = i + 1 < starts.Length ? starts[i + 1] : bytes.Length;
            if (end <= starts[i] || end > bytes.Length)
            {
                throw startField.Invalid("increasing positions inside the bytes");
            }

            // The sign needs one more bit.
            var length = (int)(end - starts[i]);
            if (length > maxBits / 8 + 1)
            {
                throw SavedFileError.Load(SavedFileError.LimitExceeded, $"An integer at {field.Path} is too long.");
            }

            values[i] = new BigInteger(bytes.Slice((int)starts[i], length));
        }

        return values;
    }

    /// <summary>Reads zeros and odd integers, each times a power of two.</summary>
    /// <param name="file">The file that holds the arrays.</param>
    /// <param name="field">The integers.</param>
    /// <param name="exponentField">One power for each integer.</param>
    /// <param name="count">The number of values.</param>
    /// <param name="maxBits">The lowest and highest bit of each value lie at most this far from the unit bit.</param>
    public static ExactProductSum[] ReadScaled(SavedFile file, SavedField field, SavedField exponentField, int count,
        long maxBits)
    {
        var exponents = file.Values<int>(exponentField, count).Span;
        var integers = Read(file, field, count, 2 * maxBits);
        var values = new ExactProductSum[count];
        for (var i = 0; i < count; i++)
        {
            var (integer, exponent) = (integers[i], exponents[i]);
            if (integer.IsZero ? exponent != 0 : integer.IsEven)
            {
                throw field.Invalid("odd integers, or zeros with no exponent");
            }

            if (exponent < -maxBits || exponent + BigInteger.Abs(integer).GetBitLength() > maxBits)
            {
                throw SavedFileError.Load(SavedFileError.LimitExceeded, $"An exponent at {exponentField.Path} is out of range.");
            }

            values[i] = ExactProductSum.FromFixedPoint(integer, -exponent);
        }

        return values;
    }
}
