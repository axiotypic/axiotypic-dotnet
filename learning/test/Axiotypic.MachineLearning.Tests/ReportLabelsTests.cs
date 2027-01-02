// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

// None of these reports keeps a fitted model, so they alone must say which label the probabilities are about.
public sealed class ReportLabelsTests
{
    private const string Note = "The positive label is 0 and the negative label is 7.";
    private static readonly LabelRule s_rule = new(positiveLabel: 0, negativeLabel: 7, threshold: 0.9);
    private static readonly double[] s_labels = [7, 0, 7, 0, 0, 7, 7, 0];
    private static readonly double[] s_weights = [1, 2, 1, 1, 3, 1, 1, 1];
    private static readonly string[] s_documents = ["a", "b", "a", "b", "b", "a", "b", "a"];
    private static readonly Tensor<double> s_dense = Tensor.Create<double>([1, 2, 3, 4, 5, 6, 7, 8], [8, 1]);
    private static readonly SparseMatrix<double> s_sparse = SparseMatrix.FromCoordinates<double>(8, 1,
        [0, 1, 2, 3, 4, 5, 6, 7], [0, 0, 0, 0, 0, 0, 0, 0], [1, 2, 3, 4, 5, 6, 7, 8]);
    private static readonly ValidationSplit s_split = Splits.KFold(2, shuffle: false);
    private static readonly SplitSequence s_draws = Splits.Repeat(s_split, 2);
    private static readonly ValidationScores s_scores = new(ValidationScore.BrierScore);
    private static readonly FitOptions s_options = new() { Seed = 42 };
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void OneRunKeepsTheLabelsForEveryKindOfFeatures()
    {
        var plan = Classifiers.PositiveShare(s_rule);
        var words = TextPipeline.Start(Transforms.CountWords(minDocuments: 1)).Then(plan);
        CrossValidationResult[] reports =
        [
            Validation.CrossValidate(plan, s_dense, s_labels, s_split, cancellationToken: Token),
            Validation.CrossValidate(plan, s_sparse, s_labels, s_split, Metrics.BrierScore, cancellationToken: Token),
            Validation.CrossValidateWeighted(plan, s_dense, s_labels, s_weights, s_split, cancellationToken: Token),
            Validation.CrossValidate(s_scores, plan, s_dense, s_labels, s_split, s_options, Token),
            Validation.CrossValidate(s_scores, plan, s_sparse, s_labels, s_split, s_options, Token),
            Validation.CrossValidate(words, s_scores, s_documents, s_labels, s_split, s_options, Token),
        ];
        Assert.All(reports, report =>
        {
            Assert.Equal((0, 7), (report.PositiveLabel, report.NegativeLabel));
            Assert.Contains(Note, report.ToString(), StringComparison.Ordinal);
            if (report is CrossValidationResult<PositiveShareClassificationModel> named)
            {
                Assert.Empty(named.FoldModels);
            }
        });

        // The report alone is enough to score its probabilities again.
        var brier = reports[3];
        var rule = new LabelRule(brier.PositiveLabel!.Value, brier.NegativeLabel!.Value);
        Assert.Equal(brier.PooledScore, Metrics.BrierScoreFromLabels(s_labels, brier.Predictions.ToArray(), rule));
    }

    [Fact]
    public void RepeatedRunsSearchesAndCurvesKeepTheLabels()
    {
        // The plans share the labels but not the threshold.
        IBinaryClassifier<PositiveShareClassificationModel>[] plans =
            [Classifiers.PositiveShare(s_rule), Classifiers.PositiveShare(new LabelRule(0, 7, 0.2))];

        var best = Validation.SelectBest(s_scores, plans, s_dense, s_labels, s_split, s_options, Token);
        Check(best.PositiveLabel, best.NegativeLabel, best);
        Assert.Empty(best.FoldModels);

        var single = Validation.SelectBest(plans, s_dense, s_labels, s_split, Metrics.BrierScore, BestScore.Smallest,
            options: s_options, cancellationToken: Token);
        Check(single.PositiveLabel, single.NegativeLabel, single);

        var nested = Validation.EvaluateSelection(s_scores, plans, s_dense, s_labels, s_split, _ => s_split, s_options, Token);
        Check(nested.Outer.PositiveLabel, nested.Outer.NegativeLabel, nested);

        var repeated = Validation.CrossValidateRepeated(plans[0], s_dense, s_labels, s_draws, s_scores, s_options, Token);
        Check(repeated.PositiveLabel, repeated.NegativeLabel, repeated);

        var bestRepeated = Validation.SelectBestRepeated(plans, s_dense, s_labels, s_draws, s_scores, s_options, Token);
        Check(bestRepeated.Best.PositiveLabel, bestRepeated.Best.NegativeLabel, bestRepeated);

        var nestedRepeated = Validation.EvaluateSelectionRepeated(plans, s_dense, s_labels, s_draws, _ => s_draws, s_scores,
            s_options, Token);
        Check(nestedRepeated.Outer.PositiveLabel, nestedRepeated.Outer.NegativeLabel, nestedRepeated);

        var sizes = Validation.LearningCurve(s_scores, [1.0], plans[0], s_dense, s_labels, s_draws, s_options, Token);
        Assert.Equal((0, 7), (sizes.PositiveLabel, sizes.NegativeLabel));
        var settings = Validation.ValidationCurve(s_scores, SearchSpace.Grid([0.2, 0.9]),
            threshold => Classifiers.PositiveShare(new LabelRule(0, 7, threshold)), s_dense, s_labels, s_draws, s_options, Token);
        Assert.Equal((0, 7), (settings.PositiveLabel, settings.NegativeLabel));

        static void Check(double? positive, double? negative, IContentSource report)
        {
            Assert.Equal((0, 7), (positive, negative));
            Assert.Contains(Note, report.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ANestedThresholdSearchNamesTheEventAndKeepsTheRuleOfEachFold()
    {
        // The outer folds train on different costs, so the second flags every row and the first flags none.
        var rule = new LabelRule(0, 7);
        double[] labels = [7, 7, 0, 7, 0, 0, 7, 7, 0, 7, 0, 0];
        double[] weights = [1, 1, 1, 1, 1, 1, 10, 10, 1, 10, 1, 1];
        var search = new ThresholdSearch(ValidationScore.TotalCost(rule, 1, 4)).WithWeights(weights, WeightUse.ScoreOnly);
        var result = Validation.EvaluateThreshold(Classifiers.PositiveShare(rule), Tensor.Create(new double[12], [12, 1]),
            labels, s_split, _ => s_split, search, s_options, Token);

        Assert.Equal((0, 7), (result.Outer.PositiveLabel, result.Outer.NegativeLabel));
        Assert.Equal([new LabelRule(0, 7, 1, false), new LabelRule(0, 7, 1.0 / 3)],
            result.Selections.Select(selection => selection.LabelRule));
        Assert.All(result.Outer.Predictions, probability => Assert.Equal(0.5, probability));
        Assert.Equal([7, 7, 7, 7, 7, 7, 0, 0, 0, 0, 0, 0], result.Decisions);

        // No single cutoff gives both decisions for the same probability, so the notes must not suggest one.
        var table = Assert.IsType<TableBlock>(Assert.Single(result.ToContent(ContentOptions.Default).Blocks));
        string[] notes = [.. table.Notes.Select(note => note.ToString())];
        Assert.Contains(Note, notes);
        Assert.Contains("Threshold is the probability cutoff chosen for each outer fold.", notes);
        Assert.Equal(["", ""], table.Rows.TakeLast(2).Select(row => row[2].ToString()));

        var selected = Validation.SelectThreshold(Classifiers.PositiveShare(rule), s_dense, s_labels, s_split,
            new ThresholdSearch(ValidationScore.Accuracy(rule)), s_options, Token);
        Assert.Contains(Note, selected.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void OtherPlansHaveNoPositiveLabel()
    {
        IRegressor<MeanRegressionModel>[] plans = [Regressors.Mean()];
        var single = Validation.CrossValidate(plans[0], s_dense, s_labels, s_split, cancellationToken: Token);
        var best = Validation.SelectBest(s_error, plans, s_dense, s_labels, s_split, s_options, Token);
        var repeated = Validation.CrossValidateRepeated(plans[0], s_dense, s_labels, s_draws, s_error, s_options, Token);
        var curve = Validation.LearningCurve(s_error, [1.0], plans[0], s_dense, s_labels, s_draws, s_options, Token);
        Assert.All([single.PositiveLabel, single.NegativeLabel, best.PositiveLabel, best.NegativeLabel,
            repeated.PositiveLabel, repeated.NegativeLabel, curve.PositiveLabel, curve.NegativeLabel],
            label => Assert.Null(label));

        string[] classes = ["a", "b", "a", "b", "a", "b", "a", "b"];
        var several = Validation.CrossValidate(new ValidationScores(ValidationScore.LogLoss),
            Classifiers.ClassShares(new ClassLabels("a", "b")), s_dense, classes, s_split, s_options, Token);
        Assert.All(new IContentSource[] { single, best, repeated, several },
            report => Assert.DoesNotContain("positive label", report.ToString(), StringComparison.Ordinal));
    }

    private static readonly ValidationScores s_error = new(ValidationScore.MeanAbsoluteError);
}
