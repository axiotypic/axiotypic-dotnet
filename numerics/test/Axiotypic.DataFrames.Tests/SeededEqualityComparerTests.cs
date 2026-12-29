// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Axiotypic.DataFrames.Serialization;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Tests;

/// <summary>
/// Values chosen to share one public hash code must not share one in the sets and dictionaries that
/// hold values from JSON.
/// </summary>
public class SeededEqualityComparerTests
{
    // Large enough to tell one hash from many, and small enough to build with the default comparer.
    private const int Count = 2_000;

    // A bucket count that a hash set picks. Its multiples share a bucket when a hash is the value itself.
    private const int BucketCount = 36_353;

    private static readonly long[] s_equalHalves = [.. Enumerable.Range(1, Count).Select(EqualHalves)];

    [Fact]
    public void SeriesValuesThatShareADefaultNumericHash_AreSpread()
    {
        AssertSpread(s_equalHalves.Select(SeriesValue.FromInt64));
        AssertSpread(s_equalHalves.Select(static value => SeriesValue.FromFloat64(BitConverter.Int64BitsToDouble(value))));
        AssertSpread(s_equalHalves.Select(static value => SeriesValue.FromDecimal(value)));
        var wide = s_equalHalves.Select(static value => new UInt128((ulong)value, (ulong)value));
        AssertSpread(wide.Select(SeriesValue.FromUInt128));
        AssertSpread(wide.Select(static value => SeriesValue.FromInt128((Int128)value)));

        static void AssertSpread(IEnumerable<SeriesValue> values) =>
            Assert.InRange(values.Select(static value => value.GetHashCode()).Distinct().Count(), Count - 5, Count);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void CategoriesFromJson_ThatShareADefaultHash_AreSpread()
    {
        AssertSpread(s_equalHalves);
        AssertSpread([.. s_equalHalves.Select(static bits => (ulong)bits)]);
        AssertSpread([.. s_equalHalves.Select(NaInt<long>.FromValue)]);
        AssertSpread([.. s_equalHalves.Select(static bits => NaInt<ulong>.FromValue((ulong)bits))]);

        double[] doubles = [.. Enumerable.Range(0x4000_0000, Count).Select(static half => BitConverter.Int64BitsToDouble(EqualHalves(half)))];
        AssertSpread(doubles);
        AssertSpread([.. doubles.Select(NaFloat<double>.FromValue)]);

        AssertSpread([.. Enumerable.Range(1, Count).Select(static half => new decimal(half, half, 0, false, 0))]);

        AssertSpread([.. s_equalHalves.Select(static milliseconds => new DateTime64(milliseconds))]);
        AssertSpread([.. s_equalHalves.Select(static milliseconds => NaInt<DateTime64>.FromValue(new DateTime64(milliseconds)))]);

        DateTime[] dates = [.. s_equalHalves.Select(static ticks => new DateTime(ticks, DateTimeKind.Utc))];
        AssertSpread(dates);
        AssertSpread([.. dates.Select(static date => (NaValue<DateTime>)date)]);
        AssertSpread([.. dates.Select(static date => new DateTimeOffset(date))]);
        AssertSpread([.. dates.Select(static date => (NaValue<DateTimeOffset>)new DateTimeOffset(date))]);

        static void AssertSpread<T>(T[] values)
            where T : IEquatable<T>
        {
            _ = Assert.Single(values.Select(static value => value.GetHashCode()).Distinct());

            foreach (var ordered in new[] { false, true })
            {
                var hashes = values.Select(ReadCategories(values, ordered).GetHashCode!).ToHashSet();

                // Random 32-bit hashes of this many values almost never coincide.
                Assert.InRange(hashes.Count, Count - 5, Count);
            }
        }
    }

    [Fact]
    public void CategoriesFromJson_ThatShareABucketUnderTheDefaultHash_AreSpread()
    {
        int[] multiples = [.. Enumerable.Range(1, Count).Select(static i => i * BucketCount)];

        AssertSpread(multiples);
        AssertSpread([.. multiples.Select(static value => (uint)value)]);
        AssertSpread([.. multiples.Select(NaInt<int>.FromValue)]);
        AssertSpread([.. multiples.Select(static value => NaInt<uint>.FromValue((uint)value))]);
        AssertSpread([.. multiples.Select(static bits => BitConverter.Int32BitsToSingle(bits))]);
        AssertSpread([.. multiples.Select(static bits => NaFloat<float>.FromValue(BitConverter.Int32BitsToSingle(bits)))]);

        static void AssertSpread<T>(T[] values)
            where T : IEquatable<T>
        {
            var comparer = ReadCategories(values);
            var buckets = values.Select(value => (uint)comparer.GetHashCode(value) % BucketCount).ToHashSet();

            // Throwing 2,000 balls into 36,353 bins fills about 1,946 of them.
            Assert.InRange(buckets.Count, 1_850, Count);
        }
    }

    [Fact]
    public void CategoriesThatStandAlone_AndKeysOfALookup_AreSpread()
    {
        var json = JsonSerializer.Serialize(s_equalHalves);
        var categories = JsonSerializer.Deserialize<CategorySet<long>>(json)!;
        AssertSpread(categories.Comparers);
        AssertSpread(categories.Copy().Comparers);
        AssertSpread(new CategoryLookup<long>(s_equalHalves).Comparers);
        AssertSpread(new CategoryLookup<long>(categories, s_equalHalves).Comparers);

        static void AssertSpread(CategoryComparers<long> comparers)
        {
            Assert.InRange(s_equalHalves.Select(comparers.Equality!.GetHashCode).Distinct().Count(), Count - 5, Count);
        }
    }

    [Fact]
    public void OnlyATableOfMoreThan100Categories_NeedsTheSeededHash()
    {
        var seeded = new CategorySet<long>().Comparers;
        Assert.Null(seeded.GetTableEquality(100));
        Assert.Same(SeededEqualityComparer<long>.Instance, seeded.GetTableEquality(101));

        var chosen = new CategoryComparers<string>(StringComparer.OrdinalIgnoreCase);
        Assert.Same(StringComparer.OrdinalIgnoreCase, chosen.GetTableEquality(1));

        var field = typeof(CategoryLookup<long>).GetField("_positions", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var positions = Assert.IsType<Dictionary<long, int>>(field.GetValue(new CategoryLookup<long>(s_equalHalves)));
        Assert.Same(SeededEqualityComparer<long>.Instance, positions.Comparer);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(150)]
    public void ElementsOfFewOrManyCategories_AreCheckedAndCountedAlike(int count)
    {
        const int Repeats = 10;
        double[] listed = [0.0, double.NaN, .. Enumerable.Range(1, count).Select(static i => (double)i)];
        var categories = new CategorySet<double>();
        categories.UnionWith(listed);

        double[] values = [.. Enumerable.Repeat(listed, Repeats).SelectMany(static x => x), -0.0];
        var series = Series.Create(values, "x", categories);
        Assert.Equal([Repeats + 1, .. Enumerable.Repeat(Repeats, count + 1)], series.CategoryCounts());

        values[^1] = 0.5;
        _ = Assert.Throws<NumericsArgumentException>(() => Series.Create(values, "x", categories));
    }

    [Fact]
    public void WideValuesThatShareADefaultHash_AreSpread()
    {
        UInt128[] values = [.. s_equalHalves.Select(static bits => new UInt128((ulong)bits, (ulong)bits))];

        AssertSpread(values);
        AssertSpread([.. values.Select(static value => (Int128)value)]);
        AssertSpread([.. values.Select(NaInt<UInt128>.FromValue)]);
        AssertSpread([.. values.Select(static value => NaInt<Int128>.FromValue((Int128)value))]);

        // In a 32-bit process, a native number has 32 bits and its default hash keeps them all.
        if (Environment.Is64BitProcess)
        {
            AssertSpread([.. s_equalHalves.Select(static bits => (nint)bits)]);
            AssertSpread([.. s_equalHalves.Select(static bits => (nuint)bits)]);
            AssertSpread([.. s_equalHalves.Select(static bits => NaInt<nint>.FromValue((nint)bits))]);
            AssertSpread([.. s_equalHalves.Select(static bits => NaInt<nuint>.FromValue((nuint)bits))]);

            NFloat[] numbers = [.. s_equalHalves.Select(static bits => (NFloat)BitConverter.Int64BitsToDouble(bits))];
            AssertSpread(numbers);
            AssertSpread([.. numbers.Select(static number => new NaFloat<NFloat>(number))]);
        }

        Guid[] ids = [.. values.Select(ToGuid)];
        AssertSpread(ids);
        AssertSpread([.. ids.Select(static id => (NaValue<Guid>)id)]);

        AssertSpread([.. s_equalHalves.Select(static ticks => new TimeSpan(ticks))]);
        AssertSpread([.. s_equalHalves.Select(static ticks => (NaValue<TimeSpan>)new TimeSpan(ticks))]);
        AssertSpread([.. Enumerable.Range(1, Count).Select(static half => (NaValue<decimal>)new decimal(half, half, 0, false, 0))]);

        // Numbers of the same length, because the default hash of the decimal types depends on it.
        Decimal64[] decimals = [.. Enumerable.Range(1_000_000, Count).Select(static half => Decimal64.CreateChecked(EqualHalves(half)))];
        AssertSpread(decimals);
        AssertSpread([.. decimals.Select(static number => new NaFloat<Decimal64>(number))]);

        var high = new UInt128(60_000_000_000_000, 0);
        Decimal128[] longDecimals = [.. s_equalHalves.Select(bits => Decimal128.CreateChecked(high + (ulong)bits))];
        AssertSpread(longDecimals);
        AssertSpread([.. longDecimals.Select(static number => new NaFloat<Decimal128>(number))]);

        AssertSpread([.. s_equalHalves.Select(static bits => new Complex(BitConverter.Int64BitsToDouble(bits), 1.0))]);
        AssertSpread([.. s_equalHalves.Select(static bits => new Complex(1.0, BitConverter.Int64BitsToDouble(bits)))]);

        // A day has too few ticks for more times than this to share a hash.
        TimeOnly[] times = [.. s_equalHalves.Take(200).Select(static ticks => new TimeOnly(ticks))];
        AssertSpread(times);
        AssertSpread([.. times.Select(static time => (NaValue<TimeOnly>)time)]);

        static void AssertSpread<T>(T[] values)
            where T : IEquatable<T>
        {
            _ = Assert.Single(values.Select(static value => value.GetHashCode()).Distinct());

            var hashes = values.Select(SeededEqualityComparer<T>.Instance!.GetHashCode!).Distinct().Count();
            Assert.InRange(hashes, values.Length - 5, values.Length);
        }

        static Guid ToGuid(UInt128 bits)
        {
            Span<byte> bytes = stackalloc byte[16];
            BinaryPrimitives.WriteUInt128LittleEndian(bytes, bits);
            return new Guid(bytes);
        }
    }

    [Fact]
    public void ExactValuesThatShareADefaultHash_AreSpread()
    {
        var numbers = GetNumbers(0x4000_0000);
        AssertSpread(numbers);
        AssertSpread([.. numbers.Select(NaFloat<double>.FromValue)]);

        // Default equality merges every NaN, so only the bits tell these apart.
        AssertSpread(GetNumbers(0x7FF8_0000));

        AssertSpread([.. Enumerable.Range(1, Count).Select(static half => new decimal(half, half, 0, false, 0))]);

        DateTime[] dates = [.. s_equalHalves.Select(static ticks => new DateTime(ticks, DateTimeKind.Utc))];
        AssertSpread(dates);
        AssertSpread([.. dates.Select(static date => new DateTimeOffset(date))]);

        // Default equality ignores nothing in an integer.
        AssertSpread(s_equalHalves);

        static double[] GetNumbers(int firstHalf) => [.. Enumerable.Range(firstHalf, Count)
            .Select(static half => BitConverter.Int64BitsToDouble(EqualHalves(half)))];

        static void AssertSpread<T>(T[] values)
            where T : IEquatable<T>
        {
            _ = Assert.Single(values.Select(static value => value.GetHashCode()).Distinct());

            var comparer = ExactEqualityComparer<T>.Instance;
            Assert.NotNull(comparer);
            Assert.InRange(values.Select(comparer.GetHashCode!).Distinct().Count(), Count - 5, Count);
        }
    }

    [Fact]
    public void EvenlySpacedBits_AreScatteredAcrossTheBucketsOfATable()
    {
        AssertScattered(static i => (ulong)i);
        AssertScattered(static i => (ulong)(uint)i << 32);
        AssertScattered(static i => (UInt128)(ulong)i << 64);
        AssertScattered(static i => (UInt128)(ulong)i << 96);
        AssertScattered(static i => (ulong)EqualHalves(i));

        static void AssertScattered(Func<int, UInt128> getBits)
        {
            var hashes = Enumerable.Range(1, Count).Select(i => (uint)SeededHash.Compute(getBits(i))).ToArray();
            Assert.InRange(hashes.Distinct().Count(), Count - 5, Count);
            Assert.InRange(hashes.Select(static hash => hash % BucketCount).Distinct().Count(), 1_850, Count);
        }
    }

    [Fact]
    public void ValueLabels_ThatShareADefaultHash_AreSpread()
    {
        ValueLabel<long>[] labels = [.. s_equalHalves.Select(static (value, i) => new ValueLabel<long>(value, $"{i}"))];
        var added = new ValueLabelCollection<long>();

        foreach (var label in labels)
        {
            added.Add(label);
        }

        var json = JsonSerializer.Serialize<ValueLabelCollection>(added, DataFrameJsonSharedOptions.SourceGenerated);

        AssertSpread(added);
        AssertSpread(new ValueLabelCollection<long>(labels));
        AssertSpread(added.AsReadOnly());
        AssertSpread(JsonSerializer.Deserialize<ValueLabelCollection>(json, DataFrameJsonSharedOptions.SourceGenerated)!);

        static void AssertSpread(object collection)
        {
            var field = collection.GetType().GetField("_labels", BindingFlags.Instance | BindingFlags.NonPublic);
            var lookup = Assert.IsType<Dictionary<long, string>>(field!.GetValue(collection));
            Assert.Equal(Count, lookup.Count);
            Assert.InRange(lookup.Keys.Select(lookup.Comparer.GetHashCode).Distinct().Count(), Count - 5, Count);
        }
    }

    [Fact]
    public void EqualValues_ShareAHash()
    {
        AssertEqual(0.0, -0.0);
        AssertEqual(double.NaN, BitConverter.UInt64BitsToDouble(0x7FF8_0000_0000_1234));
        AssertEqual(0f, -0f);
        AssertEqual(float.NaN, BitConverter.UInt32BitsToSingle(0x7FC0_1234));
        AssertEqual(Half.Zero, Half.NegativeZero);
        AssertEqual(Half.NaN, BitConverter.UInt16BitsToHalf(0x7E12));
        AssertEqual((NFloat)0.0, (NFloat)(-0.0));
        AssertEqual(NFloat.NaN, (NFloat)BitConverter.UInt64BitsToDouble(0x7FF8_0000_0000_1234));
        AssertEqual(new NaFloat<NFloat>((NFloat)0.0), new NaFloat<NFloat>((NFloat)(-0.0)));
        AssertEqual(new NaFloat<double>(0.0), new NaFloat<double>(-0.0));
        AssertEqual(NaFloat<double>.Na, new NaFloat<double>(BitConverter.UInt64BitsToDouble(0xFFF8_0000_0000_1234)));
        AssertEqual(new NaFloat<float>(0f), new NaFloat<float>(-0f));
        AssertEqual(new NaFloat<Half>(Half.Zero), new NaFloat<Half>(Half.NegativeZero));

        AssertEqual(1m, 1.00m);
        AssertEqual(120m, 120.0000000000000000000000000m);
        AssertEqual(-0.5m, -0.50000m);
        AssertEqual(0m, 0.000m);
        AssertEqual(0m, new decimal(0, 0, 0, isNegative: true, scale: 3));
        AssertEqual(decimal.MaxValue, decimal.Parse("79228162514264337593543950335", CultureInfo.InvariantCulture));
        AssertEqual(0.0000000000000000000000000010m, 0.000000000000000000000000001m);

        AssertEqualDecimals<Decimal64>();
        AssertEqualDecimals<Decimal128>();

        AssertEqual(new Complex(0.0, -0.0), new Complex(-0.0, 0.0));
        AssertEqual(new Complex(double.NaN, 1.0), new Complex(BitConverter.UInt64BitsToDouble(0x7FF8_0000_0000_1234), 1.0));

        var ticks = new DateTime(2026, 11, 13, 1, 2, 3).Ticks;
        var utc = new DateTime(ticks, DateTimeKind.Utc);
        var unspecified = new DateTime(ticks, DateTimeKind.Unspecified);
        AssertEqual(utc, unspecified);
        AssertEqual((NaValue<DateTime>)utc, (NaValue<DateTime>)unspecified);

        var greenwich = new DateTimeOffset(utc);
        var ahead = greenwich.ToOffset(TimeSpan.FromHours(5.5));
        AssertEqual(greenwich, ahead);
        AssertEqual((NaValue<DateTimeOffset>)greenwich, (NaValue<DateTimeOffset>)ahead);

        AssertEqual(NaInt<long>.Na, NaInt<long>.Na);
        AssertEqual(NaInt<DateTime64>.Na, NaInt<DateTime64>.Na);
        AssertEqual(NaValue<DateTime>.Na, NaValue<DateTime>.Na);
        AssertEqual(NaValue<bool>.Na, NaValue<bool>.Na);
        AssertEqual(NaValue<Guid>.Na, NaValue<Guid>.Na);
        AssertEqual((NaValue<decimal>)1m, (NaValue<decimal>)1.00m);

        static void AssertEqualDecimals<T>()
            where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
        {
            AssertBoth(Parse("1"), Parse("1.00"));
            AssertBoth(Parse("-120"), Parse("-120.00000"));
            AssertBoth(Parse("120"), Parse("1.2E2"));
            AssertBoth(Parse("1E380"), Parse("1.00000E380"));
            AssertBoth(T.Zero, Parse("0.000"));
            AssertBoth(T.Zero, T.NegativeZero);
            AssertBoth(T.NaN, -T.NaN);
            AssertBoth(T.PositiveInfinity, T.One / T.Zero);
            AssertBoth(T.NegativeInfinity, -T.PositiveInfinity);

            static void AssertBoth(T x, T y)
            {
                AssertEqual(x, y);
                AssertEqual(new NaFloat<T>(x), new NaFloat<T>(y));
            }

            static T Parse(string text)
            {
                return T.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
            }
        }

        static void AssertEqual<T>(T x, T y)
            where T : IEquatable<T>
        {
            var comparer = SeededEqualityComparer<T>.Instance;
            Assert.NotNull(comparer);
            Assert.True(x.Equals(y));
            Assert.True(comparer.Equals(x, y));
            Assert.Equal(comparer.GetHashCode(x), comparer.GetHashCode(y));
        }
    }

    [Fact]
    public void DecimalNumbers_ThatDifferOnlyInSignOrExponent_HaveDifferentHashes()
    {
        AssertDifferent<Decimal64>(-398, 384);
        AssertDifferent<Decimal128>(-6176, 6144);

        static void AssertDifferent<T>(int smallest, int largest)
            where T : struct, IFloatingPointIeee754<T>
        {
            T[] powers = [.. Enumerable.Range(smallest, largest - smallest + 1).Select(static exponent => T.Parse($"1E{exponent}", NumberStyles.Float, CultureInfo.InvariantCulture))];
            T[] values = [T.Zero, T.PositiveInfinity, T.NegativeInfinity, T.NaN, .. powers, .. powers.Select(static power => -power)];

            // Random 32-bit hashes of this many values coincide less than once in ten runs, and almost never five times.
            var hashes = values.Select(SeededEqualityComparer<T>.Instance!.GetHashCode).Distinct().Count();
            Assert.InRange(hashes, values.Length - 5, values.Length);
        }
    }

    [Fact]
    public void Strings_KeepTheDefaultComparer_WhichIsAlreadySeeded()
    {
        Assert.Null(SeededEqualityComparer<string>.Instance);
        Assert.Null(SeededEqualityComparer<NaValue<string>>.Instance);
    }

    [Fact]
    public void AnEmptyCategorySetFromJson_IsStillLeftBehindByAView()
    {
        var series = JsonSerializer.Deserialize<Series<long>>(
            """{"cat":{"d":"int64","l":0,"v":[]},"vec":{"d":"int64","l":0,"v":[]}}""",
            DataFrameJsonSharedOptions.SourceGenerated)!;

        series.WithName("view").Categories.Add(1);

        Assert.False(series.IsCategorical);
    }

    private static long EqualHalves(int half)
    {
        return ((long)half << 32) | (uint)half;
    }

    private static IEqualityComparer<T> ReadCategories<T>(T[] values, bool ordered = false)
        where T : IEquatable<T>
    {
        var json = JsonSerializer.Serialize<Series>(
            Series.Create([], "series", new CategorySet<T>(values, ordered)), DataFrameJsonSharedOptions.SourceGenerated);
        var series = (Series<T>)JsonSerializer.Deserialize<Series>(json, DataFrameJsonSharedOptions.SourceGenerated)!;

        Assert.Equal(values.Length, series.Categories.Count);
        return series.Categories.Comparers.Equality!;
    }
}
