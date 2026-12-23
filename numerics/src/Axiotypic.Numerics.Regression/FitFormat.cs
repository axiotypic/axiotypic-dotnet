// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json;
using Axiotypic.Modeling;
using Axiotypic.Numerics.Serialization;
using Scaled = Axiotypic.Numerics.LeastSquares.Scaled;

namespace Axiotypic.Numerics.Regression;

/// <summary>Writes and reads the <c>axiotypic.regression-fit</c> format. See <c>docs/saved-files.md</c> for its fields.</summary>
/// <remarks>Version 1 holds fixed-effect fits. Mixed-effects fits need more fields, and so a new version.</remarks>
internal static class FitFormat
{
    // Powers of two for units. Those of a double lie between -1074 and 1023, and a norm can go a little further.
    private const int LargestExponent = 2048;

    private static readonly SavedFormat s_format = new("axiotypic.regression-fit", 1,
        SavedElementType.Float64, SavedElementType.Int32);

    private static readonly (Link Link, string Family, string Name)[] s_links =
    [
        (Link.Identity, "gaussian", "identity"),
        (Link.Logit, "binomial", "logit"),
        (Link.Log, "poisson", "log"),
    ];

    private static readonly (FitStatus Status, string Name)[] s_statuses =
    [
        (FitStatus.Success, "success"),
        (FitStatus.MissingData, "missingData"),
        (FitStatus.RankDeficient, "rankDeficient"),
        (FitStatus.Separated, "separated"),
        (FitStatus.NotConverged, "notConverged"),
    ];

    private static readonly (bool IsLogExposure, string Name)[] s_offsets = [(false, "fixed"), (true, "logExposure")];

    private static readonly string[] s_summaryFields =
        ["format", "version", "family", "link", "offset", "status", "observations", "iterations", "schema"];

    private static readonly string[] s_estimateFields =
        [.. s_summaryFields, "degreesOfFreedom", "deviance", "logLikelihood", "coefficients", "covariance"];

    private static readonly string[] s_countFields = [.. s_estimateFields, "covarianceFactor"];

    private static readonly string[] s_gaussianFields =
        [.. s_estimateFields, "residualVariance", "residualNorm", "residualExponent", "solver"];

    public static void Save(Stream destination, RegressionFit fit, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var schema = new ModelSchema(fit.Schema);
        SchemaFormat.Check(schema, limits);
        var content = new ArrayBufferWriter<byte>();
        var arrays = new List<SavedArray>();
        using (var json = new Utf8JsonWriter(content, SavedJson.Options))
        {
            json.WriteStartObject();
            s_format.Write(json);
            WriteSummary(json, fit.Summary);
            if (fit.Status == FitStatus.Success)
            {
                json.WriteNumber("degreesOfFreedom", fit.DegreesOfFreedom);
                SavedJson.WriteNumber(json, "deviance", fit.Deviance);
                SavedJson.WriteNumber(json, "logLikelihood", fit.LogLikelihood);
                WriteEstimates(json, arrays, fit);
            }

            json.WritePropertyName("schema");
            SchemaFormat.Write(json, schema);
            json.WriteEndObject();
        }

        SavedFile.Write(destination, s_format, fit.TrainingData, writer => writer.WriteRawValue(content.WrittenSpan),
            arrays, limits);
    }

    public static TFit Load<TFit>(Stream source, SavedFileLimits limits) where TFit : RegressionFit
    {
        var file = SavedFile.Read(source, s_format, limits);
        if (file.TrainingData != SavedTrainingData.None)
        {
            throw SavedFileError.Load(SavedFileError.InvalidValue,
                "A fixed-effect fit holds no training data, but this file says that it does.");
        }

        var content = file.Content;
        var summary = ReadSummary(content, limits);
        RegressionFit fit = summary.Link switch
        {
            Link.Identity => new GaussianFit(summary, ReadGaussian(file, content, summary)),
            Link.Logit => new BinomialFit(summary, ReadCount(file, content, summary)),
            _ => new PoissonFit(summary, ReadCount(file, content, summary)),
        };
        if (fit.Status == FitStatus.Success && fit.DegreesOfFreedom >= (fit is GaussianFit ? 1 : 0) &&
            !fit.CovarianceMatchesFactor())
        {
            throw content.Required("covariance").Invalid("the covariance that the saved factor gives");
        }

        return fit as TFit ?? throw SavedFileError.Load(SavedFileError.UnsupportedContent,
            $"The file holds a '{fit.GetType().Name}', not a '{typeof(TFit).Name}'.");
    }

    private static void WriteSummary(Utf8JsonWriter json, FitSummary summary)
    {
        var (_, family, link) = s_links.Single(item => item.Link == summary.Link);
        json.WriteString("family", family);
        json.WriteString("link", link);
        if (summary.IsLogExposure is { } exposure)
        {
            json.WriteString("offset", s_offsets.Single(item => item.IsLogExposure == exposure).Name);
        }

        json.WriteString("status", s_statuses.Single(item => item.Status == summary.Status).Name);
        json.WriteNumber("observations", summary.Observations);
        json.WriteNumber("iterations", summary.Iterations);
    }

    private static FitSummary ReadSummary(SavedField content, SavedFileLimits limits)
    {
        var familyField = content.Required("family");
        var linkField = content.Required("link");
        var family = ReadWord(familyField, s_links, item => item.Family);
        var link = ReadWord(linkField, s_links, item => item.Name).Link;
        if (link != family.Link)
        {
            throw linkField.Invalid("the link of the family");
        }

        bool? exposure = null;
        if (content.Optional("offset") is { } offset)
        {
            exposure = ReadWord(offset, s_offsets, item => item.Name).IsLogExposure;
            if (exposure == true && link != Link.Log)
            {
                throw offset.Invalid("an exposure only with the log link");
            }
        }

        var statusField = content.Required("status");
        var status = ReadWord(statusField, s_statuses, item => item.Name).Status;
        content.CheckObject(status != FitStatus.Success ? s_summaryFields : link == Link.Identity ? s_gaussianFields : s_countFields);
        if (link == Link.Identity && status is FitStatus.Separated or FitStatus.NotConverged)
        {
            throw statusField.Invalid("an outcome that a Gaussian fit can have");
        }

        var observations = content.Required("observations").Integer<int>();
        if (observations < 1)
        {
            throw content.Required("observations").Invalid("a positive number");
        }

        // Only a successful count fit must have iterated. Other fits can fail before the first step.
        var iterations = content.Required("iterations").Integer<int>();
        if (iterations < 0 || (link == Link.Identity && iterations != 0) ||
            (link != Link.Identity && status == FitStatus.Success && iterations == 0))
        {
            throw content.Required("iterations").Invalid("a number of iterations that the solver can take");
        }

        var schema = SchemaFormat.Read(content.Required("schema"), limits);
        return schema.Population is { } population && schema.Groups.Count == 0
            ? new FitSummary(population, link, exposure, observations, status, iterations)
            : throw SavedFileError.Load(SavedFileError.UnsupportedContent,
                "A fixed-effect fit has population columns and no groups.");
    }

    private static T ReadWord<T>(SavedField field, T[] items, Func<T, string> name) where T : struct
    {
        var text = field.Text();
        foreach (var item in items)
        {
            if (name(item) == text)
            {
                return item;
            }
        }

        throw SavedFileError.Load(SavedFileError.UnknownType, $"The word at {field.Path} is unknown.");
    }

    private static void WriteEstimates(Utf8JsonWriter json, List<SavedArray> arrays, RegressionFit fit)
    {
        var p = fit.Rank;
        if (fit is CountFit { State: var count })
        {
            WriteArray("coefficients", count.Coefficients, p);
            WriteArray("covariance", count.Covariance, p, p);
            WriteArray("covarianceFactor", count.Factor, p, p);
            return;
        }

        var gaussian = ((GaussianFit)fit).State;
        SavedJson.WriteNumber(json, "residualVariance", gaussian.ResidualVariance);
        SavedJson.WriteFiniteNumber(json, "residualNorm", gaussian.ResidualNorm.Value);
        json.WriteNumber("residualExponent", gaussian.ResidualNorm.Exponent);
        WriteArray("coefficients", gaussian.Coefficients, p);
        WriteArray("covariance", gaussian.Covariance, p, p);
        if (gaussian.Slopes is not { } slopes)
        {
            return;
        }

        var estimates = slopes.Predictor.Estimates;
        json.WriteStartObject("solver");
        SavedJson.WriteFiniteNumber(json, "responseOrigin", estimates.ResponseOrigin);
        json.WriteNumber("responseExponent", estimates.ResponseExponent);
        WriteArray("weights", estimates.Weights, p);
        if (estimates.SmallWeights is { } small)
        {
            WriteArray("smallWeights", small, p);
        }

        WriteArray("origins", slopes.Predictor.Origins, p);
        WriteArray("exponents", slopes.Predictor.Exponents, p);
        SavedJson.WriteNumber(json, "rSquared", slopes.RSquared);
        if (gaussian.DegreesOfFreedom > 0)
        {
            SavedJson.WriteNumber(json, "fStatistic", slopes.FStatistic);
            WriteArray("covarianceFactor", slopes.Factor, p, p);
            WriteArray("standardErrors", slopes.StandardErrors, p);
            WriteArray("statistics", slopes.Statistics.Value, p);
        }

        json.WriteEndObject();

        void WriteArray<T>(string name, T[] values, params ReadOnlySpan<int> shape) where T : unmanaged
        {
            SavedJson.WriteReference(json, name, name);
            arrays.Add(SavedArray.Create<T>(name, values, shape));
        }
    }

    private static CountState? ReadCount(SavedFile file, SavedField content, FitSummary summary)
    {
        if (summary.Status != FitStatus.Success)
        {
            return null;
        }

        var p = summary.Schema.ColumnCount;
        CheckDegreesOfFreedom(content, summary, p);
        return new CountState(Finite(file, content.Required("coefficients"), p),
            Finite(file, content.Required("covarianceFactor"), p, p), ReadCovariance(file, content, p),
            content.Required("deviance").FiniteNumber() is >= 0 and var deviance ? deviance
                : throw content.Required("deviance").Invalid("a number that is not negative"),
            content.Required("logLikelihood").FiniteNumber());
    }

    private static GaussianState? ReadGaussian(SavedFile file, SavedField content, FitSummary summary)
    {
        if (summary.Status != FitStatus.Success)
        {
            return null;
        }

        var schema = summary.Schema;
        var p = schema.ColumnCount;
        var freedom = CheckDegreesOfFreedom(content, summary, p);
        var normField = content.Required("residualNorm");
        var norm = new Scaled(normField.FiniteNumber(), ReadExponent(content.Required("residualExponent")));
        var exact = norm.Value == 0;
        if (exact ? norm.Exponent != 0 : norm.Value is not (>= 1 and < 2))
        {
            throw normField.Invalid("zero, or a number from 1 to 2 and its exponent");
        }

        var likelihood = content.Required("logLikelihood");
        if (exact ? !double.IsPositiveInfinity(likelihood.Number()) : !double.IsFinite(likelihood.Number()))
        {
            throw likelihood.Invalid("a finite number, or infinity for a perfect fit");
        }

        var covariance = freedom > 0 ? ReadCovariance(file, content, p)
            : file.Values<double>(content.Required("covariance"), p, p).ToArray();
        if (freedom == 0 && !Array.TrueForAll(covariance, double.IsNaN))
        {
            throw content.Required("covariance").Invalid("only NaN without residual degrees of freedom");
        }

        // An intercept alone needs no scaling, and its coefficient is exactly the value that predictions use.
        var hasIntercept = schema.Terms[0].Kind == TermKind.Intercept;
        if (hasIntercept && p == 1 && content.Optional("solver") is not null)
        {
            throw SavedFileError.Load(SavedFileError.UnknownField, "A fit of an intercept alone has no field 'solver'.");
        }

        var state = new GaussianState(summary.Observations, norm, Finite(file, content.Required("coefficients"), p),
            covariance, likelihood.Number(),
            hasIntercept && p == 1 ? null : ReadSlopes(file, content, hasIntercept, freedom, exact, p));

        // These two are for other programs. Basic arithmetic gives the same bits on every machine.
        CheckEqual(content.Required("deviance"), state.ResidualSumOfSquares);
        CheckEqual(content.Required("residualVariance"), state.ResidualVariance);
        return state;

        static void CheckEqual(SavedField field, double expected)
        {
            if (!field.Number().Equals(expected))
            {
                throw field.Invalid("the value that the residual norm gives");
            }
        }
    }

    private static GaussianSlopes ReadSlopes(SavedFile file, SavedField content, bool hasIntercept, int freedom,
        bool exact, int p)
    {
        var solver = content.Required("solver");
        string[] fields = ["responseOrigin", "responseExponent", "weights", "smallWeights", "origins", "exponents", "rSquared"];
        solver.CheckObject(freedom == 0 ? fields : [.. fields, "fStatistic", "covarianceFactor", "standardErrors", "statistics"]);
        var small = solver.Optional("smallWeights");
        var estimates = new LeastSquares.Estimates(Finite(file, content.Required("coefficients"), p),
            Finite(file, solver.Required("weights"), p), small is { } field ? Finite(file, field, p) : null,
            solver.Required("responseOrigin").FiniteNumber(), ReadExponent(solver.Required("responseExponent")));
        var origins = Finite(file, solver.Required("origins"), p);
        var exponentsField = solver.Required("exponents");
        var exponents = file.Values<int>(exponentsField, p).ToArray();
        if (exponents.AsSpan().ContainsAnyExceptInRange(-LargestExponent, LargestExponent))
        {
            throw SavedFileError.Load(SavedFileError.LimitExceeded, $"An exponent at {exponentsField.Path} is out of range.");
        }

        // The intercept has no scale, and a fit without one measures everything from zero.
        if (hasIntercept ? origins[0] != 0 || exponents[0] != 0
            : estimates.ResponseOrigin != 0 || Array.Exists(origins, value => value != 0))
        {
            throw solver.Invalid("origins only for predictors and a response with an intercept");
        }

        var predictor = new MultipleLinearRegressionPredictor(estimates, hasIntercept, origins, exponents);
        var rSquared = solver.Required("rSquared").Number();
        if (rSquared is < 0 or > 1)
        {
            throw solver.Required("rSquared").Invalid("a number from 0 to 1, or NaN");
        }

        if (freedom == 0)
        {
            var missing = new double[p];
            Array.Fill(missing, double.NaN);
            return new GaussianSlopes(predictor, [], missing, new(missing), rSquared, double.NaN);
        }

        var statistic = solver.Required("fStatistic").Number();
        if (statistic < 0 || (double.IsNaN(statistic) && !exact))
        {
            throw solver.Required("fStatistic").Invalid("a number that is not negative");
        }

        var errors = file.Values<double>(solver.Required("standardErrors"), p).ToArray();
        if (!Array.TrueForAll(errors, value => value >= 0))
        {
            throw solver.Required("standardErrors").Invalid("numbers that are not negative");
        }

        var statistics = file.Values<double>(solver.Required("statistics"), p).ToArray();
        if (!exact && Array.Exists(statistics, double.IsNaN))
        {
            throw solver.Required("statistics").Invalid("numbers");
        }

        return new GaussianSlopes(predictor, Finite(file, solver.Required("covarianceFactor"), p, p), errors,
            new(statistics), rSquared, statistic);
    }

    private static int CheckDegreesOfFreedom(SavedField content, FitSummary summary, int columns)
    {
        var field = content.Required("degreesOfFreedom");
        var freedom = field.Integer<int>();
        return freedom >= 0 && freedom == summary.Observations - columns ? freedom
            : throw SavedFileError.Load(SavedFileError.DimensionMismatch,
                $"The observations less the columns do not give the number at {field.Path}.");
    }

    private static int ReadExponent(SavedField field) =>
        field.Integer<int>() is >= -LargestExponent and <= LargestExponent and var exponent ? exponent
            : throw SavedFileError.Load(SavedFileError.LimitExceeded, $"The exponent at {field.Path} is out of range.");

    private static double[] Finite(SavedFile file, SavedField field, params ReadOnlySpan<int> shape)
    {
        var values = file.Values<double>(field, shape).ToArray();
        return Array.TrueForAll(values, double.IsFinite) ? values : throw field.Invalid("finite numbers");
    }

    /// <summary>Reads a symmetric matrix. <see cref="RegressionFit.CovarianceMatchesFactor"/> checks its values.</summary>
    private static double[] ReadCovariance(SavedFile file, SavedField content, int p)
    {
        var field = content.Required("covariance");
        var values = file.Values<double>(field, p, p).ToArray();
        for (var i = 0; i < p; i++)
        {
            for (var j = 0; j < i; j++)
            {
                if (!values[i * p + j].Equals(values[j * p + i]))
                {
                    throw field.Invalid("a symmetric matrix");
                }
            }
        }

        return values;
    }
}
