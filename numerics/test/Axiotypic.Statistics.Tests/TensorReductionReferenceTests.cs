// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class TensorReductionReferenceTests
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("tensor_reductions.json").GetProperty("cases");

    private delegate void Reduction(in ReadOnlyTensorSpan<double> matrix, int dimension, Span<double> destination);

    public static TheoryData<string, int, string> Cases
    {
        get
        {
            var cases = new TheoryData<string, int, string>();
            foreach (var item in s_cases.EnumerateArray())
            {
                var name = item.GetProperty("name").GetString()!;
                var axes = item.GetProperty("axes");
                for (var axis = 0; axis < axes.GetArrayLength(); axis++)
                {
                    foreach (var statistic in axes[axis].EnumerateObject())
                    {
                        cases.Add(name, axis, statistic.Name);
                    }
                }
            }

            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void EveryAxisMatchesNumPyAndSciPy(string name, int axis, string statistic)
    {
        var item = ReferenceFile.Find(s_cases, name);
        var data = ReferenceFile.Doubles(item.GetProperty("data"));
        var original = data.ToArray();
        var offset = item.GetProperty("offset").GetInt32();
        nint[] shape = [.. item.GetProperty("shape").EnumerateArray().Select(v => (nint)v.GetInt32())];
        nint[] strides = [.. item.GetProperty("strides").EnumerateArray().Select(v => (nint)v.GetInt32())];
        var input = new ReadOnlyTensorSpan<double>(data, offset, shape, strides);
        var expected = ReferenceFile.Doubles(item.GetProperty("axes")[axis].GetProperty(statistic));
        var actual = new double[expected.Length + 1];
        Array.Fill(actual, double.NegativeInfinity);

        Reduction reduce = statistic switch
        {
            nameof(TensorStatistics.SumChecked) => TensorStatistics.SumChecked,
            nameof(TensorStatistics.Mean) => TensorStatistics.Mean,
            nameof(TensorStatistics.Variance) => TensorStatistics.Variance,
            nameof(TensorStatistics.PopulationVariance) => TensorStatistics.PopulationVariance,
            nameof(TensorStatistics.StandardDeviation) => TensorStatistics.StandardDeviation,
            nameof(TensorStatistics.PopulationStandardDeviation) => TensorStatistics.PopulationStandardDeviation,
            nameof(TensorStatistics.Skewness) => TensorStatistics.Skewness,
            nameof(TensorStatistics.PopulationSkewness) => TensorStatistics.PopulationSkewness,
            nameof(TensorStatistics.Kurtosis) => TensorStatistics.Kurtosis,
            nameof(TensorStatistics.PopulationKurtosis) => TensorStatistics.PopulationKurtosis,
            _ => throw new ArgumentOutOfRangeException(nameof(statistic)),
        };
        reduce(input, axis, actual);

        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], 2e-13 * Math.Max(1, Math.Abs(expected[i])));
        }

        Assert.Equal(double.NegativeInfinity, actual[^1]);
        Assert.Equal(original, data);
    }
}
