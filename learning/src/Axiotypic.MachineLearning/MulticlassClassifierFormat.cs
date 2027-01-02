// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>Writes and reads two formats. A file of <c>axiotypic.multiclass-classifier</c> holds a classifier for several
/// declared classes, with a standardizer before it or alone. A file of <c>axiotypic.text-multiclass-classifier</c> starts with
/// a word counter. A classifier follows, with a column scaler or word weights before it, or alone.</summary>
/// <remarks>Each has its own name and version, so a new kind of step does not change the files of the other.</remarks>
internal static class MulticlassClassifierFormat
{
    public const string MultinomialLogisticKind = "multinomialLogistic";
    private const string ClassSharesKind = "classShares";

    // ClassLabels.Decide follows this rule. The file names it, so that another rule would need another word.
    private const string FirstDeclared = "firstDeclared";

    private static readonly SavedFormat s_format = new("axiotypic.multiclass-classifier", 1, SavedElementType.Float64);

    // The first version has pairs of words and word weights, which the older formats for documents added in later versions.
    private static readonly SavedFormat s_textFormat = new("axiotypic.text-multiclass-classifier", 1, SavedElementType.Float64);

    /// <param name="model">A dense or a sparse classification model. No interface covers both.</param>
    public static SavedTrainingData TrainingDataOf(object model) => TryGetTrainingData(model, out var value)
        ? value
        : throw PipelineFormat.NoSavedForm(model);

    /// <summary>Gets what a file keeps from the training rows, or returns false if the model has no saved form.</summary>
    /// <param name="model">A dense or a sparse classification model. No interface covers both.</param>
    /// <param name="value">The same for every model that has a saved form.</param>
    public static bool TryGetTrainingData(object model, out SavedTrainingData value)
    {
        value = SavedTrainingData.None;
        return IsSupported(model);
    }

    /// <summary>Writes a pipeline.</summary>
    public static void Save(Stream destination, FittedStandardizer standardizer, IMulticlassClassificationModel model,
        SavedFileLimits limits) =>
        Save(destination, Supported(model), limits, standardizer.FeatureCount,
            writer => PipelineFormat.Write(writer, standardizer));

    /// <summary>Writes a pipeline for documents. It has word weights, a scaler or neither, and the others are null.</summary>
    public static void Save(Stream destination, FittedWordCounter words, FittedWordWeighter? weighter,
        FittedSparseScaler? scaler, ISparseMulticlassClassificationModel model, SavedFileLimits limits) =>
        Save(destination, Supported(model), limits, weighter?.FeatureCount ?? scaler?.FeatureCount ?? words.FeatureCount,
            SparsePipelineFormat.WriterOf(weighter, scaler), words);

    /// <summary>Writes a model alone.</summary>
    public static void Save(Stream destination, MultinomialLogisticClassificationModel model, SavedFileLimits limits) =>
        Save(destination, model, limits, model.FeatureCount, null);

    public static FittedMulticlassClassificationPipeline<TModel> LoadPipeline<TModel>(Stream source, SavedFileLimits limits)
        where TModel : IMulticlassClassificationModel
    {
        var (standardizer, model) = Load(source, limits);
        return standardizer is null
            ? throw SavedFileError.Load(SavedFileError.UnsupportedContent, "The file holds a model alone. Load it with "
                + $"{nameof(MultinomialLogisticClassificationModel)}.{nameof(MultinomialLogisticClassificationModel.Load)}.")
            : new FittedMulticlassClassificationPipeline<TModel>(standardizer, PipelineFormat.As<TModel>(model));
    }

    public static FittedTextMulticlassClassificationPipeline<TModel> LoadTextPipeline<TModel>(Stream source,
        SavedFileLimits limits) where TModel : ISparseMulticlassClassificationModel
    {
        var file = SavedFile.Read(source, s_textFormat, limits);
        var (features, steps) = PipelineFormat.ReadStart(file.Content, "classes", "tieRule");
        var kinds = PipelineFormat.ReadKinds(steps, 3, SparsePipelineFormat.WordsKind, SparsePipelineFormat.PairsKind,
            SparsePipelineFormat.WeighterKind, SparsePipelineFormat.ScalerKind, MultinomialLogisticKind);
        if (kinds is not [SparsePipelineFormat.WordsKind or SparsePipelineFormat.PairsKind, .. var change, MultinomialLogisticKind]
            || change is not ([] or [SparsePipelineFormat.WeighterKind or SparsePipelineFormat.ScalerKind]))
        {
            throw SavedFileError.Load(SavedFileError.UnsupportedContent, $"This library reads one "
                + $"'{SparsePipelineFormat.WordsKind}' or '{SparsePipelineFormat.PairsKind}', then perhaps one "
                + $"'{SparsePipelineFormat.WeighterKind}' or '{SparsePipelineFormat.ScalerKind}', and then one "
                + $"'{MultinomialLogisticKind}' at {steps.Path}.");
        }

        var classes = ReadClasses(file.Content);
        var (words, weighter, scaler) = SparsePipelineFormat.ReadBeforeModel(file, steps, kinds[..^1], features);
        var model = ReadMultinomialLogistic(file, steps.At(kinds.Length - 1), features, classes);
        PipelineFormat.CheckTrainingData(file, SavedTrainingData.None);
        return new FittedTextMulticlassClassificationPipeline<TModel>(words, weighter, scaler, PipelineFormat.As<TModel>(model));
    }

    public static MultinomialLogisticClassificationModel LoadModel(Stream source, SavedFileLimits limits)
    {
        // Without a standardizer, the model is always logistic.
        var (standardizer, model) = Load(source, limits);
        return standardizer is null
            ? (MultinomialLogisticClassificationModel)model
            : throw SavedFileError.Load(SavedFileError.UnsupportedContent, "The file holds a pipeline. Load it with "
                + $"{nameof(Pipeline)}.{nameof(Pipeline.LoadMulticlassClassifier)}.");
    }

    private static bool IsSupported(object model) =>
        model is MultinomialLogisticClassificationModel or ClassShareClassificationModel;

    private static MulticlassClassificationModel Supported(object model) =>
        IsSupported(model) ? (MulticlassClassificationModel)model : throw PipelineFormat.NoSavedForm(model);

    private static void Save(Stream destination, MulticlassClassificationModel model, SavedFileLimits limits,
        int features, Action<StepWriter>? writeTransform, FittedWordCounter? words = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (model.FeatureCount != features || (words is not null && words.FeatureCount != features))
        {
            // An application's classifier can return a model that it fitted to other columns.
            throw SavedFileError.Save(SavedFileError.DimensionMismatch, "The steps have different numbers of features.");
        }

        PipelineFormat.WriteFile(destination, words is null ? s_format : s_textFormat, TrainingDataOf(model), limits, features,
            json => Write(json, model.Classes), words is null ? null : writer => SparsePipelineFormat.Write(writer, words),
            writeTransform, writer => Write(writer, model));
    }

    private static (FittedStandardizer? Standardizer, MulticlassClassificationModel Model) Load(Stream source,
        SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, s_format, limits);
        var (features, steps) = PipelineFormat.ReadStart(file.Content, "classes", "tieRule");
        var kinds = PipelineFormat.ReadKinds(steps, 2, PipelineFormat.StandardizerKind, MultinomialLogisticKind,
            ClassSharesKind);
        if (kinds is not ([MultinomialLogisticKind] or
            [PipelineFormat.StandardizerKind, MultinomialLogisticKind or ClassSharesKind]))
        {
            throw SavedFileError.Load(SavedFileError.UnsupportedContent, "This library reads one "
                + $"'{MultinomialLogisticKind}' step, or one standardizer and then one classifier, at {steps.Path}.");
        }

        var classes = ReadClasses(file.Content);
        var standardizer = kinds.Length == 1 ? null : PipelineFormat.ReadStandardizer(file, steps.At(0), features);
        var last = steps.At(kinds.Length - 1);
        MulticlassClassificationModel model = kinds[^1] == MultinomialLogisticKind
            ? ReadMultinomialLogistic(file, last, features, classes)
            : ReadClassShares(file, last, features, classes);
        PipelineFormat.CheckTrainingData(file, SavedTrainingData.None);
        return (standardizer, model);
    }

    public static void Write(Utf8JsonWriter json, ClassLabels classes)
    {
        json.WriteStartArray("classes");
        for (var position = 0; position < classes.Count; position++)
        {
            SavedJson.CheckText(classes.Labels[position], $"The class at position {position}");
            json.WriteStringValue(classes.Labels[position]);
        }

        json.WriteEndArray();
        json.WriteString("tieRule", FirstDeclared);
    }

    // The constructor of ClassLabels checks the same rules, but its messages repeat a label, which can be personal data.
    public static ClassLabels ReadClasses(SavedField content)
    {
        var field = content.Required("classes");
        var labels = field.Items(item => item.NonblankText());
        if (labels.Length < 2)
        {
            throw field.Invalid("at least two labels");
        }

        var seen = new HashSet<string>(labels.Length, StringComparer.Ordinal);
        for (var position = 0; position < labels.Length; position++)
        {
            if (!seen.Add(labels[position]))
            {
                throw SavedFileError.Load(SavedFileError.RepeatedKey,
                    $"The label at {field.At(position).Path} is the same as an earlier one.");
            }
        }

        var tieRule = content.Required("tieRule");
        return tieRule.Text() == FirstDeclared
            ? new ClassLabels(labels)
            : throw tieRule.Invalid($"'{FirstDeclared}'");
    }

    public static void Write(StepWriter writer, MulticlassClassificationModel model)
    {
        if (model is ClassShareClassificationModel baseline)
        {
            writer.Json.WriteString("kind", ClassSharesKind);
            writer.WriteArray("shares", "shares", [.. baseline.Shares]);
            return;
        }

        var logistic = (MultinomialLogisticClassificationModel)model;
        var (centerScores, centers, slopes) = logistic.State;
        writer.Json.WriteString("kind", MultinomialLogisticKind);
        SavedJson.WriteFiniteNumber(writer.Json, "penalty", logistic.Penalty);
        writer.WriteArray("centerScores", "centerScores", centerScores);
        writer.WriteArray("centers", "centers", centers);
        writer.WriteArray("slopes", "slopes", slopes, model.Classes.Count, model.FeatureCount);
        writer.Json.WriteNumber("iterations", logistic.Iterations);
        SavedJson.WriteFiniteNumber(writer.Json, "errorBound", logistic.ErrorBound);
    }

    public static MultinomialLogisticClassificationModel ReadMultinomialLogistic(SavedFile file, SavedField step,
        int features, ClassLabels classes)
    {
        step.CheckObject("kind", "penalty", "centerScores", "centers", "slopes", "iterations", "errorBound");
        var (penalty, iterations, errorBound) = PipelineFormat.ReadFit(step);
        var model = new MultinomialLogisticClassificationModel(classes,
            PipelineFormat.Finite(file, step.Required("centerScores"), classes.Count),
            PipelineFormat.Finite(file, step.Required("centers"), features),
            PipelineFormat.Finite(file, step.Required("slopes"), classes.Count, features),
            penalty, iterations, errorBound);
        foreach (var intercept in model.Intercepts)
        {
            if (!double.IsFinite(intercept))
            {
                throw SavedFileError.Load(SavedFileError.LimitExceeded, $"An intercept at {step.Path} is too large.");
            }
        }

        return model;
    }

    private static ClassShareClassificationModel ReadClassShares(SavedFile file, SavedField step, int features,
        ClassLabels classes)
    {
        step.CheckObject("kind", "shares");
        var field = step.Required("shares");
        var shares = PipelineFormat.Finite(file, field, classes.Count);
        return Metrics.FindInvalidRow(shares, classes.Count) is null
            ? new ClassShareClassificationModel(features, classes, shares)
            : throw field.Invalid("numbers from 0 to 1 that add up to 1");
    }
}
