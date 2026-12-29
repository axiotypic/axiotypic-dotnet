// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Regression;

/// <summary>Makes a predictor from a fit in memory or from a file.</summary>
internal static class PredictorExport
{
    public static RegressionPredictor Create(RegressionFit fit, PredictorOptions options)
    {
        var state = Describe(new ModelSchema(fit.Schema), fit.Summary, fit.HasTrainingRows ? fit.Specification : null, options);
        if (fit is CountFit { State: var count })
        {
            return new RegressionPredictor(state with
            {
                Coefficients = count.Coefficients,
                Covariance = options.IncludeCovariance ? new PredictorCovariance(count.Factor) : null,
            });
        }

        var gaussian = ((GaussianFit)fit).State;
        var hasVariance = gaussian.DegreesOfFreedom > 0;
        return new RegressionPredictor(state with
        {
            Coefficients = gaussian.Coefficients,
            Solver = gaussian.Slopes?.Predictor,
            ResidualScale = hasVariance ? gaussian.ResidualStandardDeviation : null,
            Covariance = hasVariance && options.IncludeCovariance
                ? new PredictorCovariance(gaussian.Slopes?.Factor, gaussian.DegreesOfFreedom, gaussian.ResidualNorm)
                : null,
        });
    }

    public static RegressionPredictor Create(MixedModelFit fit, PredictorOptions options) =>
        new(Describe(fit.ModelSchema, fit.Summary, fit.HasTrainingRows ? fit.Specification : null, options) with
        {
            Coefficients = fit.Coefficients.AsReadOnlySpan().ToArray(),
            Effects = [.. fit.Varying.Select(effects => effects.ModeMemory)],
            IsSingular = fit.IsSingular,
            ResidualScale = fit.Summary.Link == Link.Identity ? Math.Sqrt(fit.Dispersion) : null,
        });

    /// <summary>Gets everything except the estimates. A fit from a file has no specification.</summary>
    private static PredictorState Describe(ModelSchema schema, FitSummary summary, RegressionSpec? spec, PredictorOptions options)
    {
        if (options.ResponseName is { } response)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(response, nameof(options));
        }

        if (options.OffsetColumn is not null && summary.IsLogExposure is null)
        {
            throw new ArgumentException("The model has no offset, so it has no use for an offset column.", nameof(options));
        }

        if (options.TrialsColumn is not null && summary.Link != Link.Logit)
        {
            throw new ArgumentException("Only a binomial model has trials.", nameof(options));
        }

        var state = new PredictorState
        {
            Schema = schema,
            Link = summary.Link,
            Coefficients = default,
            ResponseName = options.ResponseName ?? KnownName(spec?.Response.Name),
            Offset = FindOffset(summary, spec, options),
            IsLogExposure = summary.IsLogExposure == true,
            Trials = options.TrialsColumn is { } trials ? Describe(options, trials, nameof(PredictorOptions.TrialsColumn))
                : spec?.Response is BinomialResponse { TrialsName: { } name, TrialsType: { } type }
                    ? new PredictorColumn(name, FindType(name, type, nameof(PredictorOptions.TrialsColumn)))
                : null,
            Label = options.Label is { IsEmpty: false } label ? label : null,
            LibraryVersion = RunEnvironment.Current.LibraryVersion,
        };
        foreach (var input in state.ListInputs())
        {
            // A design and a group accept more types than a frame does, so no frame could ever have such a column.
            if (!Series.TryGetDataType(input.ItemType, out _))
            {
                throw new NotSupportedException($"The input '{MessageText.Describe(input.Name)}' has the type {input.ItemType.Name}, " +
                    "which a data frame cannot hold. Fit the model with a column of another type.");
            }
        }

        return state.FindRepeatedName() is { } repeated
            ? throw new ArgumentException($"Duplicate input '{MessageText.Describe(repeated)}'.", nameof(options))
            : state;
    }

    private static PredictorColumn? FindOffset(FitSummary summary, RegressionSpec? spec, PredictorOptions options)
    {
        const string Option = nameof(PredictorOptions.OffsetColumn);
        if (options.OffsetColumn is { } column)
        {
            return Describe(options, column, Option);
        }

        return summary.IsLogExposure is not { } exposure ? null
            : spec?.Offset is { } offset && KnownName(offset.Name) is not null ? new PredictorColumn(offset.Name, FindType(offset.Name, offset.ItemType, Option))
            : throw new ArgumentException(
                $"The model has {(exposure ? "an exposure" : "an offset")}, but this fit does not know the name of its column. " +
                $"Give it in {nameof(PredictorOptions)}.{Option}.", nameof(options));
    }

    // A series can have a blank name, which a file does not accept.
    private static string? KnownName(string? name) => string.IsNullOrWhiteSpace(name) ? null : name;

    private static PredictorColumn Describe(PredictorOptions options, ColumnRef column, string option) =>
        SavedNumberType.Find(column.ItemType) is { } type
            ? new PredictorColumn(column.Name, type)
            : throw new ArgumentException($"{option} needs a numeric type, and not {column.ItemType.Name}.", nameof(options));

    // A fit accepts numbers of any type. A frame can have only some of them, and a file can name only those.
    private static SavedNumberType FindType(string name, Type type, string option) => SavedNumberType.Find(type) ??
        throw new NotSupportedException($"The input '{MessageText.Describe(name)}' has the type {type.Name}, which a predictor " +
            $"cannot read. Give a column of another type in {nameof(PredictorOptions)}.{option}.");
}
