// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

public sealed class TextClassificationPipelineTests
{
    private static readonly FitOptions s_options = new() { Seed = 1729, MaxDegreeOfParallelism = 3 };
    private static readonly string[] s_training = ["red red", "blue", "red", "blue"];
    private static readonly double[] s_labels = [1, 0, 1, 0];
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void UnknownWordsAndEmptyDocumentsGiveTheInterceptProbability()
    {
        var start = TextPipeline.Start(Transforms.CountWords(minDocuments: 2));
        var classifier = start.Then(Classifiers.Logistic(1));
        var direct = classifier.Fit(s_training, s_labels, cancellationToken: Token);
        string[] test = ["green", "green", ""];
        Assert.Null(direct.Scaler);
        Assert.Equal(["blue", "red"], direct.WordCounter.Words);
        Assert.Equal(0, direct.WordCounter.Transform(test).StoredCount);
        var probabilities = direct.PredictProbabilities(test);
        Assert.All(probabilities, p => Assert.Equal(0.428100, p, 0.000001));
        Assert.Equal([0d, 0, 0], direct.PredictLabels(test));
        Assert.All(direct.PredictLogOdds(test), value => Assert.Equal(direct.Model.Intercept, value));

        string[] documents = [.. s_training, "green", "green"];
        double[] labels = [.. s_labels, 0, 1];
        var split = Splits.FromAssignments([-1, -1, -1, -1, 0, 0]);
        var scores = new ValidationScores(ValidationScore.BrierScore) { KeepModels = true };
        var report = Validation.CrossValidate(classifier, scores, documents, labels, split, cancellationToken: Token);
        var fitted = Assert.Single(report.FoldModels);
        Assert.Equal(direct.WordCounter.Words, fitted.WordCounter.Words);
        Assert.Equal(0, fitted.WordCounter.Transform(test).StoredCount);
        Assert.Equal(probabilities, fitted.PredictProbabilities(test));
        Assert.All(report.Predictions.Take(4), p => Assert.True(double.IsNaN(p)));
        Assert.Equal(probabilities.Take(2), report.Predictions.Skip(4));

        // The regression overloads still accept the same documents and split.
        var ridge = start.Then(Regressors.SparseRidge(1));
        var regression = Validation.CrossValidate(ridge, documents, labels, split, cancellationToken: Token);
        Assert.Equal(2, regression.Predictions.Count(double.IsFinite));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachGroupIsScoredByAClassifierTrainedOnTheOtherDocuments(bool scale)
    {
        // Each author wrote two documents. Only that author uses the word that names them.
        int[] authors = [0, 1, 2, 3, 4, 5, 0, 1, 2, 3, 4, 5];
        string[] documents =
        [
            "red red a", "blue blue b", "red c", "blue d", "red red red e", "blue f",
            "blue a", "red b", "blue blue c", "red red d", "blue e", "red f",
        ];
        double[] labels = [7, 2, 7, 2, 7, 2, 2, 7, 2, 7, 2, 7];
        var rule = new LabelRule(7, 2, threshold: 0.4, tieIsPositive: false);
        var actual = rule.EncodeTargets(labels);
        var counter = Transforms.CountWords(2);
        var start = TextPipeline.Start(counter);
        var logistic = Classifiers.Logistic(1, rule);
        var plan = (scale ? start.Then(Transforms.ScaleSparse()) : start).Then(logistic);
        var scores = new ValidationScores(ValidationScore.BrierScore, ValidationScore.Accuracy(rule))
        {
            KeepModels = true,
            IncludeTrainingScores = true,
        };
        var split = Splits.GroupKFold(3, authors);
        var draws = Splits.Repeat(split, 3);
        var single = Validation.CrossValidate(plan, scores, documents, labels, split, s_options, Token);
        var repeated = Validation.CrossValidateRepeated(plan, scores, documents, labels, draws, s_options, Token);
        var serial = Validation.CrossValidateRepeated(plan, scores, documents, labels, draws,
            s_options with { MaxDegreeOfParallelism = 1 }, Token);
        Assert.Equal(serial.Predictions, repeated.Predictions);
        Assert.Equal(serial.MeanPooledScore, repeated.MeanPooledScore);

        var expected = new List<TestPrediction>();
        for (var r = 0; r < draws.Repetitions; r++)
        {
            var run = repeated.Repetitions[r];
            var rows = draws.Draw(documents.Length, repeated.Seed, r);
            var pooled = new double[documents.Length];
            var correct = 0;
            for (var fold = 0; fold < rows.Count; fold++)
            {
                var train = rows[fold].TrainingRows;
                var test = rows[fold].TestRows;
                Assert.Equal(train, run.Splits[fold].TrainingRows);
                Assert.Equal(test, run.Splits[fold].TestRows);
                Assert.Empty(train.Select(i => authors[i]).Intersect(test.Select(i => authors[i])));

                var (probabilities, decisions) = CheckFit(run.FoldModels[fold], scale, rule,
                    train.Select(i => documents[i]).ToArray(), train.Select(i => labels[i]).ToArray(),
                    test.Select(i => documents[i]).ToArray(), run.Metrics[0].TrainingScores[fold].Value);
                for (var i = 0; i < test.Count; i++)
                {
                    var row = test[i];
                    expected.Add(new TestPrediction(r, fold, row, probabilities[i]));
                    pooled[row] = probabilities[i];
                    if (decisions[i] == labels[row])
                    {
                        correct++;
                    }

                    if (r == 0)
                    {
                        Assert.Equal(fold, single.FoldAssignments[row]);
                        Assert.Equal(probabilities[i], single.Predictions[row]);
                    }
                }
            }

            Assert.Equal(Metrics.BrierScore(actual, pooled), run.PooledScore);
            Assert.Equal((double)correct / documents.Length, run.Metrics[1].PooledScore.Value, 1e-14);
        }

        Assert.Equal(expected, repeated.Predictions);
        Assert.Equal(single.PooledScore, repeated.Repetitions[0].PooledScore);
    }

    private static (double[] Probabilities, double[] Decisions) CheckFit(
        FittedTextClassificationPipeline<LogisticClassificationModel> fitted, bool scale, LabelRule rule,
        string[] training, double[] trainingLabels, string[] query, double trainingScore)
    {
        // Fit the steps separately, using only the documents drawn for training.
        var words = Transforms.CountWords(2).Fit(training);
        var x = words.Transform(training);
        var z = words.Transform(query);
        var scaler = scale ? Transforms.ScaleSparse().Fit(x) : null;
        if (scaler is not null)
        {
            x = scaler.Transform(x);
            z = scaler.Transform(z);
        }

        var model = Classifiers.Logistic(1, rule).Fit(x, trainingLabels, cancellationToken: Token);
        var probabilities = model.PredictProbabilities(z);
        var decisions = model.PredictLabels(z);
        var odds = model.PredictLogOdds(z);
        Assert.Equal(words.Words, fitted.WordCounter.Words);
        Assert.Same(rule, fitted.LabelRule);
        if (scaler is null)
        {
            Assert.Null(fitted.Scaler);
        }
        else
        {
            Assert.Equal(scaler.Scales.ToArray(), fitted.Scaler!.Scales.ToArray());
        }

        Assert.Equal(probabilities, fitted.PredictProbabilities(query));
        Assert.Equal(decisions, fitted.PredictLabels(query));
        Assert.Equal(odds, fitted.PredictLogOdds(query));
        var buffer = new double[query.Length];
        fitted.PredictProbabilitiesInto(query, buffer);
        Assert.Equal(probabilities, buffer);
        fitted.PredictLabelsInto(query, buffer);
        Assert.Equal(decisions, buffer);
        fitted.PredictLogOddsInto(query, buffer);
        Assert.Equal(odds, buffer);
        Assert.Equal(Metrics.BrierScore(rule.EncodeTargets(trainingLabels), model.PredictProbabilities(x)),
            trainingScore);
        return (probabilities, decisions);
    }

    [Fact]
    public void ChangingTheTestWordsCannotChangeTheVocabularyOrScales()
    {
        var plan = TextPipeline.Start(Transforms.CountWords(2)).Then(Transforms.ScaleSparse())
            .Then(Classifiers.Logistic(1));
        var scores = new ValidationScores(ValidationScore.LogLoss) { KeepModels = true };
        var split = Splits.FromAssignments([-1, -1, -1, -1, 0, 0]);

        FittedTextClassificationPipeline<LogisticClassificationModel> Fit(string heldOut) =>
            Validation.CrossValidate(plan, scores, [.. s_training, heldOut, heldOut], [.. s_labels, 1, 0], split,
                cancellationToken: Token).FoldModels[0];

        var first = Fit("green");
        var second = Fit("red red red red orange");
        Assert.Equal(["blue", "red"], first.WordCounter.Words);
        Assert.Equal(first.WordCounter.Words, second.WordCounter.Words);
        Assert.Equal(first.Scaler!.Scales.ToArray(), second.Scaler!.Scales.ToArray());
        Assert.Equal(first.PredictLogOdds(s_training), second.PredictLogOdds(s_training));
    }

    [Fact]
    public void ScoreWeightsChangeOnlyTheScores()
    {
        var plan = TextPipeline.Start(Transforms.CountWords()).Then(Classifiers.Logistic(1, new LabelRule(0, 1)));
        var split = Splits.FromAssignments([0, 0, 1, 1]);
        var draws = Splits.Repeat(split, 2);
        var scores = new ValidationScores(ValidationScore.BrierScore);
        double[] weights = [1, 0, 2, 4];
        var weighted = scores.WithWeights(weights, WeightUse.ScoreOnly);
        var original = Validation.CrossValidate(plan, scores, s_training, s_labels, split, s_options, Token);
        var report = Validation.CrossValidate(plan, weighted, s_training, s_labels, split, s_options, Token);
        var repeated = Validation.CrossValidateRepeated(plan, weighted, s_training, s_labels, draws, s_options, Token);
        Assert.Equal(original.Predictions, report.Predictions);
        var expected = Metrics.BrierScore([0, 1, 0, 1], original.Predictions.ToArray(), weights);
        Assert.NotEqual(original.PooledScore, expected);
        Assert.Equal(expected, report.PooledScore);
        Assert.All(repeated.Repetitions, run => Assert.Equal(expected, run.PooledScore));
        Assert.All(repeated.Predictions, p => Assert.Equal(original.Predictions[p.Row], p.Value));
    }

    [Theory]
    [InlineData(WeightUse.FitOnly)]
    [InlineData(WeightUse.FitAndScore)]
    public void FittingWeightsAreRejectedBeforeLearningWords(WeightUse use)
    {
        var progress = new ValidationProgress();
        var plan = TextPipeline.Start(Transforms.CountWords(5)).Then(Classifiers.Logistic(1));
        var scores = new ValidationScores(ValidationScore.BrierScore) { Progress = progress };
        var weighted = scores.WithWeights([1, 1, 1, 1], use);
        var split = Splits.FromAssignments([0, 0, 1, 1]);
        Assert.Throws<NotSupportedException>(() => Validation.CrossValidate(
            plan, weighted, s_training, s_labels, split, cancellationToken: Token));
        Assert.Throws<NotSupportedException>(() => Validation.CrossValidateRepeated(
            plan, weighted, s_training, s_labels, Splits.Repeat(split, 2), cancellationToken: Token));
        Assert.Equal(0, progress.Read().FoldCount);
    }

    [Fact]
    public void FittingAndPredictionCheckDocumentsLabelsAndBufferLengths()
    {
        var start = TextPipeline.Start(Transforms.CountWords());
        Assert.Throws<ArgumentNullException>("classifier", () =>
            start.Then((ISparseBinaryClassifier<LogisticClassificationModel>)null!));
        var plan = start.Then(Classifiers.Logistic(1));
        Assert.Throws<ArgumentNullException>("documents", () => plan.Fit(null!, s_labels, cancellationToken: Token));
        Assert.Throws<ArgumentException>("documents", () => plan.Fit([], [], cancellationToken: Token));
        Assert.Throws<ArgumentException>("documents", () => plan.Fit(["", ""], [0, 1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(s_training, [0, 1], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(s_training, [0, 0, 0, 0], cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(s_training, [0, 1, 1, 2], cancellationToken: Token));

        var model = plan.Fit(s_training, s_labels, cancellationToken: Token);
        Assert.Throws<ArgumentNullException>("documents", () => model.PredictLabels(null!));
        Assert.Throws<ArgumentException>("documents", () => model.PredictProbabilities(["text", null!]));
        Assert.Throws<ArgumentException>("destination", () => model.PredictLogOddsInto(s_training, new double[2]));
        Assert.Throws<ArgumentException>("destination", () => model.PredictLabelsInto(s_training, new double[3]));
        Assert.Throws<ArgumentException>("destination", () =>
            model.PredictProbabilitiesInto(s_training, new double[5]));
    }

    [Fact]
    public void ValidationChecksAllDocumentsLabelsAndScoreRules()
    {
        var plan = TextPipeline.Start(Transforms.CountWords()).Then(Classifiers.Logistic(1));
        var split = Splits.FromAssignments([0, 0, 1, 1]);
        var scores = new ValidationScores(ValidationScore.LogLoss);
        var wrong = new ValidationScores(ValidationScore.Accuracy(new LabelRule(0, 1)));
        Assert.Throws<ArgumentNullException>("classifier", () =>
            Validation.CrossValidate<LogisticClassificationModel>(classifier: null!, scores: scores,
                documents: s_training, targets: s_labels, split: split, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("scores", () => Validation.CrossValidate(
            plan, null!, s_training, s_labels, split, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("targets", () => Validation.CrossValidate(
            plan, scores, s_training, null!, split, cancellationToken: Token));
        Assert.Throws<ArgumentException>("documents", () => Validation.CrossValidate(
            plan, scores, ["red", "blue", null!, "blue"], s_labels, split, cancellationToken: Token));
        Assert.Throws<ArgumentException>("scores", () => Validation.CrossValidate(
            plan, wrong, s_training, s_labels, split, cancellationToken: Token));
        Assert.Throws<ArgumentException>("split", () => Validation.CrossValidate(
            plan, scores, s_training, s_labels, Splits.FromAssignments([0, 1, 0, 1]), cancellationToken: Token));
        Assert.Throws<ArgumentException>("documents", () => Validation.CrossValidateRepeated(
            plan, scores, ["red", "blue", null!, "blue"], s_labels, Splits.Repeat(split, 2), cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => Validation.CrossValidateRepeated(
            plan, scores, s_training, [0, 1], Splits.Repeat(split, 2), cancellationToken: Token));
    }

    [Fact]
    public void CancellationStopsFittingAndBothValidationCalls()
    {
        var plan = TextPipeline.Start(Transforms.CountWords()).Then(Classifiers.Logistic(1));
        var scores = new ValidationScores(ValidationScore.BrierScore);
        var split = Splits.FromAssignments([0, 0, 1, 1]);
        using var source = new CancellationTokenSource();
        source.Cancel();
        var token = source.Token;
        Assert.Throws<OperationCanceledException>(() => plan.Fit(s_training, s_labels, cancellationToken: token));
        Assert.Throws<OperationCanceledException>(() => Validation.CrossValidate(
            plan, scores, s_training, s_labels, split, cancellationToken: token));
        Assert.Throws<OperationCanceledException>(() => Validation.CrossValidateRepeated(
            plan, scores, s_training, s_labels, Splits.Repeat(split, 2), cancellationToken: token));
    }
}
