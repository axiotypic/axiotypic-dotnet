// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Training keeps Double targets. Only a label that the caller asks for is rounded to Single.</summary>
/// <remarks>Single has a 24-bit significand, so it holds 2^24 = 16,777,216 but not the next whole number.</remarks>
public sealed class LabelPrecisionTests
{
    private const double Target = 16_777_217;

    private static readonly Tensor<double> s_matrix = Tensor.Create<double>([1], [1, 1]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AFitToAViewKeepsATargetThatSingleCannotHold()
    {
        var view = DataViews.FromMatrix(s_matrix, [Target]);

        Assert.Equal(NumberDataViewType.Double, view.Schema["Label"].Type);
        Assert.Equal([Target], Regressors.Mean().Fit(s_matrix, [Target], cancellationToken: Token).Predict(s_matrix));
        Assert.Equal([Target], Regressors.Mean().Fit(view, cancellationToken: Token).Predict(s_matrix));
        var stage = new RegressionStage<MeanRegressionModel>(Regressors.Mean());
        Assert.Equal([Target], stage.Fit(view).Model.Predict(s_matrix));
    }

    [Fact]
    public void AFitToAViewHasTheBitsOfAFitToTheMatrix()
    {
        // No target here is a Single, so a fit to rounded targets would give other scores.
        double[] targets = [.. Example.Labels.Select(label => label + 0.1)];
        Assert.DoesNotContain(targets, target => target == (float)target);

        var direct = Example.Plan.Fit(Example.Matrix, targets, cancellationToken: Token).Predict(Example.Matrix);
        var fromView = Example.Plan.Fit(DataViews.FromMatrix(Example.Matrix, targets), cancellationToken: Token).Predict(Example.Matrix);
        var rounded = Example.Plan.Fit(Example.Matrix, [.. targets.Select(target => (double)(float)target)], cancellationToken: Token)
            .Predict(Example.Matrix);

        Assert.Equal(direct, fromView);
        Assert.NotEqual(direct, rounded);
    }

    [Fact]
    public void AnEvaluatorReadsTheRoundedCopy()
    {
        var context = new MLContext(seed: 1);
        var test = DataViews.FromMatrix(s_matrix, [Target]);
        var model = Regressors.Mean().Fit(s_matrix, [Target - 1], cancellationToken: Token);
        var scored = new ScoredDataView(test, model);

        // The evaluator does not accept the Double label, so nothing is rounded unless the caller asks.
        Assert.Throws<ArgumentOutOfRangeException>(() => context.Regression.Evaluate(scored));

        // The copy rounds the target to the prediction, which hides an error of 1.
        var metrics = context.Regression.Evaluate(scored.WithSingleLabel(), labelColumnName: "SingleLabel");
        Assert.Equal(0, metrics.MeanAbsoluteError);
        Assert.Equal(1, Metrics.MeanAbsoluteError([Target], model.Predict(test, cancellationToken: Token)));
    }

    [Fact]
    public void CrossValidationTrainsOnTheDoubleLabel()
    {
        var context = new MLContext(seed: 1);
        var rows = Tensor.Create<double>([.. Enumerable.Range(0, 30).Select(row => (double)row)], [30, 1]);
        var view = DataViews.FromMatrix(rows, [.. Enumerable.Repeat(Target, 30)]).WithSingleLabel();

        var folds = context.Regression.CrossValidate(view, new RegressionStage<MeanRegressionModel>(Regressors.Mean()), 3,
            labelColumnName: "SingleLabel");

        Assert.Equal(3, folds.Count);
        Assert.All(folds, fold => Assert.Equal(Target, ((FittedRegressionStage)fold.Model).Model.Predict(s_matrix)[0], 1e-6));
    }

    [Fact]
    public void ASingleLabelIsAddedAfterTheColumnsOfTheView()
    {
        var view = DataViews.FromMatrix(Tensor.Create<double>([1, 2, 3, 4], [2, 2]), [Target, -0.1], ["a", "b"]);
        var copy = view.WithSingleLabel();

        Assert.Equal(["Features", "Label", "SingleLabel"], copy.Schema.Select(column => column.Name));
        Assert.Equal((2, false), (copy.GetRowCount(), copy.CanShuffle));
        Assert.Equal([Target, -0.1], Example.Column<double>(copy, "Label"));
        Assert.Equal([16_777_216f, -0.1f], Example.Column<float>(copy, "SingleLabel"));
        Assert.Equal([[1, 2], [3, 4]], Example.Vectors<double>(copy, "Features"));
        Assert.True(copy.Schema["Features"].HasSlotNames());

        var hidden = view.WithSingleLabel(output: "Label");
        Assert.True(hidden.Schema[1].IsHidden);
        Assert.Equal([16_777_216f, -0.1f], Example.Column<float>(hidden, "Label"));

        // A label that is already Single passes through, and only the columns in use are read.
        var reusing = new ReusingView(Example.Features, Example.Labels, ReusingView.Dense);
        Assert.Equal(Example.Labels, Example.Column<float>(reusing.WithSingleLabel(), "SingleLabel"));
        Assert.Equal(["Label"], reusing.Requested);
        Assert.Equal(0, reusing.OpenCursors);
    }

    [Fact]
    public void AConversionRefusesOnlyAFiniteLabelThatWouldBecomeInfinite()
    {
        var rows = Tensor.Create<double>([1, 2, 3], [3, 1]);
        var large = DataViews.FromMatrix(rows, [1, 1e300, 2]);

        Assert.Equal([1, 1e300, 2], Example.Column<double>(large, "Label"));
        Assert.Equal([1, 1e300, 2], Example.Column<double>(large.WithSingleLabel(), "Label"));
        Assert.Throws<OverflowException>(() => Example.Column<float>(large.WithSingleLabel(), "SingleLabel"));
        double[] special = [double.NaN, double.PositiveInfinity, float.MaxValue];
        Assert.Equal([float.NaN, float.PositiveInfinity, float.MaxValue],
            Example.Column<float>(DataViews.FromMatrix(rows, special).WithSingleLabel(), "SingleLabel"));

        // A fit still refuses a target that is not finite.
        Assert.Throws<InvalidDataException>(() => Regressors.Mean().Fit(DataViews.FromMatrix(rows, special), cancellationToken: Token));
    }

    [Fact]
    public void AConversionChecksItsColumns()
    {
        var view = DataViews.FromMatrix(s_matrix, [Target]);

        Assert.Throws<ArgumentNullException>("view", () => DataViews.WithSingleLabel(null!));
        Assert.Throws<ArgumentNullException>("label", () => view.WithSingleLabel(null!));
        Assert.Throws<ArgumentException>("label", () => view.WithSingleLabel("Absent"));
        Assert.Throws<ArgumentException>("label", () => view.WithSingleLabel("Features"));
        Assert.Throws<ArgumentException>("label", () => new KeyColumn(["a"], [0]).ToDataView("Key").WithSingleLabel("Key"));
        Assert.Throws<ArgumentException>("output", () => view.WithSingleLabel(output: ""));
    }
}
