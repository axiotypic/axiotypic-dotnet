// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Bayesian;

public sealed class PosteriorProgressTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ReadOnlyDataFrame Training() =>
    [
        ReadOnlySeries.Create([0d, 1, 2, 3, 5], name: "x"),
        ReadOnlySeries.Create([1d, 0, 2, 1, 4], name: "z"),
        ReadOnlySeries.Create([1, 2, 3, 4, 6], name: "hits"),
    ];

    // Three coefficients for the intercept, x and z in each of five draws.
    private static Tensor<double> Coefficients() => Tensor.Create<double>(
        [-1, 0.5, 0.25, 0.5, -0.25, 1, 0, 1, -1, -2, 0.75, 0.5, 1, -1, 0.125], [1, 5, 3]);

    private static RegressionSpec Spec(int inputs)
    {
        var terms = Formula.Intercept;
        if (inputs > 0)
        {
            terms += Formula.Continuous<double>("x");
        }

        if (inputs > 1)
        {
            terms += Formula.Continuous<double>("z");
        }

        return Formula.Binomial("hits", 10).On(terms).Bind(Training());
    }

    // With at most two rows and two draws in a batch, five reference rows take three blocks and five draws
    // take three groups. For two inputs and two queries, each group needs three blocks for the reference mean,
    // 2 × 2 × 3 for the single inputs and 2 for the queries, which makes 17. Different trial counts
    // need a reference mean for each query, which adds three blocks. One input leaves out the 12 blocks.
    [Theory]
    [InlineData(2, false, 2, 51)]
    [InlineData(2, true, 2, 60)]
    [InlineData(1, false, 2, 15)]
    [InlineData(1, true, 2, 24)]
    [InlineData(0, false, 2, 6)]
    [InlineData(2, false, 256, 7)]
    public void TheTotalMatchesTheCompletedBatchesAndObservationKeepsEveryValue(int inputs, bool counts, int size, long batches)
    {
        var all = Coefficients();
        var beta = Tensor.CreateFromShape<double>([1, 5, inputs + 1]);
        for (var draw = 0; draw < 5; draw++)
        {
            for (var i = 0; i <= inputs; i++)
            {
                beta[0, draw, i] = all[0, draw, i];
            }
        }

        // Both draws of the second group are left out. Their batches still count.
        beta[0, 2, 0] = beta[0, 3, 0] = double.NaN;
        var weights = Tensor.Create<double>([1, 2, 0, 0, 3], [1, 5]);
        var progress = new ShapProgress();
        Assert.Equal(new ShapSnapshot(0, null, 0, null), progress.Read());
        var expected = Run(null);
        var result = Run(progress);
        Assert.Equal(new ShapSnapshot(batches, batches, 0, 0), progress.Read());
        Assert.Equal(expected.EvaluationCount, result.EvaluationCount);
        for (var draw = 0; draw < 5; draw++)
        {
            for (var row = 0; row < 2; row++)
            {
                Assert.Equal(expected.Predictions[0, draw, row], result.Predictions[0, draw, row]);
                Assert.Equal(expected.BaseValues[0, draw, row], result.BaseValues[0, draw, row]);
                for (var i = 0; i < inputs; i++)
                {
                    Assert.Equal(expected.Values[0, draw, row, i], result.Values[0, draw, row, i]);
                }
            }
        }

        PosteriorShapResult Run(ShapProgress? monitor) => PosteriorShap.ExactFromCoefficients(Spec(inputs), beta,
            Training(), Training().SliceRows(1, 2),
            counts ? PredictionScale.ExpectedSuccesses : PredictionScale.Probability, weights,
            trials: counts ? [4, 9] : null, limits: new ShapLimits { MaxBatchRows = size, Progress = monitor },
            cancellationToken: Token);
    }

    // The reference mean takes five batches of one row, and the query takes one. The series cancels the token as the
    // method reads it to build a batch, so that batch never completes.
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void CancellationKeepsOnlyTheBatchesCompletedBeforeIt(int batch)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var progress = new ShapProgress();
        ShapSnapshot? seen = null;
        var x = new ObservedSeries("x", [0, 1, 2, 3, 5], read =>
        {
            if (read == batch)
            {
                seen = progress.Read();
                source.Cancel();
            }
        });
        var beta = Tensor.Create<double>([0, 1, 1, 2], [1, 2, 2]);
        ReadOnlyDataFrame query = [ReadOnlySeries.Create([4d], name: "x")];
        var error = Assert.Throws<OperationCanceledException>(() => PosteriorShap.ExactFromCoefficients(Spec(1), beta,
            new ObservedFrame(x), query, PredictionScale.Probability,
            limits: new ShapLimits { MaxBatchRows = 1, Progress = progress }, cancellationToken: source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        // Two draws with one draw in a group double the six batches.
        Assert.Equal(new ShapSnapshot(batch - 1, 12, 0, 0), seen);
        Assert.Equal(seen, progress.Read());
    }

    [Fact]
    public void ARejectedCallLeavesTheMonitorUnusedAndASecondCallIsRefused()
    {
        var spec = Spec(2);
        var beta = Coefficients();
        var progress = new ShapProgress();
        var limits = new ShapLimits { Progress = progress };
        PosteriorShapResult Explain(ShapLimits chosen, Tensor<double>? weights, CancellationToken token) =>
            PosteriorShap.ExactFromCoefficients(spec, beta, Training(), Training(), PredictionScale.Probability, weights,
                limits: chosen, cancellationToken: token);

        Assert.Throws<OperationCanceledException>(() => Explain(limits, null, new CancellationToken(true)));
        Assert.Throws<NotSupportedException>(() => Explain(limits with { MaxEvaluations = 3 }, null, Token));
        Assert.Throws<ArgumentException>("weights", () => Explain(limits, Tensor.Create(new double[5], [1, 5]), Token));
        Assert.Equal(default, progress.Read());

        Explain(limits, null, Token);
        var last = progress.Read();
        Assert.Equal(last.TotalBatches, last.CompletedBatches);
        Assert.Throws<InvalidOperationException>(() => Explain(limits, null, Token));
        Assert.Equal(last, progress.Read());
    }

    [Fact]
    public void AMissingQueryValueStopsACallThatHasAlreadyUsedTheMonitor()
    {
        var beta = Tensor.Create<double>([0, 1], [1, 1, 2]);
        var progress = new ShapProgress();
        void Explain(double x) => PosteriorShap.ExactFromCoefficients(Spec(1), beta, Training(),
            new ObservedFrame(ReadOnlySeries.Create([x], name: "x")), PredictionScale.Probability,
            limits: new ShapLimits { Progress = progress }, cancellationToken: Token);

        // The reference mean is complete before the method reads the query.
        Assert.Throws<ArgumentException>("rows", () => Explain(double.NaN));
        Assert.Equal(new ShapSnapshot(1, 2, 0, 0), progress.Read());
        Assert.Throws<InvalidOperationException>(() => Explain(1));
    }

    private sealed class ObservedFrame(IReadOnlySeries column) : IReadOnlyDataFrame
    {
        public string? Name => null;
        public int Count => 1;
        public IReadOnlySeries this[int index] => column;
        public IReadOnlySeries? this[string name] => name == column.Name ? column : null;
        public IEnumerable<IReadOnlySeries> GetReadOnlySeriesEnumerable() => [column];
    }

    /// <summary>Reports each request for its values. The method makes one for each batch of reference rows.</summary>
    private sealed class ObservedSeries(string name, double[] values, Action<int> onRead) : IReadOnlySeries<double>
    {
        private int _reads;
        public string Name => name;
        public int Length => values.Length;
        public int Count => values.Length;
        public bool IsEmpty => false;
        public bool IsCategorical => false;
        public bool IsNullable => false;
        public bool IsNumeric => true;
        public bool HasValueLabels => false;
        public SeriesDataType DataType => SeriesDataType.Float64;
        public Type ItemType => typeof(double);
        public IReadOnlyCategorySet Categories => throw new NotSupportedException();
        public IReadOnlyValueLabelCollection<double> ValueLabels => throw new NotSupportedException();
        IReadOnlyValueLabelCollection IReadOnlySeries.ValueLabels => ValueLabels;
        public double this[int index] => values[index];
        public SeriesValue GetValue(int index) => throw new NotSupportedException();

        public ReadOnlySpan<double> AsReadOnlySpan()
        {
            onRead(++_reads);
            return values;
        }

        public IReadOnlySeries<double> Slice(int start, int length) => throw new NotSupportedException();
        public IEnumerator<double> GetEnumerator() => throw new NotSupportedException();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public bool Equals(IReadOnlySeries<double>? other) => ReferenceEquals(this, other);
    }
}
