// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Writes and reads the <c>axiotypic.regression-predictor</c> format. See <c>docs/saved-files.md</c> for its fields.</summary>
internal static class PredictorFormat
{
    private const string Coefficients = "coefficients";
    private const string ResidualScale = "residualScale";

    // The round-trip form of a date, a time and its offset from UTC.
    private const string TimeFormat = "O";

    // Only a posterior uses float32.
    private static readonly SavedFormat s_format = new("axiotypic.regression-predictor", 1,
        SavedElementType.Float64, SavedElementType.Float32, SavedElementType.Int32);

    private static readonly (bool IsPosterior, string Name)[] s_sources = [(false, "estimate"), (true, "posterior")];

    private static readonly (bool UseDoublePrecision, string Name)[] s_elementTypes = [(true, "float64"), (false, "float32")];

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
            var posterior = state.Posterior;
            json.WriteString("source", s_sources.Single(source => source.IsPosterior == posterior is not null).Name);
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

            var useDoublePrecision = posterior?.UseDoublePrecision ?? true;
            json.WriteString("elementType", s_elementTypes.Single(type => type.UseDoublePrecision == useDoublePrecision).Name);
            if (posterior is null)
            {
                WriteEstimates(writer, state);
            }
            else
            {
                WritePosterior(writer, state.Schema, posterior);
            }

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

        var isPosterior = SavedRegression.ReadWord(content.Required("source"), s_sources, source => source.Name).IsPosterior;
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
        content.CheckObject([.. s_fields, .. isPosterior ? ListPosteriorFields(link, isMixed) : ListFields(link, isMixed)]);
        var elementType = content.Required("elementType");
        var useDoublePrecision = SavedRegression.ReadWord(elementType, s_elementTypes, type => type.Name).UseDoublePrecision;
        if (!isPosterior && !useDoublePrecision)
        {
            throw elementType.Invalid("'float64' for an estimate");
        }

        var state = new PredictorState
        {
            Schema = schema,
            Link = link,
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

        if (isPosterior)
        {
            return state with { Posterior = ReadPosterior(file, content, state, useDoublePrecision) };
        }

        var p = population.ColumnCount;
        state = state with { Coefficients = SavedRegression.Finite(file, content.Required(Coefficients), p) };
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
            yield return ResidualScale;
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

    private static IEnumerable<string> ListPosteriorFields(Link link, bool isMixed)
    {
        yield return "draws";
        yield return "weights";
        yield return "checks";
        if (link == Link.Identity)
        {
            yield return ResidualScale;
        }

        if (link == Link.Logit)
        {
            yield return "trials";
        }

        if (isMixed)
        {
            yield return "varying";
        }
    }

    private static void WriteEstimates(SavedModelWriter writer, PredictorState state)
    {
        var json = writer.Json;
        var p = state.Coefficients.Length;
        writer.WriteFiniteArray(Coefficients, Coefficients, state.Coefficients, p);
        if (state.ResidualScale is { } scale)
        {
            SavedJson.WriteNumber(json, ResidualScale, scale);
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
            writer.WriteFiniteArray("effects", NameBlockArray(i, "effects"), state.Effects[i], groups.Count, design.ColumnCount);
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

    private static string NameBlockArray(int block, string field) =>
        string.Create(CultureInfo.InvariantCulture, $"varying.{block}.{field}");

    private static void WritePosterior(SavedModelWriter writer, ModelSchema schema, PredictorPosterior posterior)
    {
        var json = writer.Json;
        var draws = posterior.DrawCount;
        json.WriteNumber("draws", draws);
        posterior.Coefficients.Write(writer, Coefficients, Coefficients, draws, schema.Population!.ColumnCount);
        posterior.ResidualScales?.Write(writer, ResidualScale, ResidualScale, draws);
        if (posterior.Effects.Count != 0)
        {
            json.WriteStartArray("varying");
            for (var i = 0; i < posterior.Effects.Count; i++)
            {
                var (groups, design, _) = schema.Varying[i];
                var q = design.ColumnCount;
                json.WriteStartObject();
                posterior.Effects[i].Write(writer, "effects", NameBlockArray(i, "effects"), draws, groups.Count, q);
                posterior.Factors[i].Write(writer, "factor", NameBlockArray(i, "factor"), draws, PredictorPosterior.TriangleLength(q));
                json.WriteEndObject();
            }

            json.WriteEndArray();
        }

        if (posterior.Weights is { } weights)
        {
            writer.WriteFiniteArray("weights", "weights", weights, draws);
        }

        var checks = posterior.Checks;
        json.WriteStartObject("checks");
        json.WriteNumber("divergences", checks.Divergences);
        WriteCheck("rHat", checks.RankNormalizedRHat);
        WriteCheck("bulkEffectiveSampleSize", checks.BulkEffectiveSampleSize);
        WriteCheck("tailEffectiveSampleSize", checks.TailEffectiveSampleSize);
        json.WriteBoolean("modelProved", checks.IsModelProved);
        json.WriteEndObject();

        void WriteCheck(string name, double? value)
        {
            if (value is { } number)
            {
                SavedJson.WriteNumber(json, name, number);
            }
        }
    }

    private static PredictorPosterior ReadPosterior(SavedFile file, SavedField content, PredictorState state, bool useDoublePrecision)
    {
        var drawsField = content.Required("draws");
        var draws = drawsField.Integer<int>();
        if (draws < 1)
        {
            throw drawsField.Invalid("a positive number");
        }

        // The shapes of the arrays fix every other count, and the header has checked their lengths.
        var posterior = new PredictorPosterior
        {
            DrawCount = draws,
            UseDoublePrecision = useDoublePrecision,
            Coefficients = Read(content.Required(Coefficients), state.Schema.Population!.ColumnCount),
            Weights = ReadWeights(file, content.Optional("weights"), draws),
            Checks = ReadChecks(content.Required("checks")),
        };
        if (state.Link == Link.Identity)
        {
            var field = content.Required(ResidualScale);
            var scales = PredictorNumbers.Read(file, field, useDoublePrecision, draws);
            CheckNotNegative(field, scales, start: 0, stride: 1);
            posterior = posterior with { ResidualScales = scales };
        }

        if (state.Schema.Varying.Count == 0)
        {
            return posterior;
        }

        var blocks = ReadBlocks(content, state.Schema, (item, block) =>
        {
            item.CheckObject("effects", "factor");
            var effects = PredictorNumbers.Read(file, item.Required("effects"), useDoublePrecision, draws, block.Groups.Count,
                block.Design.ColumnCount);
            return (Effects: effects, Factor: ReadFactor(item.Required("factor"), block));
        });
        return posterior with
        {
            Effects = [.. blocks.Select(block => block.Effects)],
            Factors = [.. blocks.Select(block => block.Factor)],
        };

        PredictorNumbers Read(SavedField field, int columns) =>
            PredictorNumbers.Read(file, field, useDoublePrecision, draws, columns);

        PredictorNumbers ReadFactor(SavedField field, VaryingSchema block)
        {
            var q = block.Design.ColumnCount;
            int length;
            try
            {
                length = PredictorPosterior.TriangleLength(q);
            }
            catch (OverflowException)
            {
                throw SavedFileError.Load(SavedFileError.LimitExceeded, $"The factor at {field.Path} cannot fit in one array.");
            }

            var factor = Read(field, length);
            for (var i = 0; i < q; i++)
            {
                var diagonal = PredictorPosterior.TriangleLength(i + 1) - 1;
                CheckNotNegative(field, factor, diagonal, length);
                for (var j = diagonal - i; j < diagonal && block.Covariance == Covariance.Diagonal; j++)
                {
                    for (var draw = 0; draw < draws; draw++)
                    {
                        if (factor[(draw * length) + j] != 0)
                        {
                            throw field.Invalid("zeros off the diagonal of a diagonal covariance");
                        }
                    }
                }
            }

            return factor;
        }
    }

    /// <summary>Checks one number of each draw, which is a standard deviation or a part of one.</summary>
    private static void CheckNotNegative(SavedField field, PredictorNumbers numbers, int start, int stride)
    {
        // The step past the last draw can be wider than the array.
        for (long i = start; i < numbers.Count; i += stride)
        {
            if (numbers[(int)i] < 0)
            {
                throw field.Invalid("standard deviations that are not negative");
            }
        }
    }

    private static ReadOnlyMemory<double>? ReadWeights(SavedFile file, SavedField? optional, int draws)
    {
        if (optional is not { } field)
        {
            return null;
        }

        const double Tolerance = 1e-9;
        var weights = SavedRegression.Finite(file, field, draws);
        var values = weights.Span;
        var sum = new NeumaierSum<double>();
        var areEqual = true;
        foreach (var weight in values)
        {
            if (!(weight > 0))
            {
                throw field.Invalid("positive weights");
            }

            sum.Add(weight);
            areEqual &= weight == values[0];
        }

        sum.Add(-1);
        return !(Math.Abs(sum.GetSum()) <= Tolerance) ? throw field.Invalid("weights with a sum of 1")
            : areEqual ? throw field.Invalid("unequal weights, or no field for equal ones")
            : weights;
    }

    private static PosteriorChecks ReadChecks(SavedField field)
    {
        field.CheckObject("divergences", "rHat", "bulkEffectiveSampleSize", "tailEffectiveSampleSize", "modelProved");
        var divergences = field.Required("divergences");
        var count = divergences.Integer<int>();
        return new PosteriorChecks(count >= 0 ? count : throw divergences.Invalid("a number that is not negative"),
            field.Optional("rHat") is { } rHat ? NotNegative(rHat, rHat.Number()) : null,
            ReadSize("bulkEffectiveSampleSize"), ReadSize("tailEffectiveSampleSize"), field.Required("modelProved").Boolean());

        double? ReadSize(string name) => field.Optional(name) is { } size ? NotNegative(size, size.FiniteNumber()) : null;

        // This also refuses NaN.
        static double NotNegative(SavedField field, double number) =>
            number >= 0 ? number : throw field.Invalid("a number that is not negative");
    }

    /// <summary>Reads one item for each varying block of the schema.</summary>
    private static T[] ReadBlocks<T>(SavedField content, ModelSchema schema, Func<SavedField, VaryingSchema, T> read)
    {
        var varying = content.Required("varying");
        if (varying.Count() != schema.Varying.Count)
        {
            throw SavedFileError.Load(SavedFileError.DimensionMismatch,
                $"The schema has another number of varying blocks than {varying.Path}.");
        }

        var position = 0;
        return varying.Items(item => read(item, schema.Varying[position++]));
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
            predictor = SavedRegression.ReadSolver(file, content.Required(Coefficients), solver, hasIntercept, p);
            factor = hasCovariance ? SavedRegression.Finite(file, solver.Required("covarianceFactor"), p, p) : null;
        }

        state = state with { Solver = predictor, ResidualScale = ReadScale(content.Optional(ResidualScale)) };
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
        return content.Required(ResidualScale).Number().Equals(SavedRegression.GetResidualScale(norm, freedom))
            ? state with { Covariance = new PredictorCovariance(factor, freedom, norm) }
            : throw content.Required(ResidualScale).Invalid("the value that the residual norm gives");
    }

    private static PredictorState ReadMixed(SavedFile file, SavedField content, PredictorState state)
    {
        var effects = ReadBlocks(content, state.Schema, (item, block) =>
        {
            item.CheckObject("effects");
            return SavedRegression.Finite(file, item.Required("effects"), block.Groups.Count, block.Design.ColumnCount);
        });
        var checks = content.Required("checks");
        checks.CheckObject("singular");
        return state with
        {
            Effects = effects,
            IsSingular = checks.Required("singular").Boolean(),
            ResidualScale = state.Link == Link.Identity ? ReadScale(content.Required(ResidualScale)) : null,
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
