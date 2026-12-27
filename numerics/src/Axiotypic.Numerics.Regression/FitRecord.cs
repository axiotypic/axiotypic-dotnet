// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Modeling;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Numerics.Regression;

/// <summary>Controls for a full-rank binomial or Poisson fit.</summary>
public sealed record CountFitOptions
{
    internal const int DefaultIterations = 50;
    internal const double DefaultTolerance = 1e-9;

    /// <summary>Gets the maximum number of scoring iterations.</summary>
    [JsonRequired]
    public int MaxIterations { get; init; } = DefaultIterations;
    /// <summary>Gets the largest allowed full-step change of any fitted linear predictor.</summary>
    [JsonRequired]
    public double Tolerance { get; init; } = DefaultTolerance;
    /// <summary>Gets the optional additional full-rank check with <see cref="DesignRank.Find"/>.</summary>
    /// <remarks>Null uses only the solver's numerical rank test. Neither test drops columns.</remarks>
    [JsonRequired]
    public double? RankTolerance { get; init; }

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxIterations);
        if (Tolerance is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(Tolerance));
        }

        if (RankTolerance is not (null or (> 0 and < 1)))
        {
            throw new ArgumentOutOfRangeException(nameof(RankTolerance));
        }
    }
}

/// <summary>Controls for a mixed fit, including its preliminary population fit.</summary>
public sealed record MixedFitOptions
{
    /// <summary>Gets the requested likelihood criterion.</summary>
    [JsonRequired]
    public MixedModelMethod Method { get; init; }
    /// <summary>Gets the outer iteration budget, shared by restarts.</summary>
    [JsonRequired]
    public int MaxIterations { get; init; } = 300;
    /// <summary>Gets the requested projected gradient tolerance. The solver caps it at 0.2.</summary>
    [JsonRequired]
    public double Tolerance { get; init; } = 1e-6;
    /// <summary>Gets the requested elimination strategy.</summary>
    [JsonRequired]
    public MixedModelFactorization Factorization { get; init; }
    /// <summary>Gets the requested number of nodes per group for adaptive quadrature, from 1 through 256.</summary>
    [JsonRequired]
    public int QuadratureOrder { get; init; } = 25;
    /// <summary>Gets the preliminary count controls. Null requests defaults. Gaussian fits use least squares.</summary>
    [JsonRequired]
    public CountFitOptions? Preliminary { get; init; }
}

/// <summary>How a bootstrap chooses optimizer controls for each observed model.</summary>
public enum RefitPolicy
{
    /// <summary>Use library defaults, retaining the likelihood, quadrature order and factorization for mixed models.</summary>
    LibraryDefaults,
    /// <summary>Reuse each observed fit's controls. Requires a recorded fit.</summary>
    InheritObserved,
    /// <summary>Use the caller's replacement settings.</summary>
    Explicit,
}

/// <summary>The quantity tested against the effective tolerance.</summary>
public enum FitStoppingCriterion
{
    /// <summary>Direct least squares, with no iteration test.</summary>
    Direct,
    /// <summary>Maximum absolute change in a linear predictor on a full scoring step.</summary>
    PredictorChange,
    /// <summary>Infinity norm of the projected gradient in scaled coordinates.</summary>
    ProjectedGradient,
}

/// <summary>A fit or rejection and the controls that produced it.</summary>
public sealed class RecordedFit<TFit> where TFit : class
{
    internal RecordedFit(FitResult<TFit> result, FitRecord record)
    {
        Result = result;
        Record = record;
        record.Complete(result);
    }

    /// <summary>Gets the original result, including the detailed reason for a rejection.</summary>
    public FitResult<TFit> Result { get; }
    /// <summary>Gets the record even when there are no estimates.</summary>
    public FitRecord Record { get; }
    /// <inheritdoc cref="FitResult{TFit}.GetFitOrThrow"/>
    public TFit GetFitOrThrow() => Result.GetFitOrThrow();
}

/// <summary>Private optimizer settings and outcome for one fit, including any preliminary solve.</summary>
/// <remarks>Save separately from a fitted model. A record contains no training observations or coefficients.</remarks>
public sealed class FitRecord
{
    private static readonly SavedFormat s_format = new("axiotypic.fit-record", 1);

    [JsonConstructor]
    internal FitRecord() { }

    internal FitRecord(RegressionSpec spec, CountFitOptions? count = null, MixedFitOptions? mixed = null)
    {
        Link = spec.Link;
        Columns = [.. spec.FullColumnIndices];
        Count = count;
        Mixed = mixed;
        EffectiveTolerance = count?.Tolerance;
    }

    /// <summary>Gets the stopping test used by this solver.</summary>
    [JsonIgnore]
    public FitStoppingCriterion StoppingCriterion => Mixed is not null ? FitStoppingCriterion.ProjectedGradient
        : Count is not null ? FitStoppingCriterion.PredictorChange : FitStoppingCriterion.Direct;
    /// <summary>Gets the policy for a bootstrap refit, or null for an original fit.</summary>
    [JsonInclude, JsonRequired]
    public RefitPolicy? Policy { get; internal set; }
    /// <summary>Gets the link used by the likelihood.</summary>
    [JsonInclude, JsonRequired]
    public Link Link { get; internal set; }
    /// <summary>Gets the retained column indices in the original design, including nonterminal restrictions.</summary>
    [JsonInclude, JsonRequired]
    public ImmutableArray<int> Columns { get; internal set; }
    /// <summary>Gets the scoring controls for a fixed count fit, unchanged by the solver.</summary>
    [JsonInclude, JsonRequired]
    public CountFitOptions? Count { get; internal set; }
    /// <summary>Gets the requested outer controls for a mixed fit.</summary>
    [JsonInclude, JsonRequired]
    public MixedFitOptions? Mixed { get; internal set; }
    /// <summary>Gets the preliminary population fit if attempted, including its own failure reason.</summary>
    [JsonInclude, JsonRequired]
    public FitRecord? Preliminary { get; internal set; }
    /// <summary>Gets the resolved likelihood for a mixed fit.</summary>
    [JsonInclude, JsonRequired]
    public MixedModelMethod? Method { get; internal set; }
    /// <summary>Gets the node count for a mixed fit, one for Laplace and zero for Gaussian models.</summary>
    [JsonIgnore]
    public int? EffectiveQuadratureOrder => Method is { } method && Mixed is not null
        ? GeneralizedLinearMixedModel.ResolveOrder(method, Mixed.QuadratureOrder) : null;
    /// <summary>Gets the actual elimination strategy, or null if the mixed solver never started.</summary>
    [JsonInclude, JsonRequired]
    public MixedModelFactorization? Factorization { get; internal set; }
    /// <summary>Gets the predictor-change or projected gradient tolerance, or null for a direct solve.</summary>
    [JsonInclude, JsonRequired]
    public double? EffectiveTolerance { get; internal set; }
    /// <summary>Gets the number of scoring step halvings.</summary>
    [JsonInclude, JsonRequired]
    public int StepHalvings { get; internal set; }
    /// <summary>Gets the number of mixed searches that fell back to integrating gradients.</summary>
    [JsonInclude, JsonRequired]
    public int IntegratedSearches { get; internal set; }
    /// <summary>Gets the number of restarts after a change of scale.</summary>
    [JsonInclude, JsonRequired]
    public int Rescalings { get; internal set; }
    /// <summary>Gets the number of restarts inside a bound.</summary>
    [JsonInclude, JsonRequired]
    public int InteriorRestarts { get; internal set; }
    /// <summary>Gets the outcome, including a failure propagated from the preliminary fit.</summary>
    [JsonInclude, JsonRequired]
    public FitStatus Status { get; internal set; }
    /// <summary>Gets the iterations of this solve alone.</summary>
    [JsonInclude, JsonRequired]
    public int Iterations { get; internal set; }
    /// <summary>Gets the final projected gradient norm when available.</summary>
    [JsonInclude, JsonRequired, JsonNumberHandling(JsonNumberHandling.AllowNamedFloatingPointLiterals)]
    public double? ProjectedGradientNorm { get; internal set; }
    /// <summary>Gets whether the fitted group covariance is singular, if it was estimated.</summary>
    [JsonInclude, JsonRequired]
    public bool? IsSingular { get; internal set; }

    internal void Complete<TFit>(FitResult<TFit> result) where TFit : class
    {
        Status = result.Status;
        if (Preliminary is { Status: not FitStatus.Success })
        {
            return;
        }

        switch (result.Value)
        {
            case RegressionFit fit:
                Iterations = fit.Iterations;
                fit.Record = this;
                break;
            case MixedModelFit mixed:
                Iterations = mixed.Iterations;
                ProjectedGradientNorm = mixed.ProjectedGradientNorm;
                IsSingular = mixed.IsSingular;
                mixed.Record = this;
                break;
            case NotConverged stopped:
                Iterations = stopped.Iterations;
                ProjectedGradientNorm = stopped.ProjectedGradientNorm;
                break;
            case Separated separated:
                Iterations = separated.Iterations;
                break;
        }
    }

    /// <summary>Writes the private record, leaving the stream open.</summary>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        SavedFile.Write(destination, s_format, SavedTrainingData.None, writer =>
        {
            writer.WriteStartObject();
            s_format.Write(writer);
            writer.WritePropertyName("fit");
            JsonSerializer.Serialize(writer, this, FitRecordJson.Default.FitRecord);
            writer.WriteEndObject();
        }, [], limits ?? SavedFileLimits.Default);

    /// <summary>Reads one complete private record, leaving the stream open.</summary>
    /// <exception cref="FormatException">The file is damaged, unsupported or exceeds a limit.</exception>
    public static FitRecord Load(Stream source, SavedFileLimits? limits = null)
    {
        var content = SavedFile.Read(source, s_format, limits ?? SavedFileLimits.Default).Content;
        content.CheckObject("format", "version", "fit");
        try
        {
            var record = content.Required("fit").Value.Deserialize(FitRecordJson.Default.FitRecord);
            if (record is null || !record.IsValid())
            {
                throw new FormatException("Inconsistent fit record.");
            }

            return record;
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            throw new FormatException("Invalid fit record.", error);
        }
    }

    private bool IsValid()
    {
        Count?.Validate();
        Mixed?.Preliminary?.Validate();
        if (!Enum.IsDefined(Status) || (Policy is { } policy && !Enum.IsDefined(policy))
            || Link is not (Link.Log or Link.Logit or Link.Identity)
            || Columns.IsDefaultOrEmpty || Columns[0] < 0 || Iterations < 0 || StepHalvings < 0
            || IntegratedSearches < 0 || Rescalings < 0 || InteriorRestarts < 0)
        {
            return false;
        }

        for (var i = 1; i < Columns.Length; i++)
        {
            if (Columns[i] <= Columns[i - 1])
            {
                return false;
            }
        }

        if (Mixed is null)
        {
            return (Count is null) == (Link == Link.Identity) && EffectiveTolerance == Count?.Tolerance
                && Method is null && Factorization is null && Preliminary is null && IsSingular is null
                && Iterations <= (Count?.MaxIterations ?? 0) && ProjectedGradientNorm is null
                && IntegratedSearches == 0 && Rescalings == 0 && InteriorRestarts == 0;
        }

        var population = Link == Link.Identity ? null : Mixed.Preliminary ?? new CountFitOptions();
        return Count is null && (Link != Link.Identity || Mixed.Preliminary is null) && Enum.IsDefined(Mixed.Method)
            && Enum.IsDefined(Mixed.Factorization) && Mixed.QuadratureOrder is >= 1 and <= 256
            && Mixed.MaxIterations > 0 && Iterations <= Mixed.MaxIterations && Mixed.Tolerance > 0
            && double.IsFinite(Mixed.Tolerance) && EffectiveTolerance == Math.Min(Mixed.Tolerance, MixedModelSolver.MaxTolerance)
            && Method == GeneralizedLinearMixedModel.ResolveMethod(Link == Link.Identity, Mixed.Method)
            && Factorization is null or MixedModelFactorization.Dense or MixedModelFactorization.Sparse
            && (Factorization is null || Mixed.Factorization == MixedModelFactorization.Automatic
                || Factorization == Mixed.Factorization)
            && (Status == FitStatus.Success) == IsSingular.HasValue
            && (Status != FitStatus.Success || (Factorization.HasValue && ProjectedGradientNorm.HasValue))
            && (Preliminary is null ? Status == FitStatus.MissingData
                : Preliminary.Mixed is null && Preliminary.Link == Link && Preliminary.Count == population
                && Preliminary.IsValid() && Preliminary.Columns.SequenceEqual(Columns)
                && (Preliminary.Status == FitStatus.Success || Status == Preliminary.Status));
    }
}

[JsonSourceGenerationOptions(UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(FitRecord))]
internal sealed partial class FitRecordJson : JsonSerializerContext;
