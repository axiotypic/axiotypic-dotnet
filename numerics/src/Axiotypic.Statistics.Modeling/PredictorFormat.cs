// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Writes and reads the <c>axiotypic.regression-predictor</c> format. See <c>docs/saved-files.md</c> for its fields.</summary>
internal static class PredictorFormat
{
    private const string Estimate = "estimate";

    // Version 1 also describes a posterior, which this version of the library refuses by name.
    private const string Posterior = "posterior";

    private const string Float64 = "float64";

    // The round-trip form of a date, a time and its offset from UTC.
    private const string TimeFormat = "O";

    // Only a posterior uses float32. Without it here, the reader would report the type of an array and not the source.
    private static readonly SavedFormat s_format = new("axiotypic.regression-predictor", 1,
        SavedElementType.Float64, SavedElementType.Float32, SavedElementType.Int32);

    private static readonly string[] s_fields =
        ["format", "version", "source", "family", "link", "response", "offset", "elementType", "coefficients", "libraryVersion",
            "label", "schema"];

    // These say how far a Gaussian estimate can be from the truth, together with the factor in the solver.
    private static readonly string[] s_residualFields = ["degreesOfFreedom", "residualNorm", "residualExponent"];

    public static void Save(Stream destination, PredictorState state, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        SchemaFormat.Check(state.Schema, limits);
        CheckText(state.ResponseName, "The name of the response");
        CheckText(state.Offset?.Name, "The name of the offset");
        CheckText(state.Trials?.Name, "The name of the trials");
        CheckText(state.Label?.Name, "The name in the label");
        SavedModelWriter.Save(destination, s_format, SavedTrainingData.None, limits, writer =>
        {
            var json = writer.Json;
            json.WriteString("source", Estimate);
            SavedRegression.WriteLink(json, state.Link);
            if (state.ResponseName is { } response)
            {
                json.WriteString("response", response);
            }

            if (state.Offset is { } offset)
            {
                json.WriteStartObject("offset");
                json.WriteString("kind", SavedRegression.NameOffset(state.IsLogExposure));
                WriteColumn(offset);
                json.WriteEndObject();
            }

            if (state.Trials is { } trials)
            {
                json.WriteStartObject("trials");
                WriteColumn(trials);
                json.WriteEndObject();
            }

            json.WriteString("elementType", Float64);
            WriteEstimates(writer, state);
            json.WriteString("libraryVersion", state.LibraryVersion);
            if (state.Label is { } label)
            {
                json.WriteStartObject("label");
                WriteOptional("name", label.Name);
                WriteOptional("created", label.Created?.ToString(TimeFormat, CultureInfo.InvariantCulture));
                WriteOptional("sourceSha256", label.SourceSha256);
                json.WriteEndObject();
            }

            json.WritePropertyName("schema");
            SchemaFormat.Write(json, state.Schema);

            void WriteColumn(PredictorColumn column)
            {
                json.WriteString("name", column.Name);
                json.WriteString("type", column.Type.Name);
            }

            void WriteOptional(string name, string? text)
            {
                if (text is not null)
                {
                    json.WriteString(name, text);
                }
            }
        });

        static void CheckText(string? text, string place)
        {
            if (text is not null)
            {
                SavedJson.CheckText(text, place);
            }
        }
    }

    public static PredictorState Load(Stream source, SavedFileLimits limits)
    {
        var file = SavedFile.Read(source, s_format, limits);
        var content = file.Content;
        _ = s_format.Check(content);
        if (file.TrainingData != SavedTrainingData.None)
        {
            throw SavedFileError.Load(SavedFileError.InvalidValue,
                "A predictor holds no training data, but this file says that it does.");
        }

        var sourceField = content.Required("source");
        switch (sourceField.Text())
        {
            case Estimate:
                break;
            case Posterior:
                throw SavedFileError.Load(SavedFileError.UnsupportedContent,
                    "The file holds the draws of a posterior. This version of the library reads only predictors from an estimate.");
            default:
                throw SavedFileError.Load(SavedFileError.UnknownType, $"The word at {sourceField.Path} is unknown.");
        }

        var link = SavedRegression.ReadLink(content);
        var schema = SchemaFormat.Read(content.Required("schema"), limits.MaxColumns);
        if (schema.Population is not { } population)
        {
            throw SavedFileError.Load(SavedFileError.UnsupportedContent, "A predictor has population columns.");
        }

        if (schema.Varying.Select(block => block.Groups).Distinct().Count() != schema.Groups.Count)
        {
            throw SavedFileError.Load(SavedFileError.UnsupportedContent, "Every group of a predictor has a varying block.");
        }

        var isMixed = schema.Varying.Count != 0;
        content.CheckObject([.. s_fields, .. ListFields(link, isMixed)]);
        var elementType = content.Required("elementType");
        if (elementType.Text() != Float64)
        {
            throw elementType.Invalid($"'{Float64}' for an estimate");
        }

        var p = population.ColumnCount;
        var state = new PredictorState
        {
            Schema = schema,
            Link = link,
            Coefficients = SavedRegression.Finite(file, content.Required("coefficients"), p),
            ResponseName = content.Optional("response")?.NonblankText(),
            Trials = content.Optional("trials") is { } trials ? ReadColumn(trials, "name", "type") : null,
            LibraryVersion = content.Required("libraryVersion").NonblankText(),
            Label = content.Optional("label") is { } label ? ReadLabel(label) : null,
        };
        if (content.Optional("offset") is { } offset)
        {
            state = state with
            {
                Offset = ReadColumn(offset, "kind", "name", "type"),
                IsLogExposure = SavedRegression.ReadOffsetKind(offset.Required("kind"), link),
            };
        }

        if (state.FindRepeatedName() is not null)
        {
            throw content.Invalid("a different name for each column");
        }

        return isMixed ? ReadMixed(file, content, state)
            : link == Link.Identity ? ReadGaussian(file, content, state)
            : content.Optional("covarianceFactor") is { } factor
                ? state with { Covariance = new PredictorCovariance(SavedRegression.Finite(file, factor, p, p)) }
            : state;
    }

    private static IEnumerable<string> ListFields(Link link, bool isMixed)
    {
        if (link == Link.Identity)
        {
            yield return "residualScale";
        }

        if (link == Link.Logit)
        {
            yield return "trials";
        }

        foreach (var field in isMixed ? ["varying", "checks"] : link == Link.Identity ? [.. s_residualFields, "solver"]
            : (string[])["covarianceFactor"])
        {
            yield return field;
        }
    }

    private static void WriteEstimates(SavedModelWriter writer, PredictorState state)
    {
        var json = writer.Json;
        var p = state.Coefficients.Length;
        writer.WriteFiniteArray("coefficients", "coefficients", state.Coefficients, p);
        if (state.ResidualScale is { } scale)
        {
            SavedJson.WriteNumber(json, "residualScale", scale);
        }

        var covariance = state.Covariance;
        if (covariance is { DegreesOfFreedom: > 0 })
        {
            json.WriteNumber("degreesOfFreedom", covariance.DegreesOfFreedom);
            SavedRegression.WriteResidualNorm(json, covariance.ResidualNorm);
        }

        if (state.Solver is { } solver)
        {
            json.WriteStartObject("solver");
            SavedRegression.WriteSolver(writer, solver);
            WriteFactor();
            json.WriteEndObject();
        }
        else
        {
            WriteFactor();
        }

        if (state.Effects.Count == 0)
        {
            return;
        }

        json.WriteStartArray("varying");
        for (var i = 0; i < state.Effects.Count; i++)
        {
            var (groups, design, _) = state.Schema.Varying[i];
            json.WriteStartObject();
            writer.WriteFiniteArray("effects", string.Create(CultureInfo.InvariantCulture, $"varying.{i}.effects"), state.Effects[i],
                groups.Count, design.ColumnCount);
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteStartObject("checks");
        json.WriteBoolean("singular", state.IsSingular);
        json.WriteEndObject();

        void WriteFactor()
        {
            if (covariance?.Factor is { } factor)
            {
                writer.WriteFiniteArray("covarianceFactor", "covarianceFactor", factor, p, p);
            }
        }
    }

    private static PredictorState ReadGaussian(SavedFile file, SavedField content, PredictorState state)
    {
        var population = state.Schema.Population!;
        var p = population.ColumnCount;
        var hasCovariance = content.Optional("degreesOfFreedom") is not null;
        if (!hasCovariance && s_residualFields.Any(field => content.Optional(field) is not null))
        {
            throw SavedFileError.Load(SavedFileError.MissingField, "The residual norm of a predictor needs 'degreesOfFreedom'.");
        }

        // An intercept alone needs no scaling, and its coefficient is exactly the value that predictions use.
        var hasIntercept = population.Terms[0].Kind == TermKind.Intercept;
        MultipleLinearRegressionPredictor? predictor = null;
        ReadOnlyMemory<double>? factor = null;
        if (hasIntercept && p == 1)
        {
            if (content.Optional("solver") is not null)
            {
                throw SavedFileError.Load(SavedFileError.UnknownField, "A predictor with an intercept alone has no field 'solver'.");
            }
        }
        else
        {
            var solver = content.Required("solver");
            solver.CheckObject(hasCovariance ? [.. SavedRegression.SolverFields, "covarianceFactor"] : SavedRegression.SolverFields);
            predictor = SavedRegression.ReadSolver(file, content.Required("coefficients"), solver, hasIntercept, p);
            factor = hasCovariance ? SavedRegression.Finite(file, solver.Required("covarianceFactor"), p, p) : null;
        }

        state = state with { Solver = predictor, ResidualScale = ReadScale(content.Optional("residualScale")) };
        if (!hasCovariance)
        {
            return state;
        }

        var freedomField = content.Required("degreesOfFreedom");
        var freedom = freedomField.Integer<int>();
        if (freedom < 1)
        {
            throw freedomField.Invalid("a positive number");
        }

        // The scale is for other programs. Basic arithmetic gives the same bits on every machine.
        var norm = SavedRegression.ReadResidualNorm(content);
        return content.Required("residualScale").Number().Equals(SavedRegression.GetResidualScale(norm, freedom))
            ? state with { Covariance = new PredictorCovariance(factor, freedom, norm) }
            : throw content.Required("residualScale").Invalid("the value that the residual norm gives");
    }

    private static PredictorState ReadMixed(SavedFile file, SavedField content, PredictorState state)
    {
        var varying = content.Required("varying");
        var blocks = state.Schema.Varying;
        if (varying.Count() != blocks.Count)
        {
            throw SavedFileError.Load(SavedFileError.DimensionMismatch,
                $"The schema has another number of varying blocks than {varying.Path}.");
        }

        var checks = content.Required("checks");
        checks.CheckObject("singular");
        var position = 0;
        return state with
        {
            Effects = varying.Items(item =>
            {
                item.CheckObject("effects");
                var block = blocks[position++];
                return SavedRegression.Finite(file, item.Required("effects"), block.Groups.Count, block.Design.ColumnCount);
            }),
            IsSingular = checks.Required("singular").Boolean(),
            ResidualScale = state.Link == Link.Identity ? ReadScale(content.Required("residualScale")) : null,
        };
    }

    private static double? ReadScale(SavedField? field) => field is not { } scale ? null
        : scale.Number() is >= 0 and var value ? value : throw scale.Invalid("a number that is not negative");

    private static PredictorColumn ReadColumn(SavedField field, params ReadOnlySpan<string> fields)
    {
        field.CheckObject(fields);
        return new PredictorColumn(field.Required("name").NonblankText(), SavedNumberType.Find(field.Required("type")));
    }

    private static PredictorLabel ReadLabel(SavedField field)
    {
        field.CheckObject("name", "created", "sourceSha256");
        var label = new PredictorLabel
        {
            Name = field.Optional("name")?.NonblankText(),
            Created = field.Optional("created") is { } created ? ReadTime(created) : null,
            SourceSha256 = field.Optional("sourceSha256") is { } hash ? ReadHash(hash) : null,
        };
        return label.IsEmpty ? throw field.Invalid("at least one fact") : label;

        // One time has one text, so that a loaded predictor saves as the same file.
        static DateTimeOffset ReadTime(SavedField field) =>
            DateTimeOffset.TryParseExact(field.Text(), TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) &&
                time.ToString(TimeFormat, CultureInfo.InvariantCulture) == field.Text()
                ? time : throw field.Invalid("a time such as '2026-05-01T09:30:00.0000000+00:00'");

        static string ReadHash(SavedField field) =>
            field.Text() is var text && PredictorLabel.IsHash(text) && !text.Any(char.IsAsciiLetterUpper) ? text
                : throw field.Invalid("64 hexadecimal digits in lower case");
    }
}
