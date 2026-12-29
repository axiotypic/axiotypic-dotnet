// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Writes and reads the <c>axiotypic.regression-fit</c> format. See <c>docs/saved-files.md</c> for its fields.</summary>
/// <remarks>
/// Version 1 holds fixed-effect fits. Version 2 adds mixed-effects fits, which <see cref="MixedFitFormat"/> writes and
/// reads. Version 3 lets a singular one have a Kenward-Roger adjustment. Version 4 names the formula for the covariance of a
/// mixed one. Version 5 adds the errors of the group modes. The fields of a fixed-effect fit are the same in all.
/// </remarks>
internal static class FitFormat
{
    private static readonly SavedFormat s_format = new("axiotypic.regression-fit", 5,
        SavedElementType.Float64, SavedElementType.Int32);

    private static readonly string[] s_fields =
        ["format", "version", "family", "link", "offset", "observations", "iterations", "schema", "degreesOfFreedom",
            "deviance", "logLikelihood", "coefficients", "covariance"];

    private static readonly string[] s_countFields = [.. s_fields, "covarianceFactor"];

    private static readonly string[] s_gaussianFields =
        [.. s_fields, "residualVariance", "residualNorm", "residualExponent", "solver"];

    public static void Save(Stream destination, RegressionFit fit, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var schema = new ModelSchema(fit.Schema);
        SchemaFormat.Check(schema, limits);
        Write(destination, fit.TrainingData, limits, writer =>
        {
            var json = writer.Json;
            WriteSummary(json, fit.Summary);
            json.WriteNumber("degreesOfFreedom", fit.DegreesOfFreedom);
            SavedJson.WriteNumber(json, "deviance", fit.Deviance);
            SavedJson.WriteNumber(json, "logLikelihood", fit.LogLikelihood);
            WriteEstimates(writer, fit);
            json.WritePropertyName("schema");
            SchemaFormat.Write(json, schema);
        });
    }

    /// <summary>Writes one file of this format. The callback writes the fields after the version.</summary>
    internal static void Write(Stream destination, SavedTrainingData trainingData, SavedFileLimits limits, Action<SavedModelWriter> write) =>
        SavedModelWriter.Save(destination, s_format, trainingData, limits, write);

    /// <summary>Reads a file of any version that this library knows, before any check of its own fields.</summary>
    internal static SavedFile Read(Stream source, SavedFileLimits limits, out int version)
    {
        var file = SavedFile.Read(source, s_format, limits);
        version = s_format.Check(file.Content);
        return file;
    }

    public static TFit Load<TFit>(Stream source, SavedFileLimits limits) where TFit : RegressionFit
    {
        var file = Read(source, limits, out var version);
        var content = file.Content;
        if (version >= 2 && content.Optional("method") is not null)
        {
            throw SavedFileError.Load(SavedFileError.UnsupportedContent,
                "The file holds a mixed-effects fit. Load it with GeneralizedLinearMixedModel.Load.");
        }

        if (file.TrainingData != SavedTrainingData.None)
        {
            throw SavedFileError.Load(SavedFileError.InvalidValue,
                "A fixed-effect fit holds no training data, but this file says that it does.");
        }

        var (summary, schema) = ReadSummary(content, limits);
        content.CheckObject(summary.Link == Link.Identity ? s_gaussianFields : s_countFields);
        if (schema.Groups.Count != 0)
        {
            throw SavedFileError.Load(SavedFileError.UnsupportedContent, "A fixed-effect fit has no groups.");
        }

        // A Gaussian fit has a direct solution. The others take at least one step.
        if (summary.Link == Link.Identity ? summary.Iterations != 0 : summary.Iterations < 1)
        {
            throw content.Required("iterations").Invalid("a number of iterations that the solver can take");
        }

        RegressionFit fit = summary.Link switch
        {
            Link.Identity => new GaussianFit(summary, ReadGaussian(file, content, summary)),
            Link.Logit => new BinomialFit(summary, ReadCount(file, content, summary)),
            _ => new PoissonFit(summary, ReadCount(file, content, summary)),
        };
        if (fit.DegreesOfFreedom >= (fit is GaussianFit ? 1 : 0) && !fit.CovarianceMatchesFactor())
        {
            throw content.Required("covariance").Invalid("the covariance that the saved factor gives");
        }

        return fit as TFit ?? throw SavedFileError.Load(SavedFileError.UnsupportedContent,
            $"The file holds a '{fit.GetType().Name}', not a '{typeof(TFit).Name}'.");
    }

    internal static void WriteSummary(Utf8JsonWriter json, FitSummary summary)
    {
        SavedRegression.WriteLink(json, summary.Link);
        if (summary.IsLogExposure is { } exposure)
        {
            json.WriteString("offset", SavedRegression.NameOffset(exposure));
        }

        json.WriteNumber("observations", summary.Observations);
        json.WriteNumber("iterations", summary.Iterations);
    }

    /// <summary>Reads the fields that every fit has. The caller checks the names of all fields.</summary>
    internal static (FitSummary Summary, ModelSchema Schema) ReadSummary(SavedField content, SavedFileLimits limits)
    {
        var link = SavedRegression.ReadLink(content);
        bool? exposure = content.Optional("offset") is { } offset ? SavedRegression.ReadOffsetKind(offset, link) : null;
        var observations = content.Required("observations").Integer<int>();
        if (observations < 1)
        {
            throw content.Required("observations").Invalid("a positive number");
        }

        var iterations = content.Required("iterations").Integer<int>();
        var schema = SchemaFormat.Read(content.Required("schema"), limits.MaxColumns);
        return schema.Population is { } population
            ? (new FitSummary(population, link, exposure, observations, iterations), schema)
            : throw SavedFileError.Load(SavedFileError.UnsupportedContent, "A fit has population columns.");
    }

    private static void WriteEstimates(SavedModelWriter writer, RegressionFit fit)
    {
        var json = writer.Json;
        var p = fit.Rank;
        if (fit is CountFit { State: var count })
        {
            writer.WriteArray<double>("coefficients", "coefficients", count.Coefficients, p);
            writer.WriteArray<double>("covariance", "covariance", count.Covariance, p, p);
            writer.WriteArray<double>("covarianceFactor", "covarianceFactor", count.Factor, p, p);
            return;
        }

        var gaussian = ((GaussianFit)fit).State;
        SavedJson.WriteNumber(json, "residualVariance", gaussian.ResidualVariance);
        SavedRegression.WriteResidualNorm(json, gaussian.ResidualNorm);
        writer.WriteArray<double>("coefficients", "coefficients", gaussian.Coefficients, p);
        writer.WriteArray<double>("covariance", "covariance", gaussian.Covariance, p, p);
        if (gaussian.Slopes is not { } slopes)
        {
            return;
        }

        json.WriteStartObject("solver");
        SavedRegression.WriteSolver(writer, slopes.Predictor);
        SavedJson.WriteNumber(json, "rSquared", slopes.RSquared);
        if (gaussian.DegreesOfFreedom > 0)
        {
            SavedJson.WriteNumber(json, "fStatistic", slopes.FStatistic);
            writer.WriteArray<double>("covarianceFactor", "covarianceFactor", slopes.Factor, p, p);
            writer.WriteArray<double>("standardErrors", "standardErrors", slopes.StandardErrors, p);
            writer.WriteArray<double>("statistics", "statistics", slopes.Statistics, p);
        }

        json.WriteEndObject();
    }

    private static CountState ReadCount(SavedFile file, SavedField content, FitSummary summary)
    {
        var p = summary.Schema.ColumnCount;
        CheckDegreesOfFreedom(content, summary, p);
        return new CountState(SavedRegression.Finite(file, content.Required("coefficients"), p),
            SavedRegression.Finite(file, content.Required("covarianceFactor"), p, p), ReadCovariance(file, content, p),
            content.Required("deviance").FiniteNumber() is >= 0 and var deviance ? deviance
                : throw content.Required("deviance").Invalid("a number that is not negative"),
            content.Required("logLikelihood").FiniteNumber());
    }

    private static GaussianState ReadGaussian(SavedFile file, SavedField content, FitSummary summary)
    {
        var schema = summary.Schema;
        var p = schema.ColumnCount;
        var freedom = CheckDegreesOfFreedom(content, summary, p);
        var norm = SavedRegression.ReadResidualNorm(content);
        var exact = norm.Value == 0;
        var likelihood = content.Required("logLikelihood");
        if (exact ? !double.IsPositiveInfinity(likelihood.Number()) : !double.IsFinite(likelihood.Number()))
        {
            throw likelihood.Invalid("a finite number, or infinity for a perfect fit");
        }

        var covariance = freedom > 0 ? ReadCovariance(file, content, p)
            : file.Values<double>(content.Required("covariance"), p, p);
        if (freedom == 0 && !TensorPrimitives.IsNaNAll(covariance.Span))
        {
            throw content.Required("covariance").Invalid("only NaN without residual degrees of freedom");
        }

        // An intercept alone needs no scaling, and its coefficient is exactly the value that predictions use.
        var hasIntercept = schema.Terms[0].Kind == TermKind.Intercept;
        if (hasIntercept && p == 1 && content.Optional("solver") is not null)
        {
            throw SavedFileError.Load(SavedFileError.UnknownField, "A fit of an intercept alone has no field 'solver'.");
        }

        var state = new GaussianState(summary.Observations, norm, SavedRegression.Finite(file, content.Required("coefficients"), p),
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
        string[] fields = [.. SavedRegression.SolverFields, "rSquared"];
        solver.CheckObject(freedom == 0 ? fields : [.. fields, "fStatistic", "covarianceFactor", "standardErrors", "statistics"]);
        var predictor = SavedRegression.ReadSolver(file, content.Required("coefficients"), solver, hasIntercept, p);
        var rSquared = solver.Required("rSquared").Number();
        if (rSquared is < 0 or > 1)
        {
            throw solver.Required("rSquared").Invalid("a number from 0 to 1, or NaN");
        }

        if (freedom == 0)
        {
            var missing = new double[p];
            Array.Fill(missing, double.NaN);
            return new GaussianSlopes(predictor, default, missing, missing, rSquared, double.NaN);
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

        return new GaussianSlopes(predictor, SavedRegression.Finite(file, solver.Required("covarianceFactor"), p, p), errors,
            statistics, rSquared, statistic);
    }

    private static int CheckDegreesOfFreedom(SavedField content, FitSummary summary, int columns)
    {
        var field = content.Required("degreesOfFreedom");
        var freedom = field.Integer<int>();
        return freedom >= 0 && freedom == summary.Observations - columns ? freedom
            : throw SavedFileError.Load(SavedFileError.DimensionMismatch,
                $"The observations less the columns do not give the number at {field.Path}.");
    }

    /// <summary>Checks exact symmetry, treating both signs of zero as equal and all NaNs as equal.</summary>
    internal static void CheckSymmetric(SavedField field, ReadOnlySpan<double> values, int p)
    {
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
    }

    /// <summary>Reads a symmetric matrix. <see cref="RegressionFit.CovarianceMatchesFactor()"/> checks its values.</summary>
    private static ReadOnlyMemory<double> ReadCovariance(SavedFile file, SavedField content, int p)
    {
        var field = content.Required("covariance");
        var values = file.Values<double>(field, p, p);
        CheckSymmetric(field, values.Span, p);
        return values;
    }
}
