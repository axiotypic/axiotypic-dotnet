// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>The C# half of a check that a pipeline saved in one language gives the same predictions in the other.</summary>
/// <remarks>
/// The F# test project starts each test here in a new process, and gives both languages one folder. The files in it are
/// <c>*.pipeline</c>, and <c>*.bits</c> for the predictions as they were before the pipeline was saved. For a classifier
/// those are the log odds, then the probabilities, then the labels. For several classes they are the probabilities, then
/// the positions of the predicted classes. For clusters they are the centers, then the components if there is a
/// projection, then the cluster numbers.
/// Run alone, each test uses its own folder and does both halves.
/// </remarks>
public sealed class PipelineExchangeTests
{
    private const string FolderVariable = "AXIOTYPIC_PIPELINE_EXCHANGE";

    // A factorial design has means of 0 and scales of 1. The ridge slopes are 2 and 2/3, so they cancel on the first
    // new row, and the model must solve again.
    private static readonly double[] s_x = [-1, -1, -1, 1, 1, -1, 1, 1, -1, -1, -1, 1, 1, -1, 1, 1];
    private static readonly double[] s_y = [-3, -1, 3, 5, -3, -1, 3, 5];
    private static readonly string[] s_documents =
        ["Red apple", "GREEN apple", "red cafe\u0301", "no fruit", "CAF\u00c9 \u039f\u0394\u039f\u03a3", "", "apple apple", "I\u0307"];

    // Mixed case, accents, an empty document and words that no training document has.
    private static readonly string[] s_newDocuments =
        ["red red apple", "Caf\u00e9 \u03bf\u03b4\u03bf\u03c2!", "", "\u0130 bird", "rEd APPLE", "bird song"];
    private static readonly LabelRule s_rule = new(positiveLabel: 3, negativeLabel: -2, threshold: 0.4, tieIsPositive: false);

    // Not in alphabetical order, and two of them differ only in case.
    private static readonly ClassLabels s_classes = new("b", "a", "\u00e9 \"1\"", "B");
    private static readonly double[] s_uneven = [0.1, 7, 0.4, -3, 1.9, 8, 2.2, 6, -1.3, 2, 0.7, 11, 5.1, -4, 0.3, 9];

    [Fact]
    public void Save() => InFolder(folder =>
    {
        SaveAll(folder);
        Assert.Equal(58, Directory.GetFiles(folder).Length);
    });

    [Fact]
    public void Load() => InFolder(folder =>
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is null)
        {
            SaveAll(folder);
        }

        Check<RidgeRegressionModel>("ridge");
        Check<RidgeRegressionModel>("solved");
        Check<RidgeRegressionModel>("uneven");
        Check<OrdinaryLeastSquaresRegressionModel>("leastSquares");
        Check<MeanRegressionModel>("mean");
        CheckSparse("sparse", SparsePipeline.Load<SparseRidgeRegressionModel>);
        CheckSparse("smallSparse", SparseRidgeRegressionModel.Load);
        foreach (var (name, includesPairs, weighted) in new[]
            { ("text", false, false), ("textPairs", true, false), ("textWeights", false, true) })
        {
            using var file = File.OpenRead(Path.Combine(folder, name + ".pipeline"));
            var text = TextPipeline.Load<SparseRidgeRegressionModel>(file);
            Assert.Equal(includesPairs, text.WordCounter.IncludesPairs);
            Assert.Equal(weighted, text.Weighter is not null);
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), Bits(text.Predict(s_newDocuments)));
        }

        CheckClassifier("classifier", Pipeline.LoadClassifier<LogisticClassificationModel>,
            model => model.LabelRule, model => Outputs(model));
        CheckClassifier("sparseClassifier", SparsePipeline.LoadClassifier<LogisticClassificationModel>,
            model => model.LabelRule, model => SparseOutputs(model));
        CheckClassifier("classifierAlone", LogisticClassificationModel.Load,
            model => model.LabelRule, model => [.. Outputs(model), .. SparseOutputs(model)]);

        CheckClassifier("textClassifier", TextPipeline.LoadClassifier<LogisticClassificationModel>,
            model => model.LabelRule, TextOutputs);
        CheckClassifier("scaledTextClassifier", TextPipeline.LoadClassifier<LogisticClassificationModel>,
            model => model.LabelRule, TextOutputs);
        CheckClassifier("pairClassifier", TextPipeline.LoadClassifier<LogisticClassificationModel>,
            model => model.LabelRule, TextOutputs);
        CheckClassifier("weightClassifier", TextPipeline.LoadClassifier<LogisticClassificationModel>,
            model => model.LabelRule, TextOutputs);

        using (var file = File.OpenRead(Path.Combine(folder, "threshold.pipeline")))
        {
            var model = Pipeline.LoadClassifier<PositiveShareClassificationModel>(file);
            Assert.Equal(new LabelRule(3, -2, 0.5, true), model.LabelRule);
            var probabilities = model.PredictProbabilities(NewRows());
            var labels = model.PredictLabels(NewRows());
            Assert.All(probabilities, p => Assert.Equal(0.5, p));
            Assert.All(labels, label => Assert.Equal(3, label));
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, "threshold.bits")), Bits([.. probabilities, .. labels]));
        }

        using (var file = File.OpenRead(Path.Combine(folder, "clusters.pipeline")))
        {
            var pipeline = FittedKMeansPipeline.Load(file);
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, "clusters.bits")), Bits(ClusterOutputs(pipeline)));
        }

        using (var file = File.OpenRead(Path.Combine(folder, "centers.pipeline")))
        {
            // The new row of zeros is equally far from both centers.
            var model = KMeansModel.Load(file);
            Assert.Equal([1, 0, -1, 0], Values(model.Centers));
            Assert.Equal(0, model.Assign(NewRows())[1]);
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, "centers.bits")), Bits(CenterOutputs(model)));
        }

        // Every probability lies on the threshold. The search chose the first rule, and the plan had the second.
        CheckTextTie("textThreshold", tieIsPositive: true, expected: 3);
        CheckTextTie("textTie", tieIsPositive: false, expected: -2);

        void CheckTextTie(string name, bool tieIsPositive, double expected)
        {
            using var file = File.OpenRead(Path.Combine(folder, name + ".pipeline"));
            var model = TextPipeline.LoadClassifier<LogisticClassificationModel>(file);
            Assert.Equal(new LabelRule(3, -2, 0.5, tieIsPositive), model.LabelRule);
            var probabilities = model.PredictProbabilities(s_newDocuments);
            var labels = model.PredictLabels(s_newDocuments);
            Assert.All(probabilities, p => Assert.Equal(0.5, p));
            Assert.All(labels, label => Assert.Equal(expected, label));
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), Bits([.. probabilities, .. labels]));
        }

        CheckMulticlass("multiclass", Pipeline.LoadMulticlassClassifier<MultinomialLogisticClassificationModel>);
        CheckMulticlass("multiclassAlone", MultinomialLogisticClassificationModel.Load);

        // Every class has a quarter of the rows, so the class declared first wins every tie.
        var tied = CheckMulticlass("tie", Pipeline.LoadMulticlassClassifier<ClassShareClassificationModel>);
        Assert.All(tied.PredictProbabilities(NewRows()), p => Assert.Equal(0.25, p));
        Assert.All(tied.PredictLabels(NewRows()), label => Assert.Equal("b", label));

        CheckTextMulticlass("textMulticlass", includesPairs: false, scaled: false, weighted: false);
        CheckTextMulticlass("scaledTextMulticlass", includesPairs: false, scaled: true, weighted: false);
        CheckTextMulticlass("weightTextMulticlass", includesPairs: true, scaled: false, weighted: true);

        // Each document has every class, so the words say nothing about the class.
        var textTied = CheckTextMulticlass("textMulticlassTie", includesPairs: false, scaled: false, weighted: false);
        Assert.All(textTied.PredictProbabilities(s_newDocuments), p => Assert.Equal(0.25, p));
        Assert.All(textTied.PredictLabels(s_newDocuments), label => Assert.Equal("b", label));

        FittedTextMulticlassClassificationPipeline<MultinomialLogisticClassificationModel> CheckTextMulticlass(string name,
            bool includesPairs, bool scaled, bool weighted)
        {
            using var file = File.OpenRead(Path.Combine(folder, name + ".pipeline"));
            var model = TextPipeline.LoadMulticlassClassifier<MultinomialLogisticClassificationModel>(file);
            Assert.Equal(s_classes, model.Classes);
            Assert.Equal((includesPairs, scaled, weighted),
                (model.WordCounter.IncludesPairs, model.Scaler is not null, model.Weighter is not null));
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), Bits(TextMulticlassOutputs(model)));
            return model;
        }

        IMulticlassClassificationModel CheckMulticlass(string name,
            Func<Stream, SavedFileLimits?, IMulticlassClassificationModel> load)
        {
            using var file = File.OpenRead(Path.Combine(folder, name + ".pipeline"));
            var model = load(file, null);
            Assert.Equal(s_classes, model.Classes);
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), Bits(MulticlassOutputs(model)));
            return model;
        }

        void CheckClassifier<TModel>(string name, Func<Stream, SavedFileLimits?, TModel> load, Func<TModel, LabelRule> rule,
            Func<TModel, double[]> predict)
        {
            using var file = File.OpenRead(Path.Combine(folder, name + ".pipeline"));
            var model = load(file, null);
            Assert.Equal(s_rule, rule(model));
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), Bits(predict(model)));
        }

        void Check<TModel>(string name) where TModel : IRegressionModel
        {
            using var file = File.OpenRead(Path.Combine(folder, name + ".pipeline"));
            var pipeline = Pipeline.Load<TModel>(file);
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), Bits(pipeline.Predict(NewRows())));
            Assert.Throws<ArgumentException>(() => pipeline.Predict(Matrix([1, 2, 3], 3)));
        }

        void CheckSparse(string name, Func<Stream, SavedFileLimits?, ISparseRegressionModel> load)
        {
            using var file = File.OpenRead(Path.Combine(folder, name + ".pipeline"));
            var model = load(file, null);
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), Bits(model.Predict(Sparse(NewRows()))));
            Assert.Throws<ArgumentException>(() => model.Predict(Sparse(Matrix([1, 2, 3], 3))));
        }
    });

    private static void SaveAll(string folder)
    {
        var start = Pipeline.Start(Transforms.Standardize());
        var ridge = start.Then(Regressors.Ridge(penalty: 4)).Fit(Matrix(s_x, 2), s_y);
        SavePipeline("ridge", ridge);
        Assert.Equal(1, ridge.Predict(NewRows())[0]);
        SavePipeline("solved", ridge);
        SavePipeline("uneven", start.Then(Regressors.Ridge(0.3, penalizeIntercept: true)).Fit(Matrix(s_uneven, 2), s_y));
        SavePipeline("leastSquares", start.Then(Regressors.OrdinaryLeastSquares()).Fit(Matrix(s_uneven, 2), s_y));
        SavePipeline("mean", start.Then(Regressors.Mean()).Fit(Matrix(s_uneven, 2), s_y));

        // The coefficients of the second one are too small for a double to hold all their digits.
        var sparse = SparsePipeline.Start(Transforms.ScaleSparse()).Then(Regressors.SparseRidge(penalty: 0.3))
            .Fit(Sparse(Matrix(s_uneven, 2)), s_y);
        SaveSparse("sparse", sparse, sparse.Save);
        double[] small = [.. s_y.Select(y => Math.ScaleB(y, -1060))];
        var smallSparse = Regressors.SparseRidge(penalty: 0.3).Fit(Sparse(Matrix(s_uneven, 2)), small);
        SaveSparse("smallSparse", smallSparse, smallSparse.Save);

        var words = TextPipeline.Start(Transforms.CountWords());
        var pairs = TextPipeline.Start(Transforms.CountWordsAndPairs(minDocuments: 1));
        foreach (var (name, features) in new[]
            {
                ("text", words.Then(Transforms.ScaleSparse())), ("textPairs", pairs.Then(Transforms.ScaleSparse())),
                ("textWeights", words.Then(Transforms.WeightWords())),
            })
        {
            var text = features.Then(Regressors.SparseRidge(penalty: 0.3)).Fit(s_documents, s_y);
            using (var file = File.Create(Path.Combine(folder, name + ".pipeline")))
            {
                text.Save(file);
            }

            File.WriteAllBytes(Path.Combine(folder, name + ".bits"), Bits(text.Predict(s_newDocuments)));
        }

        double[] labels = [.. s_y.Select(y => y > 0 ? s_rule.PositiveLabel : s_rule.NegativeLabel)];
        var logistic = Classifiers.Logistic(penalty: 0.3, s_rule);
        var classifier = start.Then(logistic).Fit(Matrix(s_uneven, 2), labels);
        SaveOutputs("classifier", classifier.Save, Outputs(classifier));
        var sparseClassifier = SparsePipeline.Start(Transforms.ScaleSparse()).Then(logistic)
            .Fit(Sparse(Matrix(s_uneven, 2)), labels);
        SaveOutputs("sparseClassifier", sparseClassifier.Save, SparseOutputs(sparseClassifier));
        var alone = logistic.Fit(Sparse(Matrix(s_uneven, 2)), labels);
        SaveOutputs("classifierAlone", alone.Save, [.. Outputs(alone), .. SparseOutputs(alone)]);

        var textClassifier = words.Then(logistic).Fit(s_documents, labels);
        SaveOutputs("textClassifier", textClassifier.Save, TextOutputs(textClassifier));
        var scaledTextClassifier = words.Then(Transforms.ScaleSparse()).Then(logistic).Fit(s_documents, labels);
        SaveOutputs("scaledTextClassifier", scaledTextClassifier.Save, TextOutputs(scaledTextClassifier));
        var pairClassifier = pairs.Then(logistic).Fit(s_documents, labels);
        SaveOutputs("pairClassifier", pairClassifier.Save, TextOutputs(pairClassifier));
        var weightClassifier = pairs.Then(Transforms.WeightWords()).Then(logistic).Fit(s_documents, labels);
        SaveOutputs("weightClassifier", weightClassifier.Save, TextOutputs(weightClassifier));

        var plan = start.Then(Classifiers.PositiveShare(new LabelRule(3, -2, 0.5, false)));
        var search = new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(3, -2), 1, 4));
        var selected = Validation.SelectThreshold(plan, Matrix(s_uneven, 2), labels, Splits.KFold(2, shuffle: false),
            search, cancellationToken: TestContext.Current.CancellationToken);
        SaveOutputs("threshold", selected.Save,
            [.. selected.ProbabilityModel.PredictProbabilities(NewRows()), .. selected.PredictLabels(NewRows())]);

        // Each document has both labels, so the words say nothing about the label.
        var textSelected = Validation.SelectThreshold(words.Then(Classifiers.Logistic(0.3, new LabelRule(3, -2, 0.5, false))),
            ["red apple", "red apple", "caf\u00e9", "caf\u00e9"], [3, -2, 3, -2], Splits.FromAssignments([0, 0, 1, 1]), search,
            cancellationToken: TestContext.Current.CancellationToken);
        var textModel = textSelected.ProbabilityModel;
        SaveOutputs("textThreshold", textSelected.Save,
            [.. textModel.PredictProbabilities(s_newDocuments), .. textSelected.PredictLabels(s_newDocuments)]);
        SaveOutputs("textTie", textModel.Save,
            [.. textModel.PredictProbabilities(s_newDocuments), .. textModel.PredictLabels(s_newDocuments)]);

        var clusters = ProjectionPipeline.Start(Transforms.PrincipalComponents(2)).Then(Clusterers.KMeans(3))
            .Fit(Matrix(s_uneven, 2), new FitOptions { Seed = 9 });
        SaveOutputs("clusters", clusters.Save, ClusterOutputs(clusters));
        var centers = Clusterers.KMeansFrom(Matrix([1, 0, -1, 0], 2)).Fit(Matrix(s_x, 2));
        SaveOutputs("centers", centers.Save, CenterOutputs(centers));

        string[] levels = [.. Enumerable.Range(0, s_y.Length).Select(row => s_classes.Labels[row % s_classes.Count])];
        var multinomial = Classifiers.MultinomialLogistic(s_classes, penalty: 0.3);
        var multiclass = start.Then(multinomial).Fit(Matrix(s_uneven, 2), levels);
        SaveOutputs("multiclass", multiclass.Save, MulticlassOutputs(multiclass));
        var multiclassAlone = multinomial.Fit(Matrix(s_uneven, 2), levels);
        SaveOutputs("multiclassAlone", multiclassAlone.Save, MulticlassOutputs(multiclassAlone));
        var tied = start.Then(Classifiers.ClassShares(s_classes)).Fit(Matrix(s_uneven, 2), levels);
        SaveOutputs("tie", tied.Save, MulticlassOutputs(tied));

        foreach (var (name, features) in new[]
            {
                ("textMulticlass", words), ("scaledTextMulticlass", words.Then(Transforms.ScaleSparse())),
                ("weightTextMulticlass", pairs.Then(Transforms.WeightWords())),
            })
        {
            var text = features.Then(multinomial).Fit(s_documents, levels);
            SaveOutputs(name, text.Save, TextMulticlassOutputs(text));
        }

        var textTied = words.Then(multinomial).Fit([.. Enumerable.Repeat("red apple", s_classes.Count)], [.. s_classes.Labels]);
        SaveOutputs("textMulticlassTie", textTied.Save, TextMulticlassOutputs(textTied));

        void SaveOutputs(string name, Action<Stream, SavedFileLimits?> save, double[] outputs)
        {
            using (var file = File.Create(Path.Combine(folder, name + ".pipeline")))
            {
                save(file, null);
            }

            File.WriteAllBytes(Path.Combine(folder, name + ".bits"), Bits(outputs));
        }

        void SavePipeline<TModel>(string name, FittedPipeline<TModel> pipeline) where TModel : IRegressionModel
        {
            // Save first, because a prediction can change the state that the file holds.
            using (var file = File.Create(Path.Combine(folder, name + ".pipeline")))
            {
                pipeline.Save(file);
            }

            File.WriteAllBytes(Path.Combine(folder, name + ".bits"), Bits(pipeline.Predict(NewRows())));
        }

        void SaveSparse(string name, ISparseRegressionModel model, Action<Stream, SavedFileLimits?> save)
        {
            using (var file = File.Create(Path.Combine(folder, name + ".pipeline")))
            {
                save(file, null);
            }

            File.WriteAllBytes(Path.Combine(folder, name + ".bits"), Bits(model.Predict(Sparse(NewRows()))));
        }
    }

    private static double[] Outputs(IBinaryClassificationModel model) =>
        [.. model.PredictLogOdds(NewRows()), .. model.PredictProbabilities(NewRows()), .. model.PredictLabels(NewRows())];

    private static double[] MulticlassOutputs(IMulticlassClassificationModel model) =>
    [
        .. model.PredictProbabilities(NewRows()),
        .. model.PredictLabels(NewRows()).Select(label => (double)s_classes.IndexOf(label)),
    ];

    private static double[] TextMulticlassOutputs(
        FittedTextMulticlassClassificationPipeline<MultinomialLogisticClassificationModel> model) =>
    [
        .. model.PredictProbabilities(s_newDocuments),
        .. model.PredictLabels(s_newDocuments).Select(label => (double)s_classes.IndexOf(label)),
    ];

    private static double[] SparseOutputs(ISparseBinaryClassificationModel model)
    {
        var rows = Sparse(NewRows());
        return [.. model.PredictLogOdds(rows), .. model.PredictProbabilities(rows), .. model.PredictLabels(rows)];
    }

    private static double[] TextOutputs(FittedTextClassificationPipeline<LogisticClassificationModel> model) =>
    [
        .. model.PredictLogOdds(s_newDocuments), .. model.PredictProbabilities(s_newDocuments),
        .. model.PredictLabels(s_newDocuments),
    ];

    private static double[] ClusterOutputs(FittedKMeansPipeline pipeline) =>
    [
        .. Values(pipeline.Model.Centers), .. Values(pipeline.Components.Transform(NewRows()).AsReadOnlyTensorSpan()),
        .. pipeline.Assign(NewRows()),
    ];

    private static double[] CenterOutputs(KMeansModel model) => [.. Values(model.Centers), .. model.Assign(NewRows())];

    private static double[] Values(in ReadOnlyTensorSpan<double> tensor)
    {
        var values = new double[(int)tensor.FlattenedLength];
        tensor.FlattenTo(values);
        return values;
    }

    private static Tensor<double> NewRows()
    {
        var large = Math.ScaleB(1, 100);
        return Matrix([large, -3 * large, 0, 0, 0.1, 0.7, 5, -2], 2);
    }

    private static Tensor<double> Matrix(double[] values, int columns) =>
        Tensor.Create(values, [values.Length / columns, columns]);

    private static SparseMatrix<double> Sparse(Tensor<double> values) => SparseMatrix.FromDense<double>(values);

    private static byte[] Bits(double[] values) => [.. values.SelectMany(BitConverter.GetBytes)];

    private static void InFolder(Action<string> test)
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is { } shared)
        {
            test(shared);
            return;
        }

        var folder = Directory.CreateTempSubdirectory("axiotypic-pipeline-");
        try
        {
            test(folder.FullName);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
