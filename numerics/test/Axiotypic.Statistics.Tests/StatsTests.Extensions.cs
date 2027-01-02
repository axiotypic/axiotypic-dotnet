// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Reflection;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics;

public partial class StatsTests
{
    private static readonly double[] s_before = [12.1, 11.4, 13.0, 12.6, 11.9];
    private static readonly double[] s_after = [13.2, 12.0, 13.9, 13.1, 12.7];

    [Fact]
    public void EveryMethod_ThatOnlyReadsItsValues_IsAnExtension()
    {
        var methods = typeof(Stats).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
        Assert.NotEmpty(methods);

        Assert.All(methods, method =>
        {
            var type = method.GetParameters()[0].ParameterType;
            var values = type.IsArray ? type : type.GetGenericTypeDefinition();
            var reads = type.IsArray || values == typeof(ReadOnlySpan<>) || values == typeof(ReadOnlyTensorSpan<>);
            Assert.Equal(reads, method.IsDefined(typeof(ExtensionAttribute), inherit: false));
        });
    }

    [Fact]
    public void Extensions_OnAnArray_GiveTheSameAsTheStaticCall()
    {
        Assert.Equal(12.2, s_before.Mean(), 1e-14);
        Assert.Equal(Stats.Mean(s_before), s_before.Mean());
        Assert.Equal(Stats.StandardDeviation(s_before), s_before.StandardDeviation());
        Assert.Equal(Stats.Quantile(s_before, 0.25), s_before.Quantile(0.25));
        Assert.Equal(Stats.PearsonCorrelation(s_before, s_after), s_before.PearsonCorrelation(s_after));
        Assert.Equal(Stats.Describe(s_before), s_before.Describe());
    }

    [Fact]
    public void Extensions_OnSpansAndTensors_ReadTheSameValues()
    {
        Span<double> writable = s_before;
        ReadOnlySpan<double> readOnly = s_before;
        ReadOnlyTensorSpan<double> everyOther = Series.Wrap(s_before).AsReadOnlyTensorSpan([3], [2]);

        Assert.Equal(s_before.Mean(), writable.Mean());
        Assert.Equal(s_before.Mean(), readOnly.Mean());
        Assert.Equal(Stats.Mean<double>([12.1, 13.0, 11.9]), everyOther.Mean());
    }

    [Fact]
    public void Extensions_OnIntegers_KeepFractionsOnlyInAWiderResult()
    {
        int[] counts = [1, 2];

        Assert.Equal(1, counts.Mean());
        Assert.Equal(1.5, counts.MeanAsDouble());
        Assert.Equal(1.5, counts.Mean<int, double>());
    }

    [Fact]
    public void Median_AsAnExtension_LeavesTheValuesInOrder()
    {
        double[] values = [3, 1, 2];
        Span<double> span = values;

        Assert.Equal(2, values.Median());
        Assert.Equal(2, span.Median());
        Assert.Equal([3, 1, 2], values);
    }
}
