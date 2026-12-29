// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.MachineLearning.Bayesian;

public sealed class PosteriorInputTests
{
    private static PosteriorShapResult Explain(IReadOnlyDataFrame reference, CancellationToken token)
    {
        var x = Series.Create([0d, 1], name: "x");
        var y = Series.Create([1d, 2], name: "y");
        var spec = Gaussian(y).On(Intercept + x);
        ReadOnlyDataFrame query = [ReadOnlySeries.Create([3d], name: "x")];
        return PosteriorShap.ExactFromCoefficients(spec, Tensor.Create<double>([0, 1], [1, 1, 2]),
            reference, query, FormulaShapOutput.Mean, cancellationToken: token);
    }

    [Fact]
    public void UnusedColumnsDoNotHideInvalidLengthsOrDuplicateInputs()
    {
        var token = TestContext.Current.CancellationToken;
        var x = ReadOnlySeries.Create([1d, 2], name: "x");
        var other = ReadOnlySeries.Create([1d, 2], name: "other");
        Assert.Equal(1.5, Explain(new Frame([other, x, other]), token).BaseValues[0, 0, 0]);
        Assert.Throws<ArgumentException>("reference", () => Explain(new Frame([x, other, x]), token));
        Assert.Throws<ArgumentException>("reference", () =>
            Explain(new Frame([x, ReadOnlySeries.Create([1], name: "other")]), token));
    }

    [Fact]
    public void CancellationStopsTheScanOfAWideFrame()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var x = ReadOnlySeries.Create([1d, 2], name: "x");
        var other = ReadOnlySeries.Create([1d, 2], name: "other");
        var frame = new Frame([x, .. Enumerable.Repeat(other, 1024)], source);
        Assert.Throws<OperationCanceledException>(() => Explain(frame, source.Token));
        Assert.InRange(frame.Reads, 1, frame.Count - 1);
    }

    private sealed class Frame(IReadOnlySeries[] columns, CancellationTokenSource? source = null) : IReadOnlyDataFrame
    {
        public int Reads { get; private set; }
        public string? Name => null;
        public int Count => columns.Length;
        public IReadOnlySeries this[int index]
        {
            get
            {
                Reads++;
                source?.Cancel();
                return columns[index];
            }
        }

        public IReadOnlySeries? this[string name] => columns.FirstOrDefault(column => column.Name == name);
        public IEnumerable<IReadOnlySeries> GetReadOnlySeriesEnumerable() => columns;
    }
}
