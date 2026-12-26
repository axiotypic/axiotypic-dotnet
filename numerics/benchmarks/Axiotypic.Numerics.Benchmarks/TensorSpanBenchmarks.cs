// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.Statistics;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
[CategoriesColumn]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
public class TensorSpanBenchmarks
{
    private readonly Philox _rng = new(42);
    private double[] _values = [];
    private double[] _interleaved = [];
    private double[] _response = [];
    private NaInt<int>[] _addends = [];
    private NaInt<int>[] _sums = [];
    private int[] _counts = [];
    private int[] _padded = [];
    private NumericMatrix<int> _table;

    [Params(64, 4096)]
    public int Count { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _values = new double[Count];
        _interleaved = new double[2 * Count];
        _response = new double[Count];
        _addends = new NaInt<int>[2 * Count];
        _sums = new NaInt<int>[2 * Count];
        _counts = new int[Count];
        _padded = new int[(Count / 2) * 3];
        for (var i = 0; i < Count; i++)
        {
            _values[i] = _interleaved[2 * i] = (i % 101) + 1;
            _response[i] = _interleaved[(2 * i) + 1] = i % 37;
            _addends[i] = _addends[i + Count] = 7;
            _counts[i] = _padded[((i / 2) * 3) + (i % 2)] = (i % 13) + 1;
        }

        _table = new NumericMatrix<int>(_counts, Count / 2, 2);
    }

    private ReadOnlyTensorSpan<double> Contiguous => _values.AsReadOnlyTensorSpan();
    private ReadOnlyTensorSpan<double> Strided => _interleaved.AsReadOnlyTensorSpan([Count], [2]);

    [Benchmark(Baseline = true), BenchmarkCategory("Mean")]
    public double SpanMean() => SpanPrimitives.Mean(_values.AsSpan());

    [Benchmark, BenchmarkCategory("Mean")]
    public double ContiguousMean() => SpanPrimitives.Mean(Contiguous);

    [Benchmark, BenchmarkCategory("Mean")]
    public double StridedMean() => SpanPrimitives.Mean(Strided);

    [Benchmark(Baseline = true), BenchmarkCategory("SumChecked")]
    public double SpanSumChecked() => SpanPrimitives.SumChecked(_values.AsSpan());

    [Benchmark, BenchmarkCategory("SumChecked")]
    public double ContiguousSumChecked() => SpanPrimitives.SumChecked(Contiguous);

    [Benchmark, BenchmarkCategory("SumChecked")]
    public double StridedSumChecked() => SpanPrimitives.SumChecked(Strided);

    [Benchmark(Baseline = true), BenchmarkCategory("Variance")]
    public double SpanVariance() => SpanPrimitives.Variance(_values.AsSpan());

    [Benchmark, BenchmarkCategory("Variance")]
    public double ContiguousVariance() => SpanPrimitives.Variance(Contiguous);

    [Benchmark, BenchmarkCategory("Variance")]
    public double StridedVariance() => SpanPrimitives.Variance(Strided);

    [Benchmark(Baseline = true), BenchmarkCategory("Quantile")]
    public double SpanQuantile() => SpanPrimitives.Quantile(_values.AsSpan(), 0.75);

    [Benchmark, BenchmarkCategory("Quantile")]
    public double ContiguousQuantile() => SpanPrimitives.Quantile(Contiguous, 0.75);

    [Benchmark, BenchmarkCategory("Quantile")]
    public double StridedQuantile() => SpanPrimitives.Quantile(Strided, 0.75);

    [Benchmark(Baseline = true), BenchmarkCategory("Fill")]
    public void SpanFill() => _rng.Fill(_values.AsSpan());

    [Benchmark, BenchmarkCategory("Fill")]
    public void ContiguousFill() => _rng.Fill(_values.AsTensorSpan());

    [Benchmark, BenchmarkCategory("Fill")]
    public void StridedFill() => _rng.Fill(_interleaved.AsTensorSpan([Count], [2]));

    [Benchmark(Baseline = true), BenchmarkCategory("Sample")]
    public void SpanSample() => NormalDistribution.Standard.Sample(_values.AsSpan(), _rng);

    [Benchmark, BenchmarkCategory("Sample")]
    public void ContiguousSample() => NormalDistribution.Standard.Sample(_values.AsTensorSpan(), _rng);

    [Benchmark, BenchmarkCategory("Sample")]
    public void StridedSample() => NormalDistribution.Standard.Sample(_interleaved.AsTensorSpan([Count], [2]), _rng);

    [Benchmark(Baseline = true), BenchmarkCategory("Regression")]
    public LinearRegressionResult SpanRegression() => LinearRegression.Fit(_values.AsSpan(), _response.AsSpan());

    [Benchmark, BenchmarkCategory("Regression")]
    public LinearRegressionResult ContiguousRegression() =>
        LinearRegression.Fit(Contiguous, _response.AsReadOnlyTensorSpan());

    [Benchmark, BenchmarkCategory("Regression")]
    public LinearRegressionResult StridedRegression() =>
        LinearRegression.Fit(_interleaved.AsReadOnlyTensorSpan([Count, 2]));

    [Benchmark(Baseline = true), BenchmarkCategory("Independence")]
    public ChiSquaredTestResult MatrixIndependence() => ChiSquaredTest.Independence(_table);

    [Benchmark, BenchmarkCategory("Independence")]
    public ChiSquaredTestResult ContiguousIndependence() =>
        ChiSquaredTest.Independence(_counts.AsReadOnlyTensorSpan([Count / 2, 2]));

    [Benchmark, BenchmarkCategory("Independence")]
    public ChiSquaredTestResult StridedIndependence() =>
        ChiSquaredTest.Independence(_padded.AsReadOnlyTensorSpan([Count / 2, 2], [3, 1]));

    [Benchmark(Baseline = true), BenchmarkCategory("NaAdd")]
    public void SpanNaAdd() =>
        NaNumberPrimitives.Add(_addends.AsSpan(0, Count), _addends.AsSpan(Count), _sums.AsSpan(0, Count));

    [Benchmark, BenchmarkCategory("NaAdd")]
    public void ContiguousNaAdd() =>
        NaNumberPrimitives.Add(_addends.AsReadOnlyTensorSpan([Count]),
            _addends.AsReadOnlyTensorSpan(Count, [Count], [1]), _sums.AsTensorSpan([Count]));

    [Benchmark, BenchmarkCategory("NaAdd")]
    public void StridedNaAdd() =>
        NaNumberPrimitives.Add(_addends.AsReadOnlyTensorSpan([Count], [2]),
            _addends.AsReadOnlyTensorSpan(1, [Count], [2]), _sums.AsTensorSpan([Count], [2]));
}
