// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class ReadOnlyListsTests
{
    [Fact]
    public void ACallerCannotChangeTheWordsThatWillBeSaved()
    {
        var counter = Transforms.CountWords().Fit(["one two"]);
        TryReplaceFirst(counter.Words, "other");
        Assert.Equal(["one", "two"], counter.Words);
    }

    [Fact]
    public void ACallerCannotChangeThePrimaryScore()
    {
        var scores = new ValidationScores(ValidationScore.RootMeanSquaredError);
        TryReplaceFirst(scores.All, ValidationScore.LogLoss);
        Assert.Same(ValidationScore.RootMeanSquaredError, scores.Primary);
    }

    [Fact]
    public void ACallerCannotChangeAPredictionOrItsTestCount()
    {
        double[] y = [1, 3];
        var report = Validation.CrossValidateRepeated(Regressors.Mean(), Tensor.Create(y, [2, 1]), y,
            Splits.Repeat(Splits.KFold(2, shuffle: false), 1), cancellationToken: TestContext.Current.CancellationToken);
        TryReplaceFirst(report.Predictions, default);
        TryReplaceFirst(report.TestCounts, 0);
        Assert.Equal(new TestPrediction(0, 0, 0, 3), report.Predictions[0]);
        Assert.Equal([1, 1], report.TestCounts);
    }

    [Fact]
    public void ACallerCannotChangeTheWinningThresholdScore()
    {
        var search = new ThresholdSearch(ValidationScore.Accuracy(new LabelRule()));
        var curve = search.Find([0, 0], [0.2, 0.5]);
        TryReplaceFirst(curve.Points, default);
        Assert.Equal(1, curve.BestScore);
    }

    [Fact]
    public void ACallerCannotChangeTheClassesOrTheirShares()
    {
        var token = TestContext.Current.CancellationToken;
        var classes = new ClassLabels("A", "B");
        TryReplaceFirst(classes.Labels, "C");
        Assert.Equal(["A", "B"], classes.Labels);

        string[] y = ["A", "B", "A", "B"];
        var x = Tensor.Create(new double[] { 1, 2, 3, 4 }, [4, 1]);
        var plan = Classifiers.ClassShares(classes);
        var model = plan.Fit(x, y, cancellationToken: token);
        TryReplaceFirst(model.Shares, 1);
        Assert.Equal([0.5, 0.5], model.Shares);

        var report = Validation.CrossValidate(new(ValidationScore.LogLoss), plan, x, y, Splits.KFold(2, shuffle: false),
            cancellationToken: token);
        TryReplaceFirst(report.PredictedLabels, "B");
        Assert.Equal(["A", "A", "A", "A"], report.PredictedLabels);
    }

    private static void TryReplaceFirst<T>(IReadOnlyList<T> values, T replacement)
    {
        try
        {
            if (values is ICollection { SyncRoot: IList<T> storage })
            {
                storage[0] = replacement;
            }
        }
        catch (NotSupportedException)
        {
            // Immutable collections can refuse the synchronization object or the write.
        }
    }
}
