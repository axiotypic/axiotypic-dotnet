// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Learning.Modeling;

/// <summary>One preparation step per schema input, then a ridge step over the encoded columns.</summary>
internal static class FrameRidgeFormat
{
    private const string Numeric = "imputeMean";
    private const string Treatment = "trimTreatment";
    private const int BranchVersion = 1;
    private const int PipelineVersion = 2;
    private static readonly SavedFormat s_format = new("axiotypic.frame-ridge", 1,
        SavedElementType.Float64, SavedElementType.Int64, SavedElementType.Int32, SavedElementType.UInt8);

    public static void Save(Stream destination, FittedFrameRidge fitted, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var encoder = fitted.Encoder;
        var schema = new ModelSchema(encoder.Schema);
        SchemaFormat.Check(schema, limits);
        if (HasRepeatedNames(encoder.Schema))
        {
            throw SavedFileError.Save(SavedFileError.RepeatedKey, "Give each encoded column a distinct name.");
        }

        var content = new ArrayBufferWriter<byte>();
        var arrays = new List<SavedArray>();
        using (var json = new Utf8JsonWriter(content, SavedJson.Options))
        {
            json.WriteStartObject();
            PipelineFormat.WriteStart(json, s_format, fitted.Model.FeatureCount);
            json.WriteNumber("pipelineVersion", PipelineVersion);
            json.WritePropertyName("schema");
            SchemaFormat.Write(json, schema);
            json.WriteStartArray("steps");
            for (var i = 0; i < encoder.Features.Count; i++)
            {
                var feature = encoder.Features[i];
                json.WriteStartObject();
                json.WriteString("input", feature.Source.Name);
                json.WriteNumber("version", BranchVersion);
                switch (feature)
                {
                    case FittedNumericFeature numeric:
                        json.WriteString("kind", Numeric);
                        SavedJson.WriteFiniteNumber(json, "fill", numeric.FillValue);
                        if (numeric.Standardizer is { } scaler)
                        {
                            json.WriteStartObject("scaler");
                            PipelineFormat.Write(new StepWriter(json, arrays, FormattableString.Invariant($"input{i}.")), scaler);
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

                json.WriteEndObject();
            }

            json.WriteStartObject();
            json.WriteString("kind", PipelineFormat.RidgeKind);
            RidgeFormat.Write(new StepWriter(json, arrays), fitted.Model);
            json.WriteEndObject();
            json.WriteEndArray();
            json.WriteEndObject();
        }

        SavedFile.Write(destination, s_format, fitted.TrainingData, writer => writer.WriteRawValue(content.WrittenSpan),
            arrays, limits);
    }

    public static FittedFrameRidge Load(Stream source, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, s_format, limits);
        CheckVersion(file.Content.Required("pipelineVersion"), PipelineVersion);
        var (width, steps) = PipelineFormat.ReadStart(file.Content, "pipelineVersion", "schema");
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

            features[i] = ReadFeature(file, step, input);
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
        var ridge = steps.At(items.Current, features.Length);
        RequireKind(ridge, PipelineFormat.RidgeKind);
        var model = RidgeFormat.Read(file, ridge, width, PipelineVersion);
        PipelineFormat.CheckTrainingData(file, PipelineFormat.TrainingDataOf(model));
        return new FittedFrameRidge(new FittedFeaturePlan(design, features), model);
    }

    private static FittedFeature ReadFeature(SavedFile file, SavedField step, DesignInput input)
    {
        var kind = PipelineFormat.KindOf(step);
        switch (kind)
        {
            case Numeric:
                step.CheckObject("input", "version", "kind", "fill", "scaler");
                if (input is not ContinuousInput<double> { Center: 0, Divisor: 1 })
                {
                    throw step.Invalid("a double input without further scaling");
                }

                var fill = step.Required("fill");
                var replacement = fill.FiniteNumber();
                FittedStandardizer? scaler = null;
                if (step.Optional("scaler") is { } saved)
                {
                    RequireKind(saved, PipelineFormat.StandardizerKind);
                    scaler = PipelineFormat.ReadStandardizer(file, saved, 1);
                    if (!double.IsFinite(scaler.Means[0]) || !double.IsFinite(scaler.Scales[0]) || scaler.Scales[0] <= 0)
                    {
                        throw saved.Invalid("a finite mean and a finite positive scale in the input units");
                    }

                    // A missing value must be usable with this scaler, including its rounding corrections.
                    Span<double> probe = [replacement];
                    try
                    {
                        scaler.TransformColumn(probe, input.Name, null);
                    }
                    catch (OverflowException)
                    {
                        throw fill.Invalid("a replacement that stays finite after standardization");
                    }
                }

                return new FittedNumericFeature(Col.Named<double>(input.Name), replacement, scaler);
            case Treatment:
                step.CheckObject("input", "version", "kind", "unknownLast");
                if (input is not CategoricalInput<string> { Kind: CodingKind.Treatment } category
                    || category.Levels.Keys.Any(key => key.Trim() != key))
                {
                    throw step.Invalid("treatment coding with trimmed text keys");
                }

                var keys = category.Levels.Keys;
                var unknown = step.Required("unknownLast").Boolean();
                if (unknown && category.ReferenceIndex == keys.Count - 1)
                {
                    throw step.Invalid("a known reference level");
                }

                return new FittedTreatmentFeature(Col.Named<string>(input.Name), category.Levels, unknown ? keys[^1] : null);
            default:
                throw PipelineFormat.UnknownStep(step, kind);
        }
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
