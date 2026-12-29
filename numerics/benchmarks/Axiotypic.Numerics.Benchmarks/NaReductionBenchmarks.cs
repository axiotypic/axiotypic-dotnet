// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class NaReductionBenchmarks
{
    private const int Length = 4_096;
    private readonly int[] _integers = new int[Length];
    private readonly double[] _doubles = new double[Length];
    private readonly NaInt<int>[] _naIntegers = new NaInt<int>[Length];
    private readonly NaFloat<double>[] _naDoubles = new NaFloat<double>[Length];
    private readonly NaInt<int>[] _missingIntegers = new NaInt<int>[Length];
    private readonly NaFloat<double>[] _missingDoubles = new NaFloat<double>[Length];

    [GlobalSetup]
    public void Setup()
    {
        for (var i = 0; i < Length; i++)
        {
            // A bounded, nonconstant sequence that fits the checked Int32 sum.
            var value = (i % 101) - 47;
            _integers[i] = value;
            _doubles[i] = value;
            _naIntegers[i] = _missingIntegers[i] = value;
            _naDoubles[i] = _missingDoubles[i] = new NaFloat<double>(value);
        }

        _missingIntegers[Length / 2] = NaInt<int>.Na;
        _missingDoubles[Length / 2] = NaFloat<double>.Na;
    }

    [Benchmark] public int Int32Sum() => Stats.SumChecked<int>(_integers);
    [Benchmark] public NaInt<int> NaIntSum() => Stats.SumChecked<NaInt<int>>(_naIntegers);
    [Benchmark] public NaInt<int> NaIntSumMissing() => Stats.SumChecked<NaInt<int>>(_missingIntegers);

    [Benchmark] public double Int32SumToDouble() => Stats.SumChecked<int, double>(_integers);
    [Benchmark] public double NaIntSumToDouble() => Stats.SumChecked<NaInt<int>, double>(_naIntegers);
    [Benchmark] public double NaIntSumToDoubleMissing() => Stats.SumChecked<NaInt<int>, double>(_missingIntegers);

    [Benchmark] public double Int32Mean() => Stats.Mean<int, double>(_integers);
    [Benchmark] public double NaIntMean() => Stats.Mean<NaInt<int>, double>(_naIntegers);
    [Benchmark] public double NaIntMeanMissing() => Stats.Mean<NaInt<int>, double>(_missingIntegers);

    [Benchmark] public double Int32Variance() => Stats.Variance<int, double>(_integers);
    [Benchmark] public double NaIntVariance() => Stats.Variance<NaInt<int>, double>(_naIntegers);
    [Benchmark] public double NaIntVarianceMissing() => Stats.Variance<NaInt<int>, double>(_missingIntegers);

    [Benchmark] public double DoubleSum() => Stats.SumChecked<double>(_doubles);
    [Benchmark] public NaFloat<double> NaFloatSum() => Stats.SumChecked<NaFloat<double>>(_naDoubles);
    [Benchmark] public NaFloat<double> NaFloatSumMissing() => Stats.SumChecked<NaFloat<double>>(_missingDoubles);

    [Benchmark] public double DoubleMean() => Stats.Mean<double>(_doubles);
    [Benchmark] public double NaFloatMean() => Stats.Mean<NaFloat<double>, double>(_naDoubles);
    [Benchmark] public double NaFloatMeanMissing() => Stats.Mean<NaFloat<double>, double>(_missingDoubles);

    [Benchmark] public double DoubleVariance() => Stats.Variance<double>(_doubles);
    [Benchmark] public double NaFloatVariance() => Stats.Variance<NaFloat<double>, double>(_naDoubles);
    [Benchmark] public double NaFloatVarianceMissing() => Stats.Variance<NaFloat<double>, double>(_missingDoubles);
}
