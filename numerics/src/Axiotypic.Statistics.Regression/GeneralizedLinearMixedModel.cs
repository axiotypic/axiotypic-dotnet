// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Fits regression specifications with one or more independent Gaussian varying blocks.</summary>
public static class GeneralizedLinearMixedModel
{
    /// <summary>Estimates population coefficients, group covariance matrices and conditional group modes.</summary>
    /// <remarks>
    /// <para>Uses a penalized system with an identity penalty on spherical group coordinates. The tolerance applies to the projected gradient of the negative
    /// log likelihood. Its coordinates are the group factors, scaled by the largest absolute value in each local predictor column and by
    /// their own size when that is very large or when a search stops too close to zero. The factor of an unstructured covariance is for
    /// orthonormal local columns. For counts the coordinates include the coefficients of an orthonormal basis for the population design.
    /// A tolerance above 0.2 has the same effect as 0.2.
    /// Inspect singular fits separately.</para>
    /// <para>For a Gaussian response, see section 3 of
    /// <see href="https://doi.org/10.18637/jss.v067.i01">Bates, Mächler, Bolker and Walker (2015)</see>. For counts, see
    /// <see href="https://doi.org/10.18637/jss.v070.i05">Kristensen, Nielsen, Berg, Skaug and Bell (2016)</see> for the Laplace
    /// approximation and its gradient, and <see href="https://doi.org/10.48550/arXiv.2310.01589">Stringer (2024)</see> for
    /// adaptive quadrature.</para>
    /// </remarks>
    /// <param name="spec">The response, the population design and the varying blocks.</param>
    /// <param name="method">The criterion to optimize.</param>
    /// <param name="maxIterations">The most iterations to use, over all searches.</param>
    /// <param name="tolerance">The largest projected gradient at convergence.</param>
    /// <param name="factorization">How to store and factor the penalized system.</param>
    /// <param name="quadratureOrder">The number of nodes for each group, from 1 through 256. Only
    /// <see cref="MixedModelMethod.AdaptiveQuadrature"/> uses it. With one node, it is the Laplace approximation.</param>
    public static FitResult<MixedModelFit> Fit(RegressionSpec spec, MixedModelMethod method = MixedModelMethod.Automatic,
        int maxIterations = 300, double tolerance = 1e-6,
        MixedModelFactorization factorization = MixedModelFactorization.Automatic, int quadratureOrder = 25) =>
        FitCore(spec, method, maxIterations, tolerance, factorization, quadratureOrder, null, default);

    /// <inheritdoc cref="Fit(RegressionSpec,MixedModelMethod,int,double,MixedModelFactorization,int)"/>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    // Prefer the original overload when the caller passes the default literal for the method.
    [OverloadResolutionPriority(-1)]
#pragma warning disable RS0026 // A call must supply the token to select this set of optional settings.
    public static FitResult<MixedModelFit> Fit(RegressionSpec spec, CancellationToken cancellationToken,
        MixedModelMethod method = MixedModelMethod.Automatic, int maxIterations = 300, double tolerance = 1e-6,
        MixedModelFactorization factorization = MixedModelFactorization.Automatic, int quadratureOrder = 25) =>
        FitCore(spec, method, maxIterations, tolerance, factorization, quadratureOrder, null, new(cancellationToken));
#pragma warning restore RS0026

    /// <summary>Fits and records both the population solve and the outer optimization, including failures.</summary>
    public static RecordedFit<MixedModelFit> Fit(RegressionSpec spec, MixedFitOptions options) =>
        Fit(spec, options, CancellationToken.None);

    /// <inheritdoc cref="Fit(RegressionSpec,MixedFitOptions)"/>
    /// <exception cref="OperationCanceledException">The caller requested cancellation. No record is returned.</exception>
    public static RecordedFit<MixedModelFit> Fit(RegressionSpec spec, MixedFitOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        var record = new FitRecord(spec, mixed: options);
        return new(FitCore(spec, options.Method, options.MaxIterations, options.Tolerance, options.Factorization,
            options.QuadratureOrder, record, new(cancellationToken)), record);
    }

    internal static MixedModelMethod ResolveMethod(bool gaussian, MixedModelMethod method)
    {
        if (method == MixedModelMethod.Automatic)
        {
            method = gaussian ? MixedModelMethod.RestrictedMaximumLikelihood : MixedModelMethod.Laplace;
        }

        if (gaussian ? method is not (MixedModelMethod.MaximumLikelihood or MixedModelMethod.RestrictedMaximumLikelihood)
            : method is not (MixedModelMethod.Laplace or MixedModelMethod.AdaptiveQuadrature))
        {
            throw new ArgumentException("Choose ML or REML for Gaussian data, and Laplace or adaptive quadrature for counts.",
                nameof(method));
        }

        return method;
    }

    internal static int ResolveOrder(MixedModelMethod method, int quadratureOrder) => method switch
    {
        MixedModelMethod.AdaptiveQuadrature => quadratureOrder,
        MixedModelMethod.Laplace => 1,
        _ => 0,
    };

    internal static FitResult<MixedModelFit> FitCore(RegressionSpec spec, MixedModelMethod method, int maxIterations,
        double tolerance, MixedModelFactorization factorization, int quadratureOrder, FitRecord? record,
        FitCancellation cancellation)
    {
        ArgumentNullException.ThrowIfNull(spec);
        cancellation.Check();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxIterations);
        ArgumentOutOfRangeException.ThrowIfLessThan(quadratureOrder, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quadratureOrder, 256);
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

        if (method == MixedModelMethod.AdaptiveQuadrature && spec.Varying is not [{ Design.ColumnCount: 1 }])
        {
            throw new ArgumentException("Adaptive quadrature needs one varying block with one column. Use Laplace.", nameof(method));
        }

        var order = ResolveOrder(method, quadratureOrder);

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

        var initial = GeneralizedLinearModel.FitCore(fixedSpec, correct: true, record: record?.Preliminary,
            cancellation: cancellation);
        cancellation.Check();
        record?.Preliminary?.Complete(initial);
        var result = initial.Then(population =>
            Fit(spec, population, method, order, maxIterations, tolerance, factorization, record, cancellation));
        cancellation.Check();
        return result;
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
        int order, int maxIterations, double tolerance, MixedModelFactorization factorization, FitRecord? record,
        FitCancellation cancellation)
    {
        foreach (var block in spec.Varying)
        {
            cancellation.Check();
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

        cancellation.Check();
        var solver = new MixedModelSolver(spec, method, order, factorization, cancellation);
        return solver.Fit(population.Coefficients, maxIterations, tolerance, record);
    }
}
