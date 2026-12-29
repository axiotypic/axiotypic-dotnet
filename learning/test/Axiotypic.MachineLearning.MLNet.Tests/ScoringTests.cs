// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Scores that go through a view must be those of the pipeline alone.</summary>
/// <remarks>
/// The tests allow no difference. Every Single is also a Double, so a view gives the pipeline exactly the numbers that
/// it gets without ML.NET. The pipeline scores each row alone, so the size of a batch cannot change a bit. The
/// <c>Score</c> column rounds each prediction once, so it must equal the prediction converted to Single.
/// </remarks>
public sealed class ScoringTests
{
    public static MatrixTheoryData<int, int> FormsAndBatches =>
        new([ReusingView.Dense, ReusingView.Sparse, ReusingView.Alternating], [1, 7, 256, 1000]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(FormsAndBatches))]
    public void DenseAndSparseRowsGiveTheScoresOfThePipelineAlone(int sparseEvery, int batchRows)
    {
        var view = new ReusingView(Example.Features, Example.Labels, sparseEvery);

        Assert.Equal(Example.Scores, Example.Pipeline.Predict(view, batchRows: batchRows, cancellationToken: Token));
        Assert.Equal(["Features"], view.Requested);
        Assert.Equal(0, view.OpenCursors);
    }

    [Theory]
    [InlineData(ReusingView.Dense)]
    [InlineData(ReusingView.Sparse)]
    [InlineData(ReusingView.Alternating)]
    public void AScoredViewRoundsTheSameScoresOnce(int sparseEvery)
    {
        var view = new ReusingView(Example.Features, Example.Labels, sparseEvery);
        var scored = new ScoredDataView(view, Example.Pipeline);

        Assert.Equal(Example.Scores.Select(score => (float)score), Example.Column<float>(scored, "Score"));
        Assert.Equal(["Features"], view.Requested);
        Assert.Equal(0, view.OpenCursors);
    }

    [Theory]
    [InlineData(ReusingView.Dense)]
    [InlineData(ReusingView.Alternating)]
    public void AFitToAViewIsTheFitToTheSameArrays(int sparseEvery)
    {
        var view = new ReusingView(Example.Features, Example.Labels, sparseEvery);
        var fitted = Example.Plan.Fit(view, cancellationToken: Token);

        Assert.Equal(Example.Scores, fitted.Predict(Example.Matrix));
        Assert.Equal(["Features", "Label"], view.Requested);
        Assert.Equal(0, view.OpenCursors);
    }

    [Fact]
    public void AnMLNetTransformFeedsRidge()
    {
        // Ten kinds make most slots of a row zero, so ML.NET gives sparse rows. The transform never saw the kind "?",
        // so it gives a missing key, and that gives no slot at all.
        var context = new MLContext(seed: 1);
        var rows = Enumerable.Range(0, 40).Select(row => new House
        {
            Size = (row * 7 % 13) - 4.5f,
            Kind = "k" + (row % 10),
            Label = (row * 5 % 17) + (row % 10),
        }).ToArray();
        House[] queries = [.. rows, new House { Size = 2.25f, Kind = "?" }];
        var training = context.Data.LoadFromEnumerable(rows);
        var transform = context.Transforms.Categorical.OneHotEncoding("KindSlots", nameof(House.Kind))
            .Append(context.Transforms.Concatenate("Features", nameof(House.Size), "KindSlots")).Fit(training);
        var transformed = transform.Transform(context.Data.LoadFromEnumerable(queries));

        // The same slots by hand: the size, then one slot for each kind in the order of its first row.
        static float[] Slots(House row) =>
            [row.Size, .. Enumerable.Range(0, 10).Select(kind => row.Kind == "k" + kind ? 1f : 0f)];
        var expected = Example.Plan.Fit(Example.ToMatrix([.. rows.Select(Slots)]),
            [.. rows.Select(row => (double)row.Label)], cancellationToken: Token);

        var stored = transformed.GetColumn<VBuffer<float>>("Features").Select(row => (row.IsDense, row.GetValues().Length));
        Assert.Equal([.. Enumerable.Repeat((false, 2), 40), (false, 1)], stored);
        var fitted = Example.Plan.Fit(transform.Transform(training), cancellationToken: Token);
        Assert.Equal(expected.Predict(Example.ToMatrix([.. queries.Select(Slots)])),
            fitted.Predict(transformed, cancellationToken: Token));
    }

    [Fact]
    public void AnMLNetEvaluatorReadsTheScores()
    {
        var context = new MLContext(seed: 1);
        var view = DataViews.FromMatrix(Example.Matrix, [.. Example.Labels.Select(label => (double)label)]);
        var scored = new ScoredDataView(view, Example.Pipeline);

        var metrics = context.Regression.Evaluate(scored);

        // Both libraries start from the same Single labels and scores, and subtract, square and add them as Double.
        // Each of the two sums of n terms makes at most n + 3 roundings of 2^-53 on its way to the mean.
        // A square root halves the error and rounds once more.
        const double tolerance = 2 * (Example.Rows + 4) / (double)(1L << 53);
        double[] labels = [.. Example.Labels.Select(label => (double)label)];
        double[] scores = [.. Example.Scores.Select(score => (double)(float)score)];
        Close(Metrics.MeanAbsoluteError(labels, scores), metrics.MeanAbsoluteError);
        Close(Metrics.RootMeanSquaredError(labels, scores), metrics.RootMeanSquaredError);

        static void Close(double expected, double actual) => Assert.InRange(Math.Abs(actual / expected - 1), 0, tolerance);
    }

    [Fact]
    public void AnEmptyViewGivesNoScores()
    {
        var context = new MLContext(seed: 1);
        var empty = new ReusingView([], [], ReusingView.Dense);

        Assert.Empty(Example.Pipeline.Predict(empty, cancellationToken: Token));
        Assert.Empty(Example.Column<float>(new ScoredDataView(empty, Example.Pipeline), "Score"));
        Assert.Empty(Example.Column<float>(new ScoredDataView(
            DataViews.FromMatrix(Tensor.Create<double>([], [0, Example.Width])), Example.Pipeline), "Score"));
        Assert.Throws<ArgumentException>(() => Example.Plan.Fit(empty, cancellationToken: Token));
        Assert.Equal(0, empty.OpenCursors);

        // An ML.NET filter that removes every row also gives an empty view.
        var filtered = context.Data.FilterRowsByColumn(
            DataViews.FromMatrix(Example.Matrix, [.. Example.Labels.Select(label => (double)label)]), "Label", 1e6);
        Assert.Empty(Example.Pipeline.Predict(filtered, cancellationToken: Token));
    }

    [Fact]
    public void AScoredViewKeepsTheOtherColumnsAndTheRowIds()
    {
        var view = new ReusingView(Example.Features, Example.Labels, ReusingView.Sparse);
        var scored = new ScoredDataView(view, Example.Pipeline);
        var (label, score) = (scored.Schema["Label"], scored.Schema["Score"]);

        using var cursor = scored.GetRowCursor([label, score]);
        Assert.Equal(["Label", "Features"], view.Requested);
        Assert.False(cursor.IsColumnActive(scored.Schema["Features"]));
        Assert.Throws<InvalidOperationException>(() => cursor.GetGetter<VBuffer<float>>(scored.Schema["Features"]));
        Assert.Throws<InvalidOperationException>(() => cursor.GetGetter<double>(score));
        var (getLabel, getScore, getId) = (cursor.GetGetter<float>(label), cursor.GetGetter<float>(score), cursor.GetIdGetter());
        var scores = Example.Scores;
        for (var row = 0; cursor.MoveNext(); row++)
        {
            var (labelValue, scoreValue, id) = (0f, 0f, default(DataViewRowId));
            getScore(ref scoreValue);
            getLabel(ref labelValue);
            getId(ref id);
            Assert.Equal((Example.Labels[row], (float)scores[row], (ulong)(1000 + row)), (labelValue, scoreValue, id.Low));
        }
    }

    [Fact]
    public void ARowFromAnotherSchemaIsRefused()
    {
        var context = new MLContext(seed: 1);
        var pipeline = Pipeline.Start(Transforms.Standardize()).Then(Regressors.OrdinaryLeastSquares())
            .Fit(Tensor.Create<double>([1, 2, 3], [3, 1]), [1, 2, 3], cancellationToken: Token);
        var view = context.Data.LoadFromEnumerable([new FeaturesFirst { Features = [7], Other = [70] }]);
        var reordered = context.Data.LoadFromEnumerable([new OtherFirst { Features = [7], Other = [70] }]);
        var mapper = new FittedRegressionStage(pipeline).GetRowToRowMapper(view.Schema);
        var score = mapper.OutputSchema["Score"];

        using var cursor = view.GetRowCursor(view.Schema);
        Assert.True(cursor.MoveNext());
        var value = 0f;
        mapper.GetRow(cursor, [score]).GetGetter<float>(score)(ref value);
        Assert.Equal(7, value, 1e-5f);

        // Both columns have the type of the features, so only the schema shows that this is another column.
        using var other = reordered.GetRowCursor(reordered.Schema);
        Assert.Throws<ArgumentException>("input", () => mapper.GetRow(other, [score]));
    }

    [Fact]
    public void ANullArgumentIsRefusedWhereItIsSupplied()
    {
        Assert.Throws<ArgumentNullException>("model", () => new FittedRegressionStage(null!));
        Assert.Throws<ArgumentNullException>("regressor", () => new RegressionStage<RidgeRegressionModel>(null!));
        var stage = new FittedRegressionStage(Example.Pipeline);
        Assert.Throws<ArgumentNullException>("inputSchema", () => stage.GetOutputSchema(null!));
        Assert.Throws<ArgumentNullException>("inputSchema", () => stage.GetRowToRowMapper(null!));
        Assert.Throws<ArgumentNullException>("features", () => Example.Pipeline.Predict(DataViews.FromMatrix(Example.Matrix), null!,
            cancellationToken: Token));
    }

    [Fact]
    public void AStageChecksTheColumnTypesBeforeAFit()
    {
        var context = new MLContext(seed: 1);
        var stage = new RegressionStage<OrdinaryLeastSquaresRegressionModel>(Regressors.OrdinaryLeastSquares());

        Assert.Equal(["Features", "Label", "Score"], stage.GetOutputSchema(ShapeOf<Accepted>()).Select(column => column.Name));
        Refuse<NoLabel>("no column 'Label'");
        Refuse<ScalarFeatures>("'Features' must be");
        Refuse<VariableFeatures>("'Features' must be");
        Refuse<IntegerFeatures>("'Features' must be");
        Refuse<KeyFeatures>("'Features' must be");
        Refuse<TextLabel>("'Label' must be");
        Refuse<VectorLabel>("'Label' must be");
        Refuse<KeyLabel>("'Label' must be");

        void Refuse<T>(string message) where T : class, new() => Assert.Contains(message,
            Assert.Throws<ArgumentException>("inputSchema", () => stage.GetOutputSchema(ShapeOf<T>())).Message, StringComparison.Ordinal);

        // A mapping without inputs has the shape of its output class.
        SchemaShape ShapeOf<T>() where T : class, new() => context.Transforms
            .CustomMapping<object, T>((_, _) => { }, contractName: null).GetOutputSchema(new SchemaShape([]));
    }

    [Fact]
    public void AScoreThatSingleCannotHoldIsRefused()
    {
        var pipeline = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Mean())
            .Fit(Tensor.Create<double>([1, 2], [2, 1]), [1e300, 1e300], cancellationToken: Token);
        var view = DataViews.FromMatrix(Tensor.Create<double>([1], [1, 1]));

        Assert.Equal([1e300], pipeline.Predict(view, cancellationToken: Token));
        Assert.Throws<OverflowException>(() => Example.Column<float>(new ScoredDataView(view, pipeline), "Score"));
        Assert.Throws<OverflowException>(() => DataViews.FromMatrix(Tensor.Create<double>([1], [1, 1]), [1e300]));
    }

    private sealed class FeaturesFirst
    {
        [VectorType(1)]
        public float[] Features { get; set; } = [];

        [VectorType(1)]
        public float[] Other { get; set; } = [];
    }

    private sealed class OtherFirst
    {
        [VectorType(1)]
        public float[] Other { get; set; } = [];

        [VectorType(1)]
        public float[] Features { get; set; } = [];
    }

    private sealed class Accepted
    {
        [VectorType(2)]
        public double[] Features { get; set; } = [];

        public float Label { get; set; }
    }

    private sealed class NoLabel
    {
        [VectorType(2)]
        public float[] Features { get; set; } = [];
    }

    private sealed class ScalarFeatures
    {
        public float Features { get; set; }

        public float Label { get; set; }
    }

    private sealed class VariableFeatures
    {
        public float[] Features { get; set; } = [];

        public float Label { get; set; }
    }

    private sealed class IntegerFeatures
    {
        [VectorType(2)]
        public int[] Features { get; set; } = [];

        public float Label { get; set; }
    }

    private sealed class KeyFeatures
    {
        [VectorType(2)]
        [KeyType(3)]
        public uint[] Features { get; set; } = [];

        public float Label { get; set; }
    }

    private sealed class TextLabel
    {
        [VectorType(2)]
        public float[] Features { get; set; } = [];

        public string Label { get; set; } = "";
    }

    private sealed class VectorLabel
    {
        [VectorType(2)]
        public float[] Features { get; set; } = [];

        [VectorType(1)]
        public float[] Label { get; set; } = [];
    }

    private sealed class KeyLabel
    {
        [VectorType(2)]
        public float[] Features { get; set; } = [];

        [KeyType(3)]
        public uint Label { get; set; }
    }

    private sealed class House
    {
        public float Size { get; set; }

        public string Kind { get; set; } = "";

        public float Label { get; set; }
    }
}
