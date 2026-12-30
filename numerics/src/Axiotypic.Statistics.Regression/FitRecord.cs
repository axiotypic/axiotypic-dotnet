// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The solver settings and outcome of one fit, including any preliminary fit.</summary>
/// <remarks>
/// <para>
/// Pass options to request a record. Check <see cref="Status"/> before using the estimates. For an
/// iterative method, compare <see cref="Iterations"/> with the requested limit and check which
/// quantity <see cref="StoppingCriterion"/> uses. The record is available even if the solver failed.
/// </para>
/// Save separately from a fitted model. A record contains no training observations or coefficients.</remarks>
/// <example>
/// <code language="csharp">
/// using Axiotypic.DataFrames;
/// using Axiotypic.Statistics.Modeling;
/// using Axiotypic.Statistics.Regression;
/// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
///
/// var counts = Series.Create([1, 3, 2], name: "counts");
/// var spec = Poisson(counts).On(Intercept);
/// var run = GeneralizedLinearModel.FitPoisson(spec, new CountFitOptions { MaxIterations = 80 });
/// using var stream = new System.IO.MemoryStream();
/// run.Record.Save(stream);
/// stream.Position = 0;
/// var record = FitRecord.Load(stream);
/// bool fitted = record.Status == FitStatus.Success; // true
/// </code>
/// </example>
public sealed class FitRecord
{
    private static readonly SavedFormat s_format = new("axiotypic.fit-record", 2);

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
    /// <summary>Gets the number of scoring step halvings, or zero unless this is a fixed count fit.</summary>
    [JsonInclude, JsonRequired]
    public int StepHalvings { get; internal set; }
    /// <summary>Gets the number of mixed searches that fell back to integrating gradients.</summary>
    [JsonInclude, JsonRequired]
    public int IntegratedSearches { get; internal set; }
    /// <summary>Gets the number of restarts after a change of scale.</summary>
    [JsonInclude, JsonRequired]
    public int Rescalings { get; internal set; }
    /// <summary>Gets the number of restarts from a singular or nearly singular group covariance that was not at a maximum.</summary>
    [JsonInclude, JsonRequired]
    public int InteriorRestarts { get; internal set; }
    /// <summary>Gets the outcome, including a failure propagated from the preliminary fit.</summary>
    [JsonInclude, JsonRequired]
    public FitStatus Status { get; internal set; }
    /// <summary>Gets the iterations of this solve alone. A restart from a singular covariance counts as one.</summary>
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
    /// <remarks>The file omits <see cref="MixedFitOptions.UseSeveralStarts"/>. A loaded record uses its default, false.</remarks>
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
    /// <exception cref="FormatException">The file is damaged, unsupported, inconsistent or exceeds a limit.</exception>
    public static FitRecord Load(Stream source, SavedFileLimits? limits = null)
    {
        var file = SavedFile.Read(source, s_format, limits ?? SavedFileLimits.Default);
        if (file.TrainingData != SavedTrainingData.None)
        {
            throw SavedFileError.Load(SavedFileError.InvalidValue, "A fit record holds no training data.");
        }

        var content = file.Content;
        content.CheckObject("format", "version", "fit");
        var version = s_format.Check(content);
        try
        {
            var fit = content.Required("fit").Value;
            var record = fit.Deserialize(FitRecordJson.Default.FitRecord);
            // JsonIgnore also makes the reader skip these names, even when they contradict the solver settings.
            if (record is null || HasDerivedFields(fit) ||
                (record.Preliminary is not null && HasDerivedFields(fit.GetProperty(nameof(Preliminary)))))
            {
                throw new FormatException("A fit record must give the solver settings without their derived values.");
            }

            if (record.Mixed is { } mixed)
            {
                // The deserializer skips the name of a property that the writer leaves out, whatever its value.
                if (fit.GetProperty(nameof(Mixed)).TryGetProperty(nameof(MixedFitOptions.UseSeveralStarts), out _))
                {
                    throw new FormatException("A fit record does not store the choice of several starting points.");
                }

                // Version 1 has no field for the formula, because there was only one.
                if (fit.GetProperty(nameof(Mixed)).TryGetProperty(nameof(MixedFitOptions.CovarianceMethod), out _) != (version > 1))
                {
                    throw new FormatException("The version of a fit record decides whether it names a covariance method.");
                }

                record.Mixed = version > 1 ? mixed : mixed with { CovarianceMethod = MixedCovarianceMethod.KnownVariances };
            }

            if (!record.IsValid())
            {
                throw new FormatException("Inconsistent fit record.");
            }

            return record;
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            throw new FormatException("Invalid fit record.", error);
        }

        static bool HasDerivedFields(JsonElement fit) =>
            fit.TryGetProperty(nameof(StoppingCriterion), out _) || fit.TryGetProperty(nameof(EffectiveQuadratureOrder), out _);
    }

    private bool IsValid()
    {
        Count?.Validate();
        Mixed?.Preliminary?.Validate();
        if (!Enum.IsDefined(Status) || (Policy is { } policy && !Enum.IsDefined(policy))
            || Link is not (Link.Log or Link.Logit or Link.Identity)
            || Columns.IsDefaultOrEmpty || Columns[0] < 0 || Iterations < 0 || StepHalvings < 0
            || (Count is null && StepHalvings != 0)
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
            // A count fit can fail before scoring starts. Success requires at least one step.
            return (Count is null) == (Link == Link.Identity) && EffectiveTolerance == Count?.Tolerance
                && Method is null && Factorization is null && Preliminary is null && IsSingular is null
                && Iterations <= (Count?.MaxIterations ?? 0) && ProjectedGradientNorm is null
                && (Status != FitStatus.Success || Count is null || Iterations > 0)
                && IntegratedSearches == 0 && Rescalings == 0 && InteriorRestarts == 0;
        }

        var population = Link == Link.Identity ? null : Mixed.Preliminary ?? new CountFitOptions();
        return Count is null && (Link != Link.Identity || Mixed.Preliminary is null) && Enum.IsDefined(Mixed.Method)
            && Enum.IsDefined(Mixed.Factorization) && Mixed.QuadratureOrder is >= 1 and <= 256
            && Mixed.MaxIterations > 0 && Iterations <= Mixed.MaxIterations && Mixed.Tolerance > 0
            && double.IsFinite(Mixed.Tolerance) && EffectiveTolerance == Math.Min(Mixed.Tolerance, MixedModelSolver.MaxTolerance)
            && Method == GeneralizedLinearMixedModel.ResolveMethod(Link == Link.Identity, Mixed.Method)
            && Enum.IsDefined(Mixed.CovarianceMethod)
            && (Link != Link.Identity || Mixed.CovarianceMethod != MixedCovarianceMethod.Curvature)
            && Factorization is null or MixedModelFactorization.Dense or MixedModelFactorization.Sparse
            && (Factorization is null || Mixed.Factorization == MixedModelFactorization.Automatic
                || Factorization == Mixed.Factorization)
            && (Status == FitStatus.Success) == IsSingular.HasValue
            && (Status != FitStatus.Success ||
                (Factorization.HasValue && ProjectedGradientNorm >= 0 && ProjectedGradientNorm <= EffectiveTolerance))
            && (Preliminary is null ? Status == FitStatus.MissingData
                : Preliminary.Mixed is null && Preliminary.Link == Link && Preliminary.Count == population && Preliminary.Policy == Policy
                && Preliminary.IsValid() && Preliminary.Columns.SequenceEqual(Columns)
                && (Preliminary.Status == FitStatus.Success || Status == Preliminary.Status));
    }
}

[JsonSourceGenerationOptions(UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(FitRecord))]
internal sealed partial class FitRecordJson : JsonSerializerContext;
