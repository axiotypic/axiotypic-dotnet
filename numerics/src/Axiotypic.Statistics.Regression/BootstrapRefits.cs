// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The settings and outcome of each refit of one observed model in a bootstrap.</summary>
/// <remarks>
/// Replicate i describes the ith resample, regardless of worker completion order. Inspect a record's
/// <see cref="FitRecord.Status"/> for a rejected fit. A successful fit can still give an unusable
/// statistic, so also check the replicate in the bootstrap result.
/// </remarks>
public sealed class BootstrapRefits
{
    private readonly FitRecord?[] _replicates;
    private readonly FitRecord?[] _jackknife;

    private BootstrapRefits(RefitPolicy policy, int replicates, int jackknife)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(replicates);
        Policy = policy;
        _replicates = new FitRecord?[replicates];
        _jackknife = new FitRecord?[jackknife];
        // The bootstrap fills the arrays before it returns this object. Array.AsReadOnly would expose them via SyncRoot.
        Replicates = ImmutableCollectionsMarshal.AsImmutableArray(_replicates);
        Jackknife = ImmutableCollectionsMarshal.AsImmutableArray(_jackknife);
    }

    /// <summary>Gets the declared refit policy.</summary>
    public RefitPolicy Policy { get; }
    /// <summary>Gets the fixed-effect count controls, if applicable.</summary>
    public CountFitOptions? Count { get; private init; }
    /// <summary>Gets the mixed-model controls, if applicable.</summary>
    public MixedFitOptions? Mixed { get; private init; }
    /// <summary>Gets the columns retained from the full design.</summary>
    public ImmutableArray<int> Columns { get; private init; }
    /// <summary>Gets one entry per replicate. Null means simulation or arithmetic failed before a result.</summary>
    public IReadOnlyList<FitRecord?> Replicates { get; }
    /// <summary>Gets BCa delete-one outcomes in observation order, with the same null convention.</summary>
    public IReadOnlyList<FitRecord?> Jackknife { get; }
    /// <summary>Gets the preliminary refit when a mixed comparison subtracted large population means.</summary>
    public FitRecord? CenteredFit { get; private set; }

    internal static BootstrapRefits Resolve(RegressionFit fit, RefitPolicy policy, CountFitOptions? options,
        int replicates, int jackknife = 0)
    {
        ArgumentNullException.ThrowIfNull(fit);
        if (fit is GaussianFit && (options is not null || policy != RefitPolicy.LibraryDefaults))
        {
            throw new ArgumentException("A direct least-squares solve uses library defaults.", nameof(policy));
        }

        var count = fit is CountFit ? Resolve(policy, options, fit.Record?.Count, new CountFitOptions()) : null;
        count?.Validate();
        var columns = fit.Specification.FullColumnIndices;
        return new(policy, replicates, jackknife) { Count = count, Columns = [.. columns] };
    }

    internal static BootstrapRefits Resolve(MixedModelFit fit, RefitPolicy policy, MixedFitOptions? options, int replicates)
    {
        ArgumentNullException.ThrowIfNull(fit);
        var defaults = new MixedFitOptions
        {
            Method = fit.Method,
            Factorization = fit.Factorization,
            QuadratureOrder = Math.Max(1, fit.QuadratureOrder),
        };
        var mixed = Resolve(policy, options, fit.Record?.Mixed, defaults);
        var gaussian = fit.Specification.Response is GaussianResponse;
        if (GeneralizedLinearMixedModel.ResolveMethod(gaussian, mixed.Method) != fit.Method
            || !Enum.IsDefined(mixed.CovarianceMethod) || (gaussian && mixed.CovarianceMethod == MixedCovarianceMethod.Curvature)
            || mixed.QuadratureOrder is < 1 or > 256
            || GeneralizedLinearMixedModel.ResolveOrder(fit.Method, mixed.QuadratureOrder) != fit.QuadratureOrder
            || (gaussian && mixed.Preliminary is not null) || !Enum.IsDefined(mixed.Factorization)
            || mixed.MaxIterations <= 0 || !double.IsFinite(mixed.Tolerance) || mixed.Tolerance <= 0)
        {
            throw new ArgumentException("Supply valid refit controls for the observed likelihood.", nameof(options));
        }

        mixed.Preliminary?.Validate();
        return new(policy, replicates, 0) { Mixed = mixed, Columns = [.. fit.Specification.FullColumnIndices] };
    }

    private static T Resolve<T>(RefitPolicy policy, T? options, T? observed, T defaults) where T : class =>
        (policy, options) switch
        {
            (RefitPolicy.LibraryDefaults, null) => defaults,
            (RefitPolicy.InheritObserved, null) => observed
                ?? throw new InvalidOperationException("The observed fit has no recorded optimizer settings."),
            (RefitPolicy.Explicit, not null) => options,
            _ => throw new ArgumentException("Supply replacement controls only for explicit refits.", nameof(options)),
        };

    internal static FitResult<RegressionFit> Fit(RegressionSpec spec, bool correct, bool restore,
        BootstrapRefits? capture, int index, FitCancellation cancellation, bool deleteOne = false, bool checkColumns = true)
    {
        cancellation.Check();
        var record = capture is null ? null : new FitRecord(spec, capture.Count) { Policy = capture.Policy };
        var result = GeneralizedLinearModel.FitCore(spec, correct, restore, checkColumns: checkColumns, record: record,
            cancellation: cancellation);
        cancellation.Check();
        if (capture is not null)
        {
            record!.Complete(result);
            (deleteOne ? capture._jackknife : capture._replicates)[index] = record;
        }

        return result;
    }

    internal FitResult<MixedModelFit> FitMixed(RegressionSpec spec, int? index, CancellationToken cancellationToken)
    {
        // The bootstrap compares likelihoods, so leave out the second derivatives.
        var result = GeneralizedLinearMixedModel.Fit(spec, Mixed!, MixedCovarianceMethod.KnownVariances, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        result.Record.Policy = Policy;
        if (result.Record.Preliminary is { } population)
        {
            population.Policy = Policy;
        }

        if (index is int i)
        {
            _replicates[i] = result.Record;
        }
        else
        {
            CenteredFit = result.Record;
        }

        return result.Result;
    }
}
