// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

/// <summary>Checks the package guide on choosing columns. GuideExampleTests.fs has the same example in F#.</summary>
public sealed class GuideExampleTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AClassifierFitsOnlyTheColumnsThatTheLassoChose()
    {
        // Hours of practice, hours of sleep and height in centimeters.
        var students = Tensor.Create<double>(
            [1, 7, 171, 2, 8, 160, 3, 6, 182, 4, 9, 168, 5, 7, 175, 6, 6, 163, 7, 8, 170, 8, 7, 181, 9, 9, 165, 10, 8, 174],
            [10, 3]);
        double[] passed = [0, 0, 0, 0, 1, 0, 1, 1, 1, 1];
        var plan = Pipeline.Start(Transforms.Standardize()).Then(new ChooseThenFit(choosePenalty: 2, fitPenalty: 1));
        var fitted = plan.Fit(students, passed, cancellationToken: Token);
        Assert.Equal([0], fitted.Model.Kept);

        var others = Tensor.Create<double>([3, 8, 170, 8, 6, 165], [2, 3]);
        var chances = fitted.PredictProbabilities(others);

        // The same as a fit to the first column alone.
        var hours = Tensor.Create<double>([1, 2, 3, 4, 5, 6, 7, 8, 9, 10], [10, 1]);
        var alone = Pipeline.Start(Transforms.Standardize()).Then(Classifiers.Logistic(1))
            .Fit(hours, passed, cancellationToken: Token).PredictProbabilities(Tensor.Create<double>([3, 8], [2, 1]));
        Assert.Equal(alone[0], chances[0], 1e-12);
        Assert.Equal(alone[1], chances[1], 1e-12);
        Assert.Equal(0.240, chances[0], 5e-4);
        Assert.Equal(0.760, chances[1], 5e-4);

        // With a large penalty no column is left, and each probability is the share of students who passed.
        var none = Pipeline.Start(Transforms.Standardize()).Then(new ChooseThenFit(choosePenalty: 100, fitPenalty: 1))
            .Fit(students, passed, cancellationToken: Token);
        Assert.Empty(none.Model.Kept);
        Assert.Equal([0.5, 0.5], none.PredictProbabilities(others));
    }

    [Fact]
    public void ChoosingColumnsFromAllRowsMakesNoiseLookUseful()
    {
        // The labels have nothing to do with the columns, so the area under the curve should be near 0.5.
        var (chosenFirst, chosenInside) = (0.0, 0.0);
        for (var set = 0u; set < 10; set++)
        {
            var random = new Philox(1498, set);
            var values = new double[100 * 1000];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = random.NextDouble();
            }

            var noise = Tensor.Create(values, [100, 1000]);
            double[] labels = [.. Enumerable.Range(0, 100).Select(row => row % 2.0)];
            var folds = Splits.StratifiedKFold(5, labels);
            var options = new FitOptions { Seed = set };

            var kept = Pipeline.Start(Transforms.Standardize()).Then(new ChooseThenFit(8, 1))
                .Fit(noise, labels, cancellationToken: Token).Model.Kept;
            var chosen = ChosenColumns.Select(noise, [.. kept]);
            chosenFirst += Area(Pipeline.Start(Transforms.Standardize()).Then(Classifiers.Logistic(1)), chosen) / 10;
            chosenInside += Area(Pipeline.Start(Transforms.Standardize()).Then(new ChooseThenFit(8, 1)), noise) / 10;

            double Area<TModel>(ClassificationPipeline<TModel> plan, Tensor<double> features)
                where TModel : class, IBinaryClassificationModel
                => Validation.CrossValidate(plan, features, labels, folds, Metrics.AreaUnderRocCurve, options,
                    cancellationToken: Token).MeanFoldScore;
        }

        Assert.Equal(0.97, chosenFirst, 5e-3);
        Assert.Equal(0.53, chosenInside, 5e-3);
    }

    private sealed class ChooseThenFit(double choosePenalty, double fitPenalty) : BinaryClassifier<ChosenColumns>
    {
        protected override ChosenColumns FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
            FitOptions options, CancellationToken cancellationToken)
        {
            // The targets are 1 and 0 here, so the lasso can fit them as numbers.
            var slopes = Regressors.Lasso(choosePenalty).FitSpan(features, targets, options, cancellationToken).Slopes;
            var kept = new List<int>();
            for (var column = 0; column < slopes.Length; column++)
            {
                if (slopes[column] != 0)
                {
                    kept.Add(column);
                }
            }

            int[] columns = [.. kept];
            IBinaryClassificationModel model = columns.Length == 0
                ? Classifiers.PositiveShare().FitSpan(features, targets, options, cancellationToken)
                : Classifiers.Logistic(fitPenalty)
                    .FitSpan(ChosenColumns.Select(features, columns), targets, options, cancellationToken);
            return new(slopes.Length, columns, model, LabelRule);
        }
    }

    private sealed class ChosenColumns(int featureCount, int[] kept, IBinaryClassificationModel model, LabelRule rule)
        : BinaryClassificationModel(featureCount, rule)
    {
        public IReadOnlyList<int> Kept => kept;

        public static Tensor<double> Select(in ReadOnlyTensorSpan<double> features, int[] columns)
        {
            var rows = (int)features.Lengths[0];
            var values = new double[rows * columns.Length];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = features[i / columns.Length, columns[i % columns.Length]];
            }

            return Tensor.Create(values, [rows, columns.Length]);
        }

        // With no column left, the model ignores the features.
        protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
            => model.PredictLogOddsInto(kept.Length == 0 ? features : Select(features, kept), destination);
    }
}
