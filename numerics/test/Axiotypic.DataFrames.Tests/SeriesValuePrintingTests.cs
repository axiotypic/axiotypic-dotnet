// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// What <c>Console.WriteLine</c> prints for a <see cref="SeriesValue"/>. The text was recorded before the frames could print,
/// and programs may depend on it, so no culture may change it.
/// </summary>
public sealed class SeriesValuePrintingTests
{
    private static readonly DateTime s_date = new(2024, 2, 29, 13, 45, 30, DateTimeKind.Utc);
    private static readonly DateTimeOffset s_instant = new(2024, 2, 29, 13, 45, 30, TimeSpan.Zero);
    private static readonly DateTime64 s_date64 = new(1_709_214_330_250L);

    /// <summary>At least one value of every data type and the text of each. The missing values are included.</summary>
    internal static readonly (SeriesValue Value, string Text)[] Recorded =
    [
        ((sbyte)-12, "-12"),
        ((short)-1234, "-1234"),
        (-1234567, "-1234567"),
        (long.MinValue, "-9223372036854775808"),
        (Int128.MinValue, "-170141183460469231731687303715884105728"),
        ((byte)255, "255"),
        ((ushort)65535, "65535"),
        (uint.MaxValue, "4294967295"),
        (ulong.MaxValue, "18446744073709551615"),
        (UInt128.MaxValue, "340282366920938463463374607431768211455"),
        ((Half)(-1.5), "-1.5"),
        (-1234.5f, "-1234.5"),
        (-1234.5678, "-1234.5678"),
        (1E-20, "1E-20"),
        (double.NaN, "NaN"),
        (double.NegativeInfinity, "-Infinity"),
        (-1234.50m, "-1234.50"),
        ('x', "x"),
        (true, "True"),
        ("1.234", "1.234"),
        (SeriesValue.FromString(null!), "NULL"),
        (new DateOnly(2024, 2, 29), "2024-02-29"),
        (s_date, "02/29/2024 13:45:30"),
        (s_instant, "02/29/2024 13:45:30 +00:00"),
        (s_date64, "2024-02-29T13:45:30.250Z"),
        ((NaInt<sbyte>)(-12), "-12"),
        ((NaInt<short>)(-1234), "-1234"),
        ((NaInt<int>)(-1234567), "-1234567"),
        ((NaInt<long>)long.MinValue, "-9223372036854775808"),
        ((NaInt<Int128>)Int128.MinValue, "-170141183460469231731687303715884105728"),
        ((NaInt<byte>)254, "254"),
        ((NaInt<ushort>)65534, "65534"),
        ((NaInt<uint>)(uint.MaxValue - 1), "4294967294"),
        ((NaInt<ulong>)(ulong.MaxValue - 1), "18446744073709551614"),
        ((NaInt<UInt128>)(UInt128.MaxValue - 1), "340282366920938463463374607431768211454"),
        ((NaFloat<Half>)(Half)(-1.5), "-1.5"),
        ((NaFloat<float>)(-1234.5f), "-1234.5"),
        ((NaFloat<double>)(-1234.5678), "-1234.5678"),
        ((NaFloat<double>)double.NaN, "NA"),
        ((NaValue<decimal>)(-1234.50m), "-1234.50"),
        ((NaValue<char>)'x', "x"),
        ((NaValue<bool>)true, "True"),
        ((NaValue<string>)"1.234", "1.234"),
        ((NaValue<DateOnly>)new DateOnly(2024, 2, 29), "2024-02-29"),
        ((NaValue<DateTime>)s_date, "02/29/2024 13:45:30"),
        ((NaValue<DateTimeOffset>)s_instant, "02/29/2024 13:45:30 +00:00"),
        ((NaInt<DateTime64>)s_date64, "2024-02-29T13:45:30.250Z"),
        (NaInt<sbyte>.Na, "NA"),
        (NaInt<short>.Na, "NA"),
        (NaInt<int>.Na, "NA"),
        (NaInt<long>.Na, "NA"),
        (NaInt<Int128>.Na, "NA"),
        (NaInt<byte>.Na, "NA"),
        (NaInt<ushort>.Na, "NA"),
        (NaInt<uint>.Na, "NA"),
        (NaInt<ulong>.Na, "NA"),
        (NaInt<UInt128>.Na, "NA"),
        (NaFloat<Half>.Na, "NA"),
        (NaFloat<float>.Na, "NA"),
        (NaFloat<double>.Na, "NA"),
        (NaValue<decimal>.Na, "NA"),
        (NaValue<char>.Na, "NA"),
        (NaValue<bool>.Na, "NA"),
        (NaValue<string>.Na, "NA"),
        (NaValue<DateOnly>.Na, "NA"),
        (NaValue<DateTime>.Na, "NA"),
        (NaValue<DateTimeOffset>.Na, "NA"),
        (NaInt<DateTime64>.Na, "NA"),
    ];

    [Theory]
    [InlineData("")]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void PrintsTheSameTextInEveryCulture(string culture)
    {
        Assert.Equal(Enum.GetValues<SeriesDataType>(), Recorded.Select(sample => sample.Value.DataType).Distinct().Order());

        foreach (var (value, text) in Recorded)
        {
            Assert.Equal($"{value.DataType} {text}", $"{value.DataType} {Printed(value, culture)}");
        }
    }

    /// <summary>
    /// What <c>Console.WriteLine(value)</c> prints. The console passes the value as an object, and its writer has no culture of
    /// its own, so a value that takes one gets the culture of the machine.
    /// </summary>
    internal static string Printed(object value, string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
#pragma warning disable CA1305 // The point is what happens when nobody gives a culture.
            using var output = new StringWriter { NewLine = "" };
#pragma warning restore CA1305
            output.WriteLine(value);
            return output.ToString();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
