// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Modeling;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Numerics.Regression;

/// <summary>Writes and reads a mixed-effects fit in version 2 of the <c>axiotypic.regression-fit</c> format.</summary>
/// <remarks>The field <c>method</c> marks a mixed fit. See <c>docs/saved-files.md</c> for the others.</remarks>
internal static class MixedFitFormat
{
    private static readonly (MixedModelMethod Method, string Name)[] s_methods =
    [
        (MixedModelMethod.MaximumLikelihood, "maximumLikelihood"),
        (MixedModelMethod.RestrictedMaximumLikelihood, "restrictedMaximumLikelihood"),
        (MixedModelMethod.Laplace, "laplace"),
    ];

    private static readonly (MixedModelFactorization Factorization, string Name)[] s_factorizations =
        [(MixedModelFactorization.Dense, "dense"), (MixedModelFactorization.Sparse, "sparse")];

    private static readonly (SmallSampleProblem Problem, string Name)[] s_problems =
    [
        (SmallSampleProblem.Singular, "singular"),
        (SmallSampleProblem.NotInterior, "notInterior"),
        (SmallSampleProblem.Indefinite, "indefinite"),
        (SmallSampleProblem.OutOfRange, "outOfRange"),
        (SmallSampleProblem.Unidentified, "unidentified"),
    ];

    private static readonly string[] s_fields =
        ["format", "version", "method", "family", "link", "offset", "observations", "iterations", "projectedGradientNorm",
            "factorization", "dispersion", "logLikelihood", "coefficients", "covariance", "varying", "satterthwaite",
            "kenwardRoger", "schema"];

    public static void Save(Stream destination, MixedModelFit fit, bool includeKenwardRoger, SavedFileLimits limits)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (includeKenwardRoger && fit.Method != MixedModelMethod.RestrictedMaximumLikelihood)
        {
            throw new ArgumentException("Only a Gaussian REML fit has a Kenward-Roger adjustment.", nameof(includeKenwardRoger));
        }

        var schema = fit.ModelSchema;
        SchemaFormat.Check(schema, limits);
        FitFormat.Write(destination, fit.TrainingData, limits, writer =>
        {
            var json = writer.Json;
            var p = fit.Rank;
            json.WriteString("method", s_methods.Single(item => item.Method == fit.Method).Name);
            FitFormat.WriteSummary(json, fit.Summary);
            SavedJson.WriteFiniteNumber(json, "projectedGradientNorm", fit.ProjectedGradientNorm);
            json.WriteString("factorization", s_factorizations.Single(item => item.Factorization == fit.Factorization).Name);
            SavedJson.WriteFiniteNumber(json, "dispersion", fit.Dispersion);
            SavedJson.WriteFiniteNumber(json, "logLikelihood", fit.LogLikelihood);
            writer.WriteArray<double>("coefficients", "coefficients", fit.Coefficients.AsReadOnlySpan().ToArray(), p);
            writer.WriteArray("covariance", "covariance", fit.CovarianceMemory, p, p);
            json.WriteStartArray("varying");
            for (var i = 0; i < fit.Varying.Count; i++)
            {
                var effects = fit.Varying[i];
                var q = effects.Schema.ColumnCount;
                var name = FormattableString.Invariant($"varying.{i}");
                json.WriteStartObject();
                json.WriteBoolean("singular", effects.IsSingular);
                writer.WriteArray("covariance", name + ".covariance", effects.CovarianceMemory, q, q);
                writer.WriteArray("modes", name + ".modes", effects.ModeMemory, effects.Groups.Count, q);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            if (fit.Satterthwaite is { } satterthwaite)
            {
                WriteOutcome(json, "satterthwaite", satterthwaite, summary =>
                {
                    var s = summary.Scales.Length - 1;
                    writer.WriteArray("root", "satterthwaite.root", summary.Root, p, p);
                    writer.WriteArray("products", "satterthwaite.products", summary.Products, s, p, p);
                    writer.WriteArray("scales", "satterthwaite.scales", summary.Scales, s + 1);
                    writer.WriteArray("information", "satterthwaite.information", summary.Information, s + 1, s + 1);
                });
            }

            if (includeKenwardRoger)
            {
                WriteOutcome(json, "kenwardRoger", fit.KenwardRogerOutcome, summary =>
                {
                    var s = summary.Components;
                    writer.WriteArray("covariance", "kenwardRoger.covariance", summary.Adjusted, p, p);
                    writer.WriteArray("derivatives", "kenwardRoger.derivatives", summary.Derivatives, s, p, p);
                    writer.WriteArray("weights", "kenwardRoger.weights", summary.Weights, s + 1, s + 1);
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
        var method = FitFormat.ReadWord(methodField, s_methods, item => item.Name).Method;
        var (summary, schema) = FitFormat.ReadSummary(content, limits);
        var gaussian = summary.Link == Link.Identity;
        if (gaussian == (method == MixedModelMethod.Laplace))
        {
            throw methodField.Invalid("a method for the family");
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

        var coefficients = FitFormat.Finite(file, content.Required("coefficients"), p);
        var covariance = ReadCovariance(file, content.Required("covariance"), p, dispersion);
        var varying = ReadVarying(file, content.Required("varying"), schema);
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

            kenwardRoger = ReadOutcome(adjustment, field => ReadKenwardRoger(file, field, covariance, p, components));
            if (singular != (kenwardRoger.Problem == SmallSampleProblem.Singular))
            {
                throw adjustment.Invalid("the word 'singular' for a singular fit, and only for one");
            }
        }

        if (!gaussian && content.Optional("satterthwaite") is { } unexpected)
        {
            throw unexpected.Invalid("no small-sample tests, because the fit is not Gaussian");
        }

        var estimates = new MixedEstimates(summary.Schema.BindCoefficients(coefficients.Span), covariance, dispersion,
            content.Required("logLikelihood").FiniteNumber(), varying,
            FitFormat.ReadWord(content.Required("factorization"), s_factorizations, item => item.Name).Factorization);
        return new MixedModelFit(summary, schema, method, gradient, estimates, satterthwaite, kenwardRoger);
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
        return new SmallSampleOutcome<T>(FitFormat.ReadWord(word, s_problems, item => item.Name).Problem);
    }

    private static FittedGroupEffects[] ReadVarying(SavedFile file, SavedField field, ModelSchema schema)
    {
        if (field.Count() != schema.Varying.Count)
        {
            throw SavedFileError.Load(SavedFileError.DimensionMismatch,
                $"The schema has another number of varying blocks than {field.Path}.");
        }

        var effects = new FittedGroupEffects[schema.Varying.Count];
        for (var i = 0; i < effects.Length; i++)
        {
            var item = field.At(i);
            item.CheckObject("singular", "covariance", "modes");
            var block = schema.Varying[i];
            var q = block.Design.ColumnCount;
            var covarianceField = item.Required("covariance");
            var covariance = ReadCovariance(file, covarianceField, q);
            if (block.Covariance == Covariance.Diagonal && !IsDiagonal(covariance.Span, q))
            {
                throw covarianceField.Invalid("no covariance between the columns of a diagonal block");
            }

            effects[i] = new FittedGroupEffects(block, covariance,
                FitFormat.Finite(file, item.Required("modes"), block.Groups.Count, q), item.Required("singular").Boolean());
        }

        return effects;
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
        var root = FitFormat.Finite(file, rootField, p, p);
        for (var i = 0; i < p; i++)
        {
            if (!(root.Span[i * p + i] > 0) || root.Span.Slice(i * p, i).ContainsAnyExcept(0d))
            {
                throw rootField.Invalid("an upper triangular matrix with a positive diagonal");
            }
        }

        var scalesField = field.Required("scales");
        var scales = FitFormat.Finite(file, scalesField, s + 1);
        foreach (var scale in scales.Span)
        {
            if (!(scale > 0))
            {
                throw scalesField.Invalid("positive numbers");
            }
        }

        var products = FitFormat.Finite(file, field.Required("products"), s, p, p);
        var informationField = field.Required("information");
        var information = FitFormat.Finite(file, informationField, s + 1, s + 1);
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

    private static KenwardRogerSummary ReadKenwardRoger(SavedFile file, SavedField field, ReadOnlyMemory<double> covariance,
        int p, int s)
    {
        field.CheckObject("covariance", "derivatives", "weights");
        var weightsField = field.Required("weights");
        var weights = FitFormat.Finite(file, weightsField, s + 1, s + 1);
        FitFormat.CheckSymmetric(weightsField, weights.Span, s + 1);
        var adjustedField = field.Required("covariance");
        var adjusted = FitFormat.Finite(file, adjustedField, p, p);
        FitFormat.CheckSymmetric(adjustedField, adjusted.Span, p);
        return new KenwardRogerSummary(p, s, adjusted, FitFormat.Finite(file, field.Required("derivatives"), s, p, p),
            covariance, weights);
    }

    /// <summary>Reads a finite covariance, given the factor that the solver applied to it last.</summary>
    /// <remarks>
    /// A pair can exceed the product of its two standard errors only by rounding. Very small variances have lost digits,
    /// so they do not limit a pair.
    /// </remarks>
    private static ReadOnlyMemory<double> ReadCovariance(SavedFile file, SavedField field, int n, double factor = 1)
    {
        var matrix = FitFormat.Finite(file, field, n, n);
        var values = matrix.Span;
        FitFormat.CheckSymmetric(field, values, n);
        var smallest = 1e-290 * Math.Max(factor, 1);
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
                if (Math.Min(variance, other) >= smallest &&
                    Math.Abs(values[i * n + j]) > Math.Sqrt(variance) * Math.Sqrt(other) * (1 + 1e-9))
                {
                    throw field.Invalid("no pair above the product of its standard errors");
                }
            }
        }

        return matrix;
    }
}
