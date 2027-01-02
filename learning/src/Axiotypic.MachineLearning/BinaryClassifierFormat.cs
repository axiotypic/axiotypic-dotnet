// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>Writes and reads two formats. A file of <c>axiotypic.binary-classifier</c> holds a classifier for two labels,
/// with a standardizer or a column scaler before it, or alone. A file of <c>axiotypic.text-classifier</c> starts with a word
/// counter. A classifier follows, with a column scaler or word weights before it, or alone.</summary>
/// <remarks>One format serves dense and sparse features, because one fitted classifier can take both. The format for
/// documents has its own name and version, so a new kind of step there does not change the files of the other.</remarks>
internal static class BinaryClassifierFormat
{
    internal const string LogisticKind = "logistic";
    private const string PositiveShareKind = "positiveShare";

    // Relative error allowed when recovering a probability from rounded log odds.
    private const double ShareTolerance = 1e-12;

    private static readonly SavedFormat s_format = new("axiotypic.binary-classifier", 1, SavedElementType.Float64);
    private static readonly SavedFormat[] s_textFormats = SparsePipelineFormat.TextFormats("axiotypic.text-classifier");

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

    /// <summary>Writes a pipeline for dense features.</summary>
    public static void Save(Stream destination, FittedStandardizer standardizer, IBinaryClassificationModel model,
        SavedFileLimits limits, LabelRule? rule = null) =>
        Save(destination, Supported(model), limits, rule, standardizer.FeatureCount,
            writer => PipelineFormat.Write(writer, standardizer));

    /// <summary>Writes a pipeline for sparse features.</summary>
    public static void Save(Stream destination, FittedSparseScaler scaler, ISparseBinaryClassificationModel model,
        SavedFileLimits limits, LabelRule? rule = null) =>
        Save(destination, Supported(model), limits, rule, scaler.FeatureCount,
            writer => SparsePipelineFormat.Write(writer, scaler));

    /// <summary>Writes a pipeline for documents. It has word weights, a scaler or neither, and the others are null.</summary>
    public static void Save(Stream destination, FittedWordCounter words, FittedWordWeighter? weighter,
        FittedSparseScaler? scaler, ISparseBinaryClassificationModel model, SavedFileLimits limits, LabelRule? rule = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        Save(destination, Supported(model), limits, rule,
            weighter?.FeatureCount ?? scaler?.FeatureCount ?? words.FeatureCount,
            SparsePipelineFormat.WriterOf(weighter, scaler), words, SparsePipelineFormat.FormatOf(s_textFormats, words, weighter));
    }

    /// <summary>Writes a model alone.</summary>
    public static void Save(Stream destination, LogisticClassificationModel model, SavedFileLimits limits,
        LabelRule? rule = null) => Save(destination, model, limits, rule, model.FeatureCount, null);

    public static FittedClassificationPipeline<TModel> LoadPipeline<TModel>(Stream source, SavedFileLimits limits)
        where TModel : IBinaryClassificationModel
    {
        var (transform, model) = Load(source, limits);
        return transform is FittedStandardizer standardizer
            ? new FittedClassificationPipeline<TModel>(standardizer, PipelineFormat.As<TModel>(model))
            : throw OtherMethod(transform);
    }

    public static FittedSparseClassificationPipeline<TModel> LoadSparsePipeline<TModel>(Stream source, SavedFileLimits limits)
        where TModel : ISparseBinaryClassificationModel
    {
        var (transform, model) = Load(source, limits);
        return transform is FittedSparseScaler scaler
            ? new FittedSparseClassificationPipeline<TModel>(scaler, PipelineFormat.As<TModel>(model))
            : throw OtherMethod(transform);
    }

    public static FittedTextClassificationPipeline<TModel> LoadTextPipeline<TModel>(Stream source, SavedFileLimits limits)
        where TModel : ISparseBinaryClassificationModel
    {
        var file = SavedFile.Read(source, s_textFormats[^1], limits);
        var version = s_textFormats[^1].Check(file.Content);
        var (features, steps) = PipelineFormat.ReadStart(file.Content, "labelRule");
        var kinds = PipelineFormat.ReadKinds(steps, 3, SparsePipelineFormat.WordsKind, SparsePipelineFormat.PairsKind,
            SparsePipelineFormat.WeighterKind, SparsePipelineFormat.ScalerKind, LogisticKind, PositiveShareKind);
        if (kinds is not [.. var before, LogisticKind or PositiveShareKind] ||
            !SparsePipelineFormat.AllowsSteps(version, before))
        {
            throw SparsePipelineFormat.UnsupportedSteps(version, "classifier", steps);
        }

        var (words, weighter, scaler) = SparsePipelineFormat.ReadBeforeModel(file, steps, before, features);
        var model = ReadClassifier(file, steps, kinds, features);
        return new FittedTextClassificationPipeline<TModel>(words, scaler, PipelineFormat.As<TModel>(model), weighter);
    }

    public static LogisticClassificationModel LoadLogistic(Stream source, SavedFileLimits limits)
    {
        var (transform, model) = Load(source, limits);
        return transform is null ? (LogisticClassificationModel)model : throw OtherMethod(transform);
    }

    private static bool IsSupported(object model) =>
        model is LogisticClassificationModel or PositiveShareClassificationModel;

    private static BinaryClassificationModel Supported(object model) =>
        IsSupported(model) ? (BinaryClassificationModel)model : throw PipelineFormat.NoSavedForm(model);

    private static void Save(Stream destination, BinaryClassificationModel model, SavedFileLimits limits,
        LabelRule? rule, int features, Action<StepWriter>? writeTransform, FittedWordCounter? words = null,
        SavedFormat? format = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (model.FeatureCount != features || (words is not null && words.FeatureCount != features))
        {
            // An application's classifier can return a model that it fitted to other columns.
            throw SavedFileError.Save(SavedFileError.DimensionMismatch, "The steps have different numbers of features.");
        }

        PipelineFormat.WriteFile(destination, format ?? s_format, TrainingDataOf(model), limits, features,
            json => Write(json, rule ?? model.LabelRule),
            words is null ? null : writer => SparsePipelineFormat.Write(writer, words), writeTransform,
            writer => Write(writer, model));
    }

    // The transform is a FittedStandardizer, a FittedSparseScaler or null. Without one, the model is always logistic.
    private static (object? Transform, BinaryClassificationModel Model) Load(Stream source, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, s_format, limits);
        var (features, steps) = PipelineFormat.ReadStart(file.Content, "labelRule");
        var kinds = PipelineFormat.ReadKinds(steps, 2, PipelineFormat.StandardizerKind, SparsePipelineFormat.ScalerKind,
            LogisticKind, PositiveShareKind);
        if (kinds is not ([LogisticKind] or
            [PipelineFormat.StandardizerKind or SparsePipelineFormat.ScalerKind, LogisticKind or PositiveShareKind]))
        {
            throw SavedFileError.Load(SavedFileError.UnsupportedContent, $"This library reads one '{LogisticKind}' step, " +
                $"or one standardizer or scaler and then one classifier, at {steps.Path}.");
        }

        object? transform = kinds[0] switch
        {
            PipelineFormat.StandardizerKind => PipelineFormat.ReadStandardizer(file, steps.At(0), features),
            SparsePipelineFormat.ScalerKind => SparsePipelineFormat.ReadScaler(file, steps.At(0), features),
            _ => null,
        };
        return (transform, ReadClassifier(file, steps, kinds, features));
    }

    /// <summary>Reads what the two formats share: the last step, its label rule and the training data value.</summary>
    private static BinaryClassificationModel ReadClassifier(SavedFile file, SavedField steps, string[] kinds, int features)
    {
        var labelRule = ReadLabelRule(file.Content.Required("labelRule"));
        var last = steps.At(kinds.Length - 1);
        BinaryClassificationModel model = kinds[^1] == LogisticKind
            ? ReadLogistic(file, last, features, labelRule)
            : ReadPositiveShare(last, features, labelRule);
        PipelineFormat.CheckTrainingData(file, SavedTrainingData.None);
        return model;
    }

    private static FormatException OtherMethod(object? transform) => SavedFileError.Load(SavedFileError.UnsupportedContent,
        transform switch
        {
            FittedStandardizer => "The file holds a pipeline for dense features. Load it with " +
                $"{nameof(Pipeline)}.{nameof(Pipeline.LoadClassifier)}.",
            FittedSparseScaler => "The file holds a pipeline for sparse features. Load it with " +
                $"{nameof(SparsePipeline)}.{nameof(SparsePipeline.LoadClassifier)}.",
            _ => "The file holds a model alone. Load it with " +
                $"{nameof(LogisticClassificationModel)}.{nameof(LogisticClassificationModel.Load)}.",
        });

    internal static void Write(Utf8JsonWriter json, LabelRule rule)
    {
        json.WriteStartObject("labelRule");
        SavedJson.WriteFiniteNumber(json, "positiveLabel", rule.PositiveLabel);
        SavedJson.WriteFiniteNumber(json, "negativeLabel", rule.NegativeLabel);
        SavedJson.WriteFiniteNumber(json, "threshold", rule.Threshold);
        json.WriteBoolean("tieIsPositive", rule.TieIsPositive);
        json.WriteEndObject();
    }

    internal static LabelRule ReadLabelRule(SavedField field)
    {
        field.CheckObject("positiveLabel", "negativeLabel", "threshold", "tieIsPositive");
        var positive = field.Required("positiveLabel").FiniteNumber();
        var negative = field.Required("negativeLabel");
        if (negative.FiniteNumber() == positive)
        {
            throw negative.Invalid("a label that differs from the positive one");
        }

        var threshold = field.Required("threshold");
        return threshold.FiniteNumber() is >= 0 and <= 1
            ? new LabelRule(positive, negative.FiniteNumber(), threshold.FiniteNumber(), field.Required("tieIsPositive").Boolean())
            : throw threshold.Invalid("a number from 0 to 1");
    }

    private static void Write(StepWriter writer, BinaryClassificationModel model)
    {
        if (model is PositiveShareClassificationModel share)
        {
            writer.Json.WriteString("kind", PositiveShareKind);
            SavedJson.WriteFiniteNumber(writer.Json, "positiveShare", share.PositiveShare);
            SavedJson.WriteFiniteNumber(writer.Json, "logOdds", share.LogOdds);
            return;
        }

        Write(writer, (LogisticClassificationModel)model);
    }

    internal static void Write(StepWriter writer, LogisticClassificationModel logistic)
    {
        var (centerLogOdds, centers, slopes) = logistic.State;
        writer.Json.WriteString("kind", LogisticKind);
        SavedJson.WriteFiniteNumber(writer.Json, "penalty", logistic.Penalty);
        SavedJson.WriteFiniteNumber(writer.Json, "centerLogOdds", centerLogOdds);
        writer.WriteArray("centers", "centers", centers);
        writer.WriteArray("slopes", "slopes", slopes);
        writer.Json.WriteNumber("iterations", logistic.Iterations);
        SavedJson.WriteFiniteNumber(writer.Json, "errorBound", logistic.ErrorBound);
    }

    internal static LogisticClassificationModel ReadLogistic(SavedFile file, SavedField step, int features, LabelRule labelRule)
    {
        step.CheckObject("kind", "penalty", "centerLogOdds", "centers", "slopes", "iterations", "errorBound");
        var (penalty, iterations, errorBound) = PipelineFormat.ReadFit(step);
        var model = new LogisticClassificationModel(step.Required("centerLogOdds").FiniteNumber(),
            PipelineFormat.Finite(file, step.Required("centers"), features),
            PipelineFormat.Finite(file, step.Required("slopes"), features), labelRule, penalty, iterations, errorBound);
        return double.IsFinite(model.Intercept)
            ? model
            : throw SavedFileError.Load(SavedFileError.LimitExceeded, $"The intercept at {step.Path} is too large.");
    }

    private static PositiveShareClassificationModel ReadPositiveShare(SavedField step, int features, LabelRule labelRule)
    {
        step.CheckObject("kind", "positiveShare", "logOdds");
        var shareField = step.Required("positiveShare");
        var share = shareField.FiniteNumber();
        if (share is < 0 or > 1)
        {
            throw shareField.Invalid("a number from 0 to 1");
        }

        // The methods for the log odds and for the probability must not contradict each other.
        var oddsField = step.Required("logOdds");
        var logOdds = oddsField.FiniteNumber();
        return MatchesShare(share, logOdds)
            ? new PositiveShareClassificationModel(features, labelRule, share, logOdds)
            : throw oddsField.Invalid("the log odds of the share");
    }

    private static bool MatchesShare(double share, double logOdds)
    {
        if (share == 0 || double.IsSubnormal(share))
        {
            // The exact share and the probability from rounded log odds can round to neighboring doubles.
            // In this tail the odds equal the probability to working precision. Compare in units of the
            // smallest double so we can allow half a unit for rounding the share, even when it rounds to zero.
            var units = share / double.Epsilon;
            var recovered = Math.Exp(logOdds - Math.Log(double.Epsilon));
            return Math.Abs(recovered - units) <= 0.5 + ShareTolerance * Math.Max(1, units);
        }

        Span<double> probability = [logOdds];
        LogOdds.ToProbabilities(probability);
        return share == 1 ? probability[0] == 1 : Math.Abs(probability[0] - share) <= ShareTolerance * share;
    }
}
