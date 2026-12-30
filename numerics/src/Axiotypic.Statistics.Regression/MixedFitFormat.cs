// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Writes and reads a mixed-effects fit in versions 2 and later of the <c>axiotypic.regression-fit</c> format.</summary>
/// <remarks>The field <c>method</c> marks a mixed fit. See <c>docs/saved-files.md</c> for the others.</remarks>
internal static class MixedFitFormat
{
    private static readonly (MixedModelMethod Method, string Name)[] s_methods =
    [
        (MixedModelMethod.MaximumLikelihood, "maximumLikelihood"),
        (MixedModelMethod.RestrictedMaximumLikelihood, "restrictedMaximumLikelihood"),
        (MixedModelMethod.Laplace, "laplace"),
        (MixedModelMethod.AdaptiveQuadrature, "adaptiveQuadrature"),
    ];

    private static readonly (MixedModelFactorization Factorization, string Name)[] s_factorizations =
        [(MixedModelFactorization.Dense, "dense"), (MixedModelFactorization.Sparse, "sparse")];

    private static readonly (MixedCovarianceMethod Method, string Name)[] s_covarianceMethods =
        [(MixedCovarianceMethod.KnownVariances, "knownVariances"), (MixedCovarianceMethod.Curvature, "curvature")];

    private static readonly (SmallSampleProblem Problem, string Name)[] s_problems =
    [
        (SmallSampleProblem.Singular, "singular"),
        (SmallSampleProblem.NotInterior, "notInterior"),
        (SmallSampleProblem.Indefinite, "indefinite"),
        (SmallSampleProblem.OutOfRange, "outOfRange"),
        (SmallSampleProblem.Unidentified, "unidentified"),
        (SmallSampleProblem.LostDigits, "lostDigits"),
    ];

    private static readonly string[] s_fields =
        ["format", "version", "method", "quadratureOrder", "family", "link", "offset", "observations", "iterations", "projectedGradientNorm",
            "factorization", "dispersion", "logLikelihood", "covarianceMethod", "coefficients", "covariance", "covarianceFactor", "varying",
            "satterthwaite", "kenwardRoger", "schema"];

    public static void Save(Stream destination, MixedModelFit fit, bool includeKenwardRoger, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (includeKenwardRoger && fit.Method != MixedModelMethod.RestrictedMaximumLikelihood)
        {
            throw new ArgumentException("Only a Gaussian REML fit has a Kenward-Roger adjustment.", nameof(includeKenwardRoger));
        }

        var schema = fit.ModelSchema;
        SchemaFormat.Check(schema, limits);
        if (includeKenwardRoger && fit.HasTrainingRows && KenwardRogerInference.IsTooLarge(fit))
        {
            throw SavedFileError.Save(SavedFileError.LimitExceeded,
                "The Kenward-Roger adjustment needs a matrix with more elements than an array can have. Save the fit without it.");
        }

        FitFormat.Write(destination, fit.TrainingData, limits, writer =>
        {
            var json = writer.Json;
            var p = fit.Rank;
            json.WriteString("method", s_methods.Single(item => item.Method == fit.Method).Name);
            if (fit.Method == MixedModelMethod.AdaptiveQuadrature)
            {
                json.WriteNumber("quadratureOrder", fit.QuadratureOrder);
            }

            FitFormat.WriteSummary(json, fit.Summary);
            SavedJson.WriteFiniteNumber(json, "projectedGradientNorm", fit.ProjectedGradientNorm);
            json.WriteString("factorization", s_factorizations.Single(item => item.Factorization == fit.Factorization).Name);
            SavedJson.WriteFiniteNumber(json, "dispersion", fit.Dispersion);
            SavedJson.WriteFiniteNumber(json, "logLikelihood", fit.LogLikelihood);
            json.WriteString("covarianceMethod", s_covarianceMethods.Single(item => item.Method == fit.CovarianceMethod).Name);
            writer.WriteFiniteArray("coefficients", "coefficients", fit.Coefficients.AsReadOnlySpan().ToArray(), p);
            writer.WriteFiniteArray("covariance", "covariance", fit.CovarianceMemory, p, p);
            writer.WriteFiniteArray("covarianceFactor", "covarianceFactor", fit.CovarianceFactor, p, p);
            json.WriteStartArray("varying");
            for (var i = 0; i < fit.Varying.Count; i++)
            {
                var effects = fit.Varying[i];
                var q = effects.Schema.ColumnCount;
                var name = FormattableString.Invariant($"varying.{i}");
                json.WriteStartObject();
                json.WriteBoolean("singular", effects.IsSingular);
                writer.WriteFiniteArray("covariance", name + ".covariance", effects.CovarianceMemory, q, q);
                writer.WriteFiniteArray("modes", name + ".modes", effects.ModeMemory, effects.Groups.Count, q);
                if (effects.ErrorMemory is { } errors)
                {
                    writer.WriteFiniteArray("modeErrors", name + ".modeErrors", errors, effects.Groups.Count, q);
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
            if (fit.Satterthwaite is { } satterthwaite)
            {
                WriteOutcome(json, "satterthwaite", satterthwaite, summary =>
                {
                    var s = summary.Scales.Length - 1;
                    writer.WriteFiniteArray("root", "satterthwaite.root", summary.Root, p, p);
                    writer.WriteFiniteArray("products", "satterthwaite.products", summary.Products, s, p, p);
                    writer.WriteFiniteArray("scales", "satterthwaite.scales", summary.Scales, s + 1);
                    writer.WriteFiniteArray("information", "satterthwaite.information", summary.Information, s + 1, s + 1);
                });
            }

            if (includeKenwardRoger)
            {
                WriteOutcome(json, "kenwardRoger", fit.KenwardRogerOutcome, summary =>
                {
                    var s = summary.Components;
                    writer.WriteFiniteArray("covariance", "kenwardRoger.covariance", summary.Adjusted, p, p);
                    writer.WriteFiniteArray("covarianceFactor", "kenwardRoger.covarianceFactor", summary.AdjustedFactor, p, p);
                    writer.WriteFiniteArray("derivatives", "kenwardRoger.derivatives", summary.Derivatives, s, p, p);
                    writer.WriteFiniteArray("weights", "kenwardRoger.weights", summary.Weights, s + 1, s + 1);
                });
            }

            json.WritePropertyName("schema");
            SchemaFormat.Write(json, schema);
        });
    }

    public static MixedModelFit Load(Stream source, SavedFileLimits limits)
    {
        var file = FitFormat.Read(source, limits, out var version);
        var content = file.Content;
        if (version < 2 || content.Optional("method") is not { } methodField)
        {
            throw SavedFileError.Load(SavedFileError.UnsupportedContent,
                "The file holds a fixed-effect fit. Load it with GeneralizedLinearModel.Load.");
        }

        content.CheckObject(s_fields);
        var method = SavedRegression.ReadWord(methodField, s_methods, item => item.Name).Method;
        var (summary, schema) = FitFormat.ReadSummary(content, limits);
        var gaussian = summary.Link == Link.Identity;
        if (gaussian == (method is MixedModelMethod.Laplace or MixedModelMethod.AdaptiveQuadrature))
        {
            throw methodField.Invalid("a method for the family");
        }

        var order = gaussian ? 0 : 1;
        if (method == MixedModelMethod.AdaptiveQuadrature)
        {
            var orderField = content.Required("quadratureOrder");
            order = orderField.Integer<int>();
            if (order is < 1 or > 256)
            {
                throw orderField.Invalid("a number from 1 through 256");
            }

            if (schema.Varying is not [{ Design.ColumnCount: 1 }])
            {
                throw methodField.Invalid("a method for the varying blocks");
            }
        }
        else if (content.Optional("quadratureOrder") is { } unexpectedOrder)
        {
            throw unexpectedOrder.Invalid("no order, because the method is not adaptiveQuadrature");
        }

        // Only the summaries for small-sample tests are more than results, and only Gaussian fits have them.
        if (file.TrainingData != (gaussian ? SavedTrainingData.Derived : SavedTrainingData.None))
        {
            throw SavedFileError.Load(SavedFileError.InvalidValue,
                "The file does not say correctly what it keeps from the training rows.");
        }

        if (schema.Varying.Count == 0)
        {
            throw SavedFileError.Load(SavedFileError.UnsupportedContent, "A mixed-effects fit has varying blocks.");
        }

        var p = summary.Schema.ColumnCount;
        if (summary.Observations < (gaussian ? p + 1 : p))
        {
            throw SavedFileError.Load(SavedFileError.DimensionMismatch, "The fit has more columns than its observations allow.");
        }

        // The solver needs two groups with rows in each block, and as many rows as the block has columns. To tell a Gaussian
        // group intercept from the residuals, one group also needs a second row.
        foreach (var block in schema.Varying)
        {
            var fewest = gaussian && block.Design.Terms[0].Kind == TermKind.Intercept ? 3 : 2;
            if (block.Groups.Count < 2 || summary.Observations < Math.Max(fewest, block.Design.ColumnCount))
            {
                throw SavedFileError.Load(SavedFileError.DimensionMismatch, "A varying block has too few groups or observations.");
            }
        }

        if (summary.Iterations < 0)
        {
            throw content.Required("iterations").Invalid("a number that is not negative");
        }

        var gradientField = content.Required("projectedGradientNorm");
        var gradient = gradientField.FiniteNumber() is >= 0 and var norm ? norm
            : throw gradientField.Invalid("a number that is not negative");
        var dispersionField = content.Required("dispersion");
        var dispersion = dispersionField.FiniteNumber();
        if (gaussian ? !(dispersion > 0) : dispersion != 1)
        {
            throw dispersionField.Invalid("a positive variance, which is one for counts");
        }

        // Earlier versions have only one formula, and no field for it.
        var formula = MixedCovarianceMethod.KnownVariances;
        if (version >= 4)
        {
            var formulaField = content.Required("covarianceMethod");
            formula = SavedRegression.ReadWord(formulaField, s_covarianceMethods, item => item.Name).Method;
            if (gaussian && formula != MixedCovarianceMethod.KnownVariances)
            {
                throw formulaField.Invalid("the word 'knownVariances' for a Gaussian fit");
            }
        }
        else if (content.Optional("covarianceMethod") is { } unexpectedFormula)
        {
            throw unexpectedFormula.Invalid("no such field before version 4");
        }

        var coefficients = SavedRegression.Finite(file, content.Required("coefficients"), p);
        var (covariance, factor) = ReadFactoredCovariance(file, content, p);
        var varying = ReadVarying(file, content.Required("varying"), schema, version);
        var components = CountComponents(content, schema);
        var satterthwaite = gaussian
            ? ReadOutcome(content.Required("satterthwaite"), field => ReadSatterthwaite(file, field, p, components))
            : null;
        var singular = varying.Any(effects => effects.IsSingular);
        if (satterthwaite is not null && singular != (satterthwaite.Problem == SmallSampleProblem.Singular))
        {
            throw content.Required("satterthwaite").Invalid("the word 'singular' for a singular fit, and only for one");
        }

        SmallSampleOutcome<KenwardRogerSummary>? kenwardRoger = null;
        if (content.Optional("kenwardRoger") is { } adjustment)
        {
            if (method != MixedModelMethod.RestrictedMaximumLikelihood)
            {
                throw adjustment.Invalid("no adjustment, because the fit is not REML");
            }

            kenwardRoger = ReadOutcome(adjustment, field => ReadKenwardRoger(file, field, p, components));
            var refused = kenwardRoger.Problem == SmallSampleProblem.Singular;
            if (version < 3 && singular != refused)
            {
                throw adjustment.Invalid("the word 'singular' for a singular fit, and only for one");
            }

            // A singular fit from an older file still has no adjustment when it is saved again.
            if (refused && !singular)
            {
                throw adjustment.Invalid("the word 'singular' only for a singular fit");
            }
        }

        if (!gaussian && content.Optional("satterthwaite") is { } unexpected)
        {
            throw unexpected.Invalid("no small-sample tests, because the fit is not Gaussian");
        }

        var estimates = new MixedEstimates(summary.Schema.BindCoefficients(coefficients.Span), covariance, factor, dispersion,
            content.Required("logLikelihood").FiniteNumber(), varying,
            SavedRegression.ReadWord(content.Required("factorization"), s_factorizations, item => item.Name).Factorization, formula);
        return new MixedModelFit(summary, schema, method, order, gradient, estimates, satterthwaite, kenwardRoger);
    }

    private static void WriteOutcome<T>(Utf8JsonWriter json, string name, SmallSampleOutcome<T> outcome, Action<T> write)
        where T : class
    {
        json.WriteStartObject(name);
        if (outcome.Summary is { } summary)
        {
            write(summary);
        }
        else
        {
            json.WriteString("unavailable", s_problems.Single(item => item.Problem == outcome.Problem).Name);
        }

        json.WriteEndObject();
    }

    private static SmallSampleOutcome<T> ReadOutcome<T>(SavedField field, Func<SavedField, T> read) where T : class
    {
        if (field.Optional("unavailable") is not { } word)
        {
            return new SmallSampleOutcome<T>(read(field));
        }

        field.CheckObject("unavailable");
        return new SmallSampleOutcome<T>(SavedRegression.ReadWord(word, s_problems, item => item.Name).Problem);
    }

    private static ImmutableArray<FittedGroupEffects> ReadVarying(SavedFile file, SavedField field, ModelSchema schema,
        int version)
    {
        if (field.Count() != schema.Varying.Count)
        {
            throw SavedFileError.Load(SavedFileError.DimensionMismatch,
                $"The schema has another number of varying blocks than {field.Path}.");
        }

        var position = 0;
        return ImmutableCollectionsMarshal.AsImmutableArray(field.Items(item =>
        {
            item.CheckObject("singular", "covariance", "modes", "modeErrors");
            var block = schema.Varying[position++];
            var q = block.Design.ColumnCount;
            var covarianceField = item.Required("covariance");
            var covariance = ReadCovariance(file, covarianceField, q);
            if (block.Covariance == Covariance.Diagonal && !IsDiagonal(covariance.Span, q))
            {
                throw covarianceField.Invalid("no covariance between the columns of a diagonal block");
            }

            return new FittedGroupEffects(block, covariance,
                SavedRegression.Finite(file, item.Required("modes"), block.Groups.Count, q),
                ReadErrors(file, item, version, block.Groups.Count, q), item.Required("singular").Boolean());
        }));
    }

    // A fit that came from an earlier version has no errors, even after a newer version saved it again.
    private static ReadOnlyMemory<double>? ReadErrors(SavedFile file, SavedField block, int version, int groups, int q)
    {
        if (block.Optional("modeErrors") is not { } field)
        {
            return null;
        }

        if (version < 5)
        {
            throw field.Invalid("no such field before version 5");
        }

        var errors = SavedRegression.Finite(file, field, groups, q);
        foreach (var error in errors.Span)
        {
            if (!(error >= 0))
            {
                throw field.Invalid("numbers that are not negative");
            }
        }

        return errors;
    }

    private static bool IsDiagonal(ReadOnlySpan<double> matrix, int n)
    {
        for (var i = 0; i < matrix.Length; i++)
        {
            if (matrix[i] != 0 && i / n != i % n)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Counts the variance parameters of all blocks. Wide blocks in a small file can describe very many.</summary>
    private static int CountComponents(SavedField content, ModelSchema schema)
    {
        var count = 0L;
        foreach (var block in schema.Varying)
        {
            long q = block.Design.ColumnCount;
            count += block.Covariance == Covariance.Diagonal ? q : q * (q + 1) / 2;
            if (count >= Array.MaxLength)
            {
                throw SavedFileError.Load(SavedFileError.LimitExceeded, $"The varying blocks at {content.Path} are too wide.");
            }
        }

        return (int)count;
    }

    private static SatterthwaiteSummary ReadSatterthwaite(SavedFile file, SavedField field, int p, int s)
    {
        field.CheckObject("root", "products", "scales", "information");
        var rootField = field.Required("root");
        var root = SavedRegression.Finite(file, rootField, p, p);
        for (var i = 0; i < p; i++)
        {
            if (!(root.Span[i * p + i] > 0) || root.Span.Slice(i * p, i).ContainsAnyExcept(0d))
            {
                throw rootField.Invalid("an upper triangular matrix with a positive diagonal");
            }
        }

        var scalesField = field.Required("scales");
        var scales = SavedRegression.Finite(file, scalesField, s + 1);
        foreach (var scale in scales.Span)
        {
            if (!(scale > 0))
            {
                throw scalesField.Invalid("positive numbers");
            }
        }

        var products = SavedRegression.Finite(file, field.Required("products"), s, p, p);
        var informationField = field.Required("information");
        var information = SavedRegression.Finite(file, informationField, s + 1, s + 1);
        FitFormat.CheckSymmetric(informationField, information.Span, s + 1);
        try
        {
            return new SatterthwaiteSummary(p, root, products, scales, information);
        }
        catch (NumericsArgumentException)
        {
            throw informationField.Invalid("a positive definite matrix");
        }
    }

    private static KenwardRogerSummary ReadKenwardRoger(SavedFile file, SavedField field, int p, int s)
    {
        field.CheckObject("covariance", "covarianceFactor", "derivatives", "weights");
        var weightsField = field.Required("weights");
        var weights = SavedRegression.Finite(file, weightsField, s + 1, s + 1);
        FitFormat.CheckSymmetric(weightsField, weights.Span, s + 1);
        if (!HasPositiveCorrelations(weights.Span, s + 1, smallest: 0, allowance: 0))
        {
            throw weightsField.Invalid("a positive definite matrix");
        }

        var (adjusted, factor) = ReadFactoredCovariance(file, field, p);
        return new KenwardRogerSummary(p, s, adjusted, factor, SavedRegression.Finite(file, field.Required("derivatives"), s, p, p),
            weights);
    }

    /// <summary>Reads a covariance of the coefficients and the factor that the tests use, and checks that they agree.</summary>
    private static (ReadOnlyMemory<double> Covariance, ReadOnlyMemory<double> Factor) ReadFactoredCovariance(SavedFile file,
        SavedField parent, int p)
    {
        var field = parent.Required("covariance");
        var covariance = SavedRegression.Finite(file, field, p, p);
        FitFormat.CheckSymmetric(field, covariance.Span, p);
        var factor = SavedRegression.Finite(file, parent.Required("covarianceFactor"), p, p);
        return RegressionFit.CovarianceMatchesFactor(covariance.Span, factor.ToArray(), new int[p]) ? (covariance, factor)
            : throw field.Invalid("the covariance that the saved factor gives");
    }

    /// <summary>Reads the finite covariance of a group.</summary>
    /// <remarks>
    /// A pair can exceed the product of its two standard errors only by rounding, and no combination of columns can have a
    /// negative variance except by rounding. Very small variances have lost digits, so they limit nothing.
    /// </remarks>
    private static ReadOnlyMemory<double> ReadCovariance(SavedFile file, SavedField field, int n)
    {
        var matrix = SavedRegression.Finite(file, field, n, n);
        var values = matrix.Span;
        FitFormat.CheckSymmetric(field, values, n);
        const double Smallest = 1e-290;
        for (var i = 0; i < n; i++)
        {
            var variance = values[i * n + i];
            if (!(variance >= 0))
            {
                throw field.Invalid("variances that are not negative");
            }

            for (var j = 0; j < i; j++)
            {
                var other = values[j * n + j];
                if (Math.Min(variance, other) >= Smallest &&
                    Math.Abs(values[i * n + j]) > Math.Sqrt(variance) * Math.Sqrt(other) * (1 + 1e-9))
                {
                    throw field.Invalid("no pair above the product of its standard errors");
                }
            }
        }

        // The pairs of one or two columns say everything.
        return n < 3 || HasPositiveCorrelations(values, n, Smallest, allowance: 1e-9 * n) ? matrix
            : throw field.Invalid("no combination of columns with a negative variance");
    }

    /// <summary>Checks that the correlations of a symmetric matrix, plus an allowance on the diagonal, are positive definite.</summary>
    /// <remarks>Correlations do not depend on units. A variance below the smallest one leaves out its row and column.</remarks>
    private static bool HasPositiveCorrelations(ReadOnlySpan<double> matrix, int n, double smallest, double allowance)
    {
        var errors = new double[n];
        for (var i = 0; i < n; i++)
        {
            var variance = matrix[i * n + i];
            if (variance >= 0 && variance < smallest)
            {
                continue;
            }

            if (!(variance > 0))
            {
                return false;
            }

            errors[i] = Math.Sqrt(variance);
        }

        var correlations = new double[matrix.Length];
        for (var i = 0; i < n; i++)
        {
            correlations[i * n + i] = 1 + allowance;
            for (var j = 0; j < i; j++)
            {
                if (errors[i] != 0 && errors[j] != 0)
                {
                    correlations[i * n + j] = correlations[j * n + i] = matrix[i * n + j] / errors[i] / errors[j];
                }
            }
        }

        // A covariance far above the product of its standard errors gives an infinite correlation.
        return TensorPrimitives.IsFiniteAll<double>(correlations)
            && CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(correlations, [n, n]), out _);
    }
}
