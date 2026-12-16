// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public sealed class MissingValuePropagationTests
{
    private const string MissingMessage = "The input contains a missing value (NaN or NA)";

    // -------- Mode: a missing value makes the mode missing --------

    [Theory]
    [InlineData(double.NaN, 1.0, 2.0, 2.0)]
    [InlineData(1.0, 2.0, double.NaN, 2.0)]
    [InlineData(1.0, 2.0, 2.0, double.NaN)]
    [InlineData(double.NaN, double.NaN, 2.0, 2.0)]
    [InlineData(double.NaN, double.NaN, double.NaN, double.NaN)]
    public void Mode_OfFloatingPointWithNaNAnywhere_IsNaN(double a, double b, double c, double d)
    {
        double[] doubles = [a, b, c, d];
        var singles = Array.ConvertAll(doubles, value => (float)value);
        var halves = Array.ConvertAll(doubles, value => (Half)value);

        AssertModeIsMissing<double, double>(doubles);
        AssertModeIsMissing<float, float>(singles);
        AssertModeIsMissing<Half, Half>(halves);
        AssertModeIsMissing<double, float>(doubles);
        AssertModeIsMissing<float, double>(singles);
        AssertModeIsMissing<double, NaInt<int>>(doubles);
        AssertModeIsMissing<double, NaFloat<float>>(doubles);
    }

    [Fact]
    public void Mode_OfNaIntWithNaAnywhere_IsMissing()
    {
        NaInt<int>[][] inputs =
        [
            [NaInt<int>.Na, 1, 2, 2],
            [1, 2, NaInt<int>.Na, 2],
            [1, 2, 2, NaInt<int>.Na],
            [NaInt<int>.Na],
        ];

        foreach (var input in inputs)
        {
            AssertModeIsMissing<NaInt<int>, NaInt<int>>(input);
            AssertModeIsMissing<NaInt<int>, NaInt<long>>(input);
            AssertModeIsMissing<NaInt<int>, NaInt<byte>>(input);
            AssertModeIsMissing<NaInt<int>, NaFloat<double>>(input);
            AssertModeIsMissing<NaInt<int>, double>(input);
        }
    }

    [Fact]
    public void Mode_OfNaFloatWithNaAnywhere_IsMissing()
    {
        NaFloat<double> one = new(1.0);
        NaFloat<double> two = new(2.0);
        NaFloat<double>[][] inputs =
        [
            [NaFloat<double>.Na, one, two, two],
            [one, two, NaFloat<double>.Na, two],
            [one, two, two, NaFloat<double>.Na],
            [NaFloat<double>.Na],
        ];

        foreach (var input in inputs)
        {
            AssertModeIsMissing<NaFloat<double>, NaFloat<double>>(input);
            AssertModeIsMissing<NaFloat<double>, NaFloat<float>>(input);
            AssertModeIsMissing<NaFloat<double>, NaInt<int>>(input);
            AssertModeIsMissing<NaFloat<double>, double>(input);
        }
    }

    [Fact]
    public void Mode_OfNaTypesWithNothingMissing_KeepsItsValueAndTieBreak()
    {
        // 2 reaches a count of two before 1 does.
        NaInt<int>[] integers = [1, 2, 2, 1];
        NaFloat<double>[] floats = [new(1.0), new(2.0), new(2.0), new(1.0)];

        Assert.Equal(new NaInt<int>(2), SpanPrimitives.Mode<NaInt<int>>(integers));
        Assert.Equal(new NaInt<int>(2), Sequence.Mode(Lazy(integers)));
        Assert.Equal(new NaInt<int>(2), Series.Create(integers).Mode());
        Assert.Equal(2, SpanPrimitives.Mode<NaInt<int>, int>(integers));
        Assert.Equal(new NaFloat<double>(2.0), SpanPrimitives.Mode<NaFloat<double>>(floats));
        Assert.Equal(new NaFloat<double>(2.0), Sequence.Mode(Lazy(floats)));
        Assert.Equal(new NaFloat<double>(2.0), Series.Create(floats).Mode());
        Assert.Equal(2, Sequence.Mode<NaFloat<double>, int>(Lazy(floats)));
    }

    [Fact]
    public void Mode_OfInfinity_IsNotMissing()
    {
        double[] values = [1.0, double.PositiveInfinity, double.PositiveInfinity];

        Assert.Equal(double.PositiveInfinity, SpanPrimitives.Mode<double>(values));
        Assert.Equal(double.PositiveInfinity, Sequence.Mode(Lazy(values)));
    }

    [Fact]
    public void Mode_OfAnEmptyNaInput_Throws()
    {
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.Mode<NaInt<int>>([]));
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.Mode<NaInt<int>, int>([]));
        _ = Assert.Throws<EmptySequenceException>(() => Sequence.Mode(Lazy<NaFloat<double>>()));
    }

    // -------- Result types that cannot hold NaN or NA --------

    [Fact]
    public void Statistics_OfNaIntToAnIntegerResult_SayAValueWasMissing()
    {
        NaInt<int>[] values = [1, 2, NaInt<int>.Na, 2];

        AssertStatisticsReportMissing<NaInt<int>, int>(values);
        AssertStatisticsReportMissing<NaInt<int>, byte>(values);
        AssertStatisticsReportMissing<NaInt<int>, long>(values);
    }

    [Fact]
    public void Statistics_OfFloatingPointToAnIntegerResult_SayAValueWasMissing()
    {
        double[] doubles = [1.0, 2.0, double.NaN, 2.0];
        NaFloat<double>[] naFloats = Array.ConvertAll(doubles, value => new NaFloat<double>(value));

        AssertStatisticsReportMissing<double, sbyte>(doubles);
        AssertStatisticsReportMissing<double, byte>(doubles);
        AssertStatisticsReportMissing<double, short>(doubles);
        AssertStatisticsReportMissing<double, ushort>(doubles);
        AssertStatisticsReportMissing<double, int>(doubles);
        AssertStatisticsReportMissing<double, uint>(doubles);
        AssertStatisticsReportMissing<double, long>(doubles);
        AssertStatisticsReportMissing<double, ulong>(doubles);
        AssertStatisticsReportMissing<double, Int128>(doubles);
        AssertStatisticsReportMissing<double, UInt128>(doubles);
        AssertStatisticsReportMissing<double, BigInteger>(doubles);
        AssertStatisticsReportMissing<double, decimal>(doubles);
        AssertStatisticsReportMissing<double, DateTime64>(doubles);
        AssertStatisticsReportMissing<NaFloat<double>, int>(naFloats);
        AssertStatisticsReportMissing<NaFloat<double>, decimal>(naFloats);
    }

    [Fact]
    public void HarmonicMean_ToDecimal_SaysAValueWasMissing()
    {
        double[] values = [1.0, double.NaN];

        AssertReportsMissing(() => SpanPrimitives.HarmonicMean<double, decimal>(values), "Decimal");
        AssertReportsMissing(() => Sequence.HarmonicMean<double, decimal>(Lazy(values)), "Decimal");
        AssertReportsMissing(() => Series.Create(values).HarmonicMean<double, decimal>(), "Decimal");
    }

    [Fact]
    public void Variance_WithAMissingSuppliedMean_SaysAValueWasMissing()
    {
        AssertReportsMissing(() => SpanPrimitives.Variance<double, int>([1.0, 2.0], double.NaN), "Int32");
        AssertReportsMissing(() => SpanPrimitives.PopulationVariance<double, int>([1.0, 2.0], double.NaN), "Int32");
    }

    [Fact]
    public void Statistics_OfAMissingValue_AreMissingWhenTheResultTypeAllows()
    {
        NaInt<int>[] values = [1, 2, NaInt<int>.Na, 2];

        Assert.True(double.IsNaN(SpanPrimitives.Mean<NaInt<int>, double>(values)));
        Assert.True(double.IsNaN(SpanPrimitives.Median<NaInt<int>, double>(values)));
        Assert.True(double.IsNaN(SpanPrimitives.Variance<NaInt<int>, double>(values)));
        Assert.True(double.IsNaN(SpanPrimitives.PopulationVariance<NaInt<int>, double>(values)));
        Assert.True(double.IsNaN(SpanPrimitives.HarmonicMean<NaInt<int>, double>(values)));
        Assert.True(double.IsNaN(SpanPrimitives.GeometricMean<NaInt<int>, double>(values)));
        Assert.True(SpanPrimitives.SumChecked<NaInt<int>, NaInt<long>>(values).IsNa);
    }

    [Fact]
    public void Statistics_OfANumberOutsideTheResultRange_KeepTheOverflowMessage()
    {
        NaInt<int>[] values = [300, 300, 300];
        var expected = Assert.Throws<OverflowException>(() => byte.CreateChecked(300)).Message;

        AssertOverflow(() => SpanPrimitives.Mode<NaInt<int>, byte>(values));
        AssertOverflow(() => Sequence.Mode<NaInt<int>, byte>(Lazy(values)));
        AssertOverflow(() => SpanPrimitives.Mean<NaInt<int>, byte>(values));
        AssertOverflow(() => SpanPrimitives.Median<NaInt<int>, byte>(values));
        AssertOverflow(() => SpanPrimitives.Variance<NaInt<int>, byte>(values));
        AssertOverflow(() => SpanPrimitives.PopulationVariance<NaInt<int>, byte>(values));
        AssertOverflow(() => SpanPrimitives.SumChecked<NaInt<int>, byte>(values));
        AssertOverflow(() => Sequence.SumChecked<NaInt<int>, byte>(Lazy(values)));
        AssertOverflow(() => SpanPrimitives.Mode<double, int>([double.PositiveInfinity]));

        void AssertOverflow<TResult>(Func<TResult> statistic)
        {
            var exception = Assert.Throws<OverflowException>(() => _ = statistic());
            Assert.Equal(expected, exception.Message);
        }
    }

    private static void AssertModeIsMissing<T, TResult>(T[] values)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        Assert.True(T.IsNaN(SpanPrimitives.Mode<T>(values)));
        Assert.True(T.IsNaN(Sequence.Mode(Lazy(values))));
        Assert.True(T.IsNaN(Series.Create(values).Mode()));
        Assert.True(T.IsNaN(Series.Create(values).AsReadOnly().Mode()));

        Assert.True(TResult.IsNaN(SpanPrimitives.Mode<T, TResult>(values)));
        Assert.True(TResult.IsNaN(Sequence.Mode<T, TResult>(Lazy(values))));
        Assert.True(TResult.IsNaN(Series.Create(values).Mode<T, TResult>()));
    }

    private static void AssertStatisticsReportMissing<T, TResult>(T[] values)
        where T : struct, INumber<T>
        where TResult : struct, INumberBase<TResult>
    {
        var series = Series.Create(values);
        Func<TResult>[] statistics =
        [
            () => SpanPrimitives.Mode<T, TResult>(values),
            () => Sequence.Mode<T, TResult>(Lazy(values)),
            () => series.Mode<T, TResult>(),
            () => SpanPrimitives.Mean<T, TResult>(values),
            () => Sequence.Mean<T, TResult>(Lazy(values)),
            () => series.Mean<T, TResult>(),
            () => SpanPrimitives.Median<T, TResult>(values),
            () => SpanPrimitives.Median<T, TResult, Comparer<T>>([.. values], Comparer<T>.Default),
            () => series.Median<T, TResult>(),
            () => SpanPrimitives.Variance<T, TResult>(values),
            () => Sequence.Variance<T, TResult>(Lazy(values)),
            () => SpanPrimitives.PopulationVariance<T, TResult>(values),
            () => Sequence.PopulationVariance<T, TResult>(Lazy(values)),
            () => SpanPrimitives.SumChecked<T, TResult>(values),
            () => Sequence.SumChecked<T, TResult>(Lazy(values)),
        ];

        Assert.All(statistics, statistic => AssertReportsMissing(statistic, typeof(TResult).Name));
    }

    private static void AssertReportsMissing<TResult>(Func<TResult> statistic, string resultType)
    {
        var exception = Assert.Throws<OverflowException>(() => _ = statistic());
        Assert.StartsWith(MissingMessage, exception.Message, StringComparison.Ordinal);
        Assert.Contains(resultType, exception.Message, StringComparison.Ordinal);
    }

    private static IEnumerable<T> Lazy<T>(params T[] values)
    {
        foreach (var value in values)
        {
            yield return value;
        }
    }
}
