// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>One preparation step per schema input, then a model of the encoded columns.</summary>
internal static class FramePredictorFormat
{
    private const string MeanFill = "imputeMean";
    private const string MedianFill = "imputeMedian";
    private const string RangeScaler = "rangeScaler";
    private const string InterquartileRangeScaler = "interquartileRangeScaler";
    private const string Treatment = "trimTreatment";
    private const int BranchVersion = 1;
    private const int PipelineVersion = 2;

    // Version 2 of these two formats added median filling and scaling by the range and the interquartile range.
    private static readonly SavedFormat s_ridge = new("axiotypic.frame-ridge", 2,
        SavedElementType.Float64, SavedElementType.Int64, SavedElementType.Int32, SavedElementType.UInt8);
    private static readonly SavedFormat s_logistic = new("axiotypic.frame-logistic", 2, SavedElementType.Float64);

    // Version 1 of this format has them from the start.
    private static readonly SavedFormat s_multinomial = new("axiotypic.frame-multinomial-logistic", 1,
        SavedElementType.Float64);

    public static void Save(Stream destination, FittedFrameRidge fitted, SavedFileLimits limits) =>
        Save(destination, limits, s_ridge, fitted.Encoder, fitted.TrainingData, null, writer =>
        {
            writer.Json.WriteString("kind", PipelineFormat.RidgeKind);
            RidgeFormat.Write(writer, fitted.Model);
        });

    // A threshold search can replace the rule of the fitted model.
    public static void Save(Stream destination, FittedFrameLogistic fitted, SavedFileLimits limits, LabelRule rule) =>
        Save(destination, limits, s_logistic, fitted.Encoder, fitted.TrainingData,
            json => BinaryClassifierFormat.Write(json, rule), writer => BinaryClassifierFormat.Write(writer, fitted.Model));

    public static void Save(Stream destination, FittedFrameMultinomialLogistic fitted, SavedFileLimits limits) =>
        Save(destination, limits, s_multinomial, fitted.Encoder, fitted.TrainingData,
            json => MulticlassClassifierFormat.Write(json, fitted.Classes),
            writer => MulticlassClassifierFormat.Write(writer, fitted.Model));

    private static void Save(Stream destination, SavedFileLimits limits, SavedFormat format, FittedFeaturePlan encoder,
        SavedTrainingData trainingData, Action<Utf8JsonWriter>? writeLabels, Action<StepWriter> writeModel)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var schema = new ModelSchema(encoder.Schema);
        SchemaFormat.Check(schema, limits);
        if (HasRepeatedNames(encoder.Schema))
        {
            throw SavedFileError.Save(SavedFileError.RepeatedKey, "Give each encoded column a distinct name.");
        }

        var steps = new Action<StepWriter>[encoder.Features.Count + 1];
        for (var i = 0; i < encoder.Features.Count; i++)
        {
            var (feature, prefix) = (encoder.Features[i], FormattableString.Invariant($"input{i}."));
            steps[i] = writer => WriteFeature(writer, feature, prefix);
        }

        steps[^1] = writeModel;
        PipelineFormat.WriteFile(destination, format, trainingData, limits, encoder.Schema.ColumnCount, json =>
        {
            json.WriteNumber("pipelineVersion", PipelineVersion);
            json.WritePropertyName("schema");
            SchemaFormat.Write(json, schema);
            writeLabels?.Invoke(json);
        }, steps);
    }

    private static void WriteFeature(StepWriter writer, FittedFeature feature, string prefix)
    {
        var json = writer.Json;
        json.WriteString("input", feature.Source.Name);
        json.WriteNumber("version", BranchVersion);
        switch (feature)
        {
            case FittedNumericFeature numeric:
                json.WriteString("kind", numeric.FillsWithMedian ? MedianFill : MeanFill);
                SavedJson.WriteFiniteNumber(json, "fill", numeric.FillValue);
                if (numeric.Scaler is { } scaler)
                {
                    json.WriteStartObject("scaler");
                    WriteScaler(writer.WithPrefix(prefix), numeric.Scaling, scaler);
                    json.WriteEndObject();
                }

                break;
            case FittedTreatmentFeature treatment:
                json.WriteString("kind", Treatment);
                json.WriteBoolean("unknownLast", treatment.UnknownLevel is not null);
                break;
            default:
                throw SavedFileError.Save(SavedFileError.UnknownStep, "The feature has no saved form.");
        }
    }

    private static void WriteScaler(StepWriter writer, NumericScaling scaling, FittedStandardizer scaler)
    {
        if (scaling == NumericScaling.Standardize)
        {
            PipelineFormat.Write(writer, scaler);
            return;
        }

        // Write the numbers that a transformation reads. Center and Scale of the feature are rounded summaries of them.
        var (centers, scales, remainders, multipliers) = scaler.State;
        writer.Json.WriteString("kind", scaling == NumericScaling.Range ? RangeScaler : InterquartileRangeScaler);
        SavedJson.WriteFiniteNumber(writer.Json, "center", centers[0]);
        SavedJson.WriteFiniteNumber(writer.Json, "scale", scales[0]);
        if (remainders is not null)
        {
            SavedJson.WriteFiniteNumber(writer.Json, "centerRemainder", remainders[0]);
        }

        if (multipliers is not null)
        {
            SavedJson.WriteFiniteNumber(writer.Json, "multiplier", multipliers[0]);
        }
    }

    public static FittedFrameRidge LoadRidge(Stream source, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, s_ridge, limits);
        var (encoder, step) = ReadEncoder(file, s_ridge, limits, PipelineFormat.RidgeKind);
        var model = RidgeFormat.Read(file, step, encoder.Schema.ColumnCount, PipelineVersion);
        PipelineFormat.CheckTrainingData(file, PipelineFormat.TrainingDataOf(model));
        return new FittedFrameRidge(encoder, model);
    }

    public static FittedFrameLogistic LoadLogistic(Stream source, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, s_logistic, limits);
        PipelineFormat.CheckTrainingData(file, SavedTrainingData.None);
        var (encoder, step) = ReadEncoder(file, s_logistic, limits, BinaryClassifierFormat.LogisticKind, "labelRule");
        var rule = BinaryClassifierFormat.ReadLabelRule(file.Content.Required("labelRule"));
        var model = BinaryClassifierFormat.ReadLogistic(file, step, encoder.Schema.ColumnCount, rule);
        return new FittedFrameLogistic(encoder, model);
    }

    public static FittedFrameMultinomialLogistic LoadMultinomialLogistic(Stream source, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, s_multinomial, limits);
        PipelineFormat.CheckTrainingData(file, SavedTrainingData.None);
        var (encoder, step) = ReadEncoder(file, s_multinomial, limits,
            MulticlassClassifierFormat.MultinomialLogisticKind, "classes", "tieRule");
        var classes = MulticlassClassifierFormat.ReadClasses(file.Content);
        var model = MulticlassClassifierFormat.ReadMultinomialLogistic(file, step, encoder.Schema.ColumnCount, classes);
        return new FittedFrameMultinomialLogistic(encoder, model);
    }

    private static (FittedFeaturePlan Encoder, SavedField Model) ReadEncoder(SavedFile file, SavedFormat format,
        SavedFileLimits limits, string modelKind, params ReadOnlySpan<string> labelFields)
    {
        var hasEveryRule = format == s_multinomial || format.Check(file.Content) >= 2;
        CheckVersion(file.Content.Required("pipelineVersion"), PipelineVersion);
        var (width, steps) = PipelineFormat.ReadStart(file.Content, ["pipelineVersion", "schema", .. labelFields]);
        if (width > limits.MaxColumns)
        {
            throw SavedFileError.Load(SavedFileError.LimitExceeded, "The predictor has too many columns.");
        }

        var schema = SchemaFormat.Read(file.Content.Required("schema"), limits.MaxColumns);
        if (schema.Population is not { } design || schema.Groups.Count != 0 || design.Terms.Count != design.Inputs.Count)
        {
            throw SavedFileError.Load(SavedFileError.UnsupportedContent, "Expected only main effects without an intercept.");
        }

        if (design.ColumnCount != width || steps.Count() != design.Inputs.Count + 1)
        {
            throw SavedFileError.Load(SavedFileError.DimensionMismatch, "The steps, schema and feature count disagree.");
        }

        if (HasRepeatedNames(design))
        {
            throw SavedFileError.Load(SavedFileError.RepeatedKey, "The design repeats an encoded column name.");
        }

        // Read in sequence. Looking up each JsonElement by position would scan the array for every input.
        var features = new FittedFeature[design.Inputs.Count];
        var items = steps.Value.EnumerateArray();
        for (var i = 0; i < features.Length; i++)
        {
            items.MoveNext();
            var step = steps.At(items.Current, i);
            CheckVersion(step.Required("version"), BranchVersion);
            var input = design.Inputs[i];
            var term = design.Terms[i];
            if (term.Inputs is not [var sourceInput] || sourceInput != input || step.Required("input").Text() != input.Name)
            {
                throw step.Invalid("the matching input and term in schema order");
            }

            features[i] = ReadFeature(file, step, input, hasEveryRule);
            // Only doubles and text keys reach here. Their labels are independent of culture. Check the
            // length first so a file with many short labels cannot repeat one long input name in memory.
            for (var j = 0; j < term.ColumnIndices.Count; j++)
            {
                var label = design.Columns[term.ColumnIndices[j]].DisplayName;
                if (label.Length < input.Name.Length || label != input.Label(j))
                {
                    throw step.Invalid("column labels in the fitted coding order");
                }
            }
        }

        items.MoveNext();
        var model = steps.At(items.Current, features.Length);
        RequireKind(model, modelKind);
        return (new FittedFeaturePlan(design, features), model);
    }

    private static FittedFeature ReadFeature(SavedFile file, SavedField step, DesignInput input,
        bool hasEveryRule)
    {
        var kind = PipelineFormat.KindOf(step);
        switch (kind)
        {
            case MeanFill:
            case MedianFill when hasEveryRule:
                return ReadNumericFeature(file, step, input, kind == MedianFill, hasEveryRule);
            case Treatment:
                step.CheckObject("input", "version", "kind", "unknownLast");
                if (input is not CategoricalInput<string> { Kind: CodingKind.Treatment, ReferenceIndex: { } reference } category
                    || category.Levels.Keys.Any(key => key.Trim() != key))
                {
                    throw step.Invalid("treatment coding with trimmed text keys");
                }

                var keys = category.Levels.Keys;
                var unknown = step.Required("unknownLast").Boolean();
                if (unknown && reference == keys.Count - 1)
                {
                    throw step.Invalid("a known reference level");
                }

                return new FittedTreatmentFeature(Col.Named<string>(input.Name), category.Levels, reference,
                    unknown ? keys[^1] : null);
            default:
                throw PipelineFormat.UnknownStep(step, kind);
        }
    }

    private static FittedNumericFeature ReadNumericFeature(SavedFile file, SavedField step, DesignInput input,
        bool fillsWithMedian, bool hasEveryRule)
    {
        step.CheckObject("input", "version", "kind", "fill", "scaler");
        if (input is not ContinuousInput<double> { Center: 0, Divisor: 1 })
        {
            throw step.Invalid("a double input without further scaling");
        }

        var source = Col.Named<double>(input.Name);
        var fill = step.Required("fill");
        var replacement = fill.FiniteNumber();
        if (step.Optional("scaler") is not { } saved)
        {
            return new FittedNumericFeature(source, fillsWithMedian, replacement);
        }

        var feature = ReadScaler();
        if (!double.IsFinite(feature.Center) || !double.IsFinite(feature.Scale) || feature.Scale <= 0)
        {
            throw saved.Invalid("a finite center and a finite positive scale in the input units");
        }

        // A missing value must be usable with this scaler, including any rounding corrections.
        Span<double> probe = [replacement];
        try
        {
            feature.Scaler!.TransformColumn(probe, input.Name, null);
        }
        catch (OverflowException)
        {
            throw fill.Invalid("a replacement that stays finite after scaling");
        }

        return feature;

        FittedNumericFeature ReadScaler()
        {
            var kind = PipelineFormat.KindOf(saved);
            switch (kind)
            {
                case PipelineFormat.StandardizerKind:
                    return new FittedNumericFeature(source, fillsWithMedian, replacement, NumericScaling.Standardize,
                        PipelineFormat.ReadStandardizer(file, saved, 1));
                case RangeScaler when hasEveryRule:
                    saved.CheckObject("kind", "center", "scale");
                    return new FittedNumericFeature(source, fillsWithMedian, replacement, NumericScaling.Range,
                        new FittedStandardizer([Number("center")], [Positive("scale")], null, null));
                case InterquartileRangeScaler when hasEveryRule:
                    saved.CheckObject("kind", "center", "scale", "centerRemainder", "multiplier");
                    return new FittedNumericFeature(source, fillsWithMedian, replacement, NumericScaling.InterquartileRange,
                        new FittedStandardizer([Number("center")], [Positive("scale")],
                            saved.Optional("centerRemainder") is null ? null : [Number("centerRemainder")],
                            saved.Optional("multiplier") is null ? null : [Positive("multiplier")]));
                default:
                    throw PipelineFormat.UnknownStep(saved, kind);
            }
        }

        double Number(string name) => saved.Required(name).FiniteNumber();

        double Positive(string name) => Number(name) is > 0 and var number
            ? number
            : throw saved.Required(name).Invalid("a positive number");
    }

    private static bool HasRepeatedNames(DesignSchema design) =>
        design.Columns.DistinctBy(column => column.DisplayName, StringComparer.Ordinal).Count() != design.ColumnCount;

    private static void CheckVersion(SavedField field, int expected)
    {
        if (field.Integer<int>() != expected)
        {
            throw SavedFileError.Load(SavedFileError.UnknownVersion, $"Expected version {expected} at {field.Path}.");
        }
    }

    private static void RequireKind(SavedField step, string expected)
    {
        var kind = PipelineFormat.KindOf(step);
        if (kind != expected)
        {
            throw PipelineFormat.UnknownStep(step, kind);
        }
    }
}
