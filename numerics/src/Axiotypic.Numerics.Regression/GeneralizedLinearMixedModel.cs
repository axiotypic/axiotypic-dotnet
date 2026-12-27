// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Numerics.Regression;

/// <summary>Criterion for estimating the covariance of Gaussian group effects.</summary>
public enum MixedModelMethod
{
    /// <summary>Restricted maximum likelihood for Gaussian data, Laplace for counts.</summary>
    Automatic,
    /// <summary>Gaussian maximum likelihood with profiled residual variance.</summary>
    MaximumLikelihood,
    /// <summary>Gaussian restricted maximum likelihood (REML).</summary>
    RestrictedMaximumLikelihood,
    /// <summary>First-order Laplace approximation to the marginal count likelihood.</summary>
    Laplace,
}

/// <summary>Storage and elimination strategy for the penalized mixed-model systems.</summary>
public enum MixedModelFactorization
{
    /// <summary>Use sparse elimination when group coordinates outnumber population coefficients, otherwise the dense system.</summary>
    Automatic,
    /// <summary>Use the full symmetric positive definite system.</summary>
    Dense,
    /// <summary>Use minimum-degree elimination and a sparse Cholesky factor.</summary>
    Sparse,
}

/// <summary>Fits regression specifications with one or more independent Gaussian varying blocks.</summary>
public static class GeneralizedLinearMixedModel
{
    /// <summary>Estimates population coefficients, group covariance matrices and conditional group modes.</summary>
    /// <remarks>
    /// Uses a penalized system with an identity penalty on spherical group coordinates. The tolerance applies to the projected gradient of the negative
    /// log likelihood. Its coordinates are the group factors, scaled by the largest absolute value in each local predictor column and by
    /// their own size when that is very large or when a search stops too close to zero. For counts they include the coefficients of an
    /// orthonormal basis for the population design. A tolerance above 0.2 has the same effect as 0.2.
    /// Inspect singular fits separately.
    /// </remarks>
    public static FitResult<MixedModelFit> Fit(RegressionSpec spec, MixedModelMethod method = MixedModelMethod.Automatic,
        int maxIterations = 300, double tolerance = 1e-6,
        MixedModelFactorization factorization = MixedModelFactorization.Automatic) =>
        FitCore(spec, method, maxIterations, tolerance, factorization, null);

    /// <summary>Fits and records both the population solve and the outer optimization, including failures.</summary>
    public static RecordedFit<MixedModelFit> Fit(RegressionSpec spec, MixedFitOptions options)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(options);
        var record = new FitRecord(spec, mixed: options);
        return new(FitCore(spec, options.Method, options.MaxIterations, options.Tolerance, options.Factorization, record), record);
    }

    internal static MixedModelMethod ResolveMethod(bool gaussian, MixedModelMethod method)
    {
        if (method == MixedModelMethod.Automatic)
        {
            method = gaussian ? MixedModelMethod.RestrictedMaximumLikelihood : MixedModelMethod.Laplace;
        }

        if (gaussian ? method is not (MixedModelMethod.MaximumLikelihood or MixedModelMethod.RestrictedMaximumLikelihood)
            : method != MixedModelMethod.Laplace)
        {
            throw new ArgumentException("Choose ML or REML for Gaussian data and Laplace for counts.", nameof(method));
        }

        return method;
    }

    private static FitResult<MixedModelFit> FitCore(RegressionSpec spec, MixedModelMethod method, int maxIterations,
        double tolerance, MixedModelFactorization factorization, FitRecord? record)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxIterations);
        if (!Enum.IsDefined(factorization))
        {
            throw new ArgumentOutOfRangeException(nameof(factorization));
        }

        if (!double.IsFinite(tolerance) || tolerance <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance));
        }

        if (spec.Varying.Count == 0)
        {
            throw new ArgumentException("Supply at least one varying block.", nameof(spec));
        }

        var gaussian = spec.Response is GaussianResponse;
        method = ResolveMethod(gaussian, method);
        if (record is not null)
        {
            if (gaussian && record.Mixed?.Preliminary is not null)
            {
                throw new ArgumentException("A Gaussian population fit has no count settings.", nameof(spec));
            }

            record.Mixed?.Preliminary?.Validate();
            record.Method = method;
            record.EffectiveTolerance = Math.Min(tolerance, MixedModelSolver.MaxTolerance);
        }

        if (spec.Missing.Count != 0)
        {
            return new MissingData(spec.Missing);
        }

        // Retain the fixed solver's rank and separation checks and its starting values for count models.
        var fixedSpec = new RegressionSpec(spec.Design, spec.Response, spec.Link, spec.Offset);
        if (record is not null)
        {
            record.Preliminary = new FitRecord(spec, gaussian ? null : record.Mixed?.Preliminary ?? new CountFitOptions());
        }

        var initial = GeneralizedLinearModel.FitCore(fixedSpec, correct: true, record: record?.Preliminary);
        record?.Preliminary?.Complete(initial);
        return initial.Then(population => Fit(spec, population, method, maxIterations, tolerance, factorization, record));
    }

    /// <summary>Reads one saved mixed-effects fit to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>
    /// The new fit gives the same predictions and tests as the original. It has no training rows, so
    /// <see cref="MixedModelFit.Specification"/>, values for each row and the bootstrap throw
    /// <see cref="InvalidOperationException"/>. Transform new rows with <see cref="MixedModelFit.Schema"/> and
    /// <see cref="FittedGroupEffects.Schema"/>, and map their keys with <see cref="FittedGroupEffects.Groups"/>.
    /// </remarks>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown format or version, exceeds a limit, or
    /// holds a fixed-effect fit.</exception>
    public static MixedModelFit Load(Stream source, SavedFileLimits? limits = null) =>
        MixedFitFormat.Load(source, limits ?? SavedFileLimits.Default);

    private static FitResult<MixedModelFit> Fit(RegressionSpec spec, RegressionFit population, MixedModelMethod method,
        int maxIterations, double tolerance, MixedModelFactorization factorization, FitRecord? record)
    {
        foreach (var block in spec.Varying)
        {
            try
            {
                LeastSquares.Create(block.Design.AsTensorSpan());
            }
            catch (InvalidOperationException)
            {
                return new RankDeficient();
            }
        }

        if (population is GaussianFit linear && (!linear.HasResidualVariance || linear.IsExact))
        {
            return new NotConverged(0);
        }

        return new MixedModelSolver(spec, method, factorization).Fit(population.Coefficients, maxIterations, tolerance, record);
    }
}
