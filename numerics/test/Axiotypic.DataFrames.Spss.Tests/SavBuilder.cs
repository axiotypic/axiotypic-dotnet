// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Axiotypic.DataFrames.Spss.Tests;

// Writes the parts of a file that a test needs, in either byte order. The files in Fixtures come from other programs.
internal sealed class SavBuilder(bool bigEndian = false)
{
    internal const int DateFormat = (20 << 16) | (11 << 8);
    internal const int DateTimeFormat = (22 << 16) | (20 << 8);
    internal const int MonthFormat = (28 << 16) | (8 << 8);

    private readonly List<byte> _records = [];

    internal string Mark { get; init; } = "$FL2";
    internal int Compression { get; init; }
    internal int Weight { get; init; }
    internal int Rows { get; init; } = -1;
    internal string Label { get; init; } = "";

    internal SavBuilder Int32(params ReadOnlySpan<int> values)
    {
        Span<byte> bytes = stackalloc byte[sizeof(int)];
        foreach (int value in values)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes, bigEndian ? BinaryPrimitives.ReverseEndianness(value) : value);
            _records.AddRange(bytes);
        }

        return this;
    }

    internal SavBuilder Double(params ReadOnlySpan<double> values)
    {
        Span<byte> bytes = stackalloc byte[sizeof(double)];
        foreach (double value in values)
        {
            long bits = BitConverter.DoubleToInt64Bits(value);
            BinaryPrimitives.WriteInt64LittleEndian(bytes, bigEndian ? BinaryPrimitives.ReverseEndianness(bits) : bits);
            _records.AddRange(bytes);
        }

        return this;
    }

    internal SavBuilder Bytes(params ReadOnlySpan<byte> bytes)
    {
        _records.AddRange(bytes);
        return this;
    }

    // Pads with spaces to the length.
    internal SavBuilder Text(string text, int length) => Bytes(Encoding.Latin1.GetBytes(text.PadRight(length)));

    // With the empty records that follow a text of more than 8 bytes.
    internal SavBuilder Variable(string name, int width = 0, int format = 0, string? label = null)
    {
        _ = Int32(2, width, label is null ? 0 : 1, 0, format, format).Text(name, 8);
        if (label is not null)
        {
            _ = Int32(label.Length).Text(label, (label.Length + 3) / 4 * 4);
        }

        for (int cell = 1; cell < (width + 7) / 8; cell++)
        {
            _ = Int32(2, -1, 0, 0, 0, 0).Text("", 8);
        }

        return this;
    }

    internal SavBuilder Extension(int subtype, string text) =>
        Int32(7, subtype, 1, text.Length).Bytes(Encoding.Latin1.GetBytes(text));

    internal SavBuilder CharacterCode(int code) => Int32(7, 3, 4, 8, 1, 0, 0, -1, 1, 1, bigEndian ? 1 : 2, code);

    internal SavBuilder EndOfDictionary() => Int32(999, 0);

    internal byte[] ToArray()
    {
        var header = new SavBuilder(bigEndian);
        _ = header.Text(Mark, 4).Text("@(#) A test", 60).Int32(2, 0, Compression, Weight, Rows).Double(100)
            .Text("29 Dec 26", 9).Text("12:00:00", 8).Text(Label, 64).Text("", 3);
        return [.. header._records, .. _records];
    }

    internal SpssDataset Read(SpssOptions? options = null) => Sav.Read(ToArray(), options);
}

internal static class Sav
{
    internal static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    internal static SpssDataset Read(byte[] bytes, SpssOptions? options = null) => SpssFrames.Read(new MemoryStream(bytes), options);

    internal static object?[] Values(SpssDataset data, string name) =>
        Values(data.Frame[name] ?? throw new InvalidOperationException($"The frame has no column '{name}'."));

    // Null for a missing value, and dates as ISO 8601 text.
    internal static object?[] Values(ReadOnlySeries column) => column switch
    {
        ReadOnlySeries<string> texts => [.. texts],
        ReadOnlySeries<double> numbers => [.. numbers.Select(value => double.IsNaN(value) ? null : (object)value)],
        ReadOnlySeries<NaValue<DateOnly>> dates => [.. dates.Select(value =>
            value.IsNa ? null : value.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))],
        ReadOnlySeries<NaValue<DateTime>> moments => [.. moments.Select(value =>
            value.IsNa ? null : value.Value.ToString("yyyy-MM-ddTHH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture))],
        _ => throw new InvalidOperationException($"Column '{column.Name}' has an unexpected type."),
    };
}
