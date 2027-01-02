// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Fits models with shared population coefficients and Gaussian deviations that vary by group.</summary>
/// <remarks>
/// A random intercept lets groups have different starting levels. A random slope lets the effect of a
/// predictor vary by group. Rows in one group share the same deviations, which can make those rows
/// correlated. A varying block specifies the grouping, the columns that vary and their covariance structure.
/// </remarks>
public static class GeneralizedLinearMixedModel
{
    // The largest offset, in residual standard deviations, that the solver subtracts from the response on its own. Up to this
    // limit, rounding moves the means by about 1e-10 of a standard deviation.
    private const double LargestOffset = 1 << 20;

    /// <summary>Estimates population coefficients, group covariance matrices and conditional group modes.</summary>
    /// <remarks>
    /// <para>
    /// The fit estimates both the average relationship across groups and how much the groups vary around it.
    /// A conditional mode is the most likely deviation for a group given the observations and the fitted
    /// model. Groups with little information generally have estimates closer to zero. The default method
    /// is restricted maximum likelihood for Gaussian data and a Laplace approximation for counts.
    /// </para>
    /// <para>
    /// The projected gradient measures how steeply the negative log likelihood changes in directions
    /// allowed by the constraints. A small value can occur at a boundary, for example when the estimated
    /// variance between groups is zero. Check <see cref="MixedModelFit.IsSingular"/> before choosing a test.
    /// The solver caps <paramref name="tolerance"/> at 0.2.
    /// </para>
    /// <para>
    /// The solver works with standardized group effects and penalizes the sum of their squares. It scales
    /// the covariance factors by the largest absolute entry in each local predictor column and by their own
    /// size when very large or when a search stops too close to zero. For unstructured covariance it uses
    /// orthonormal local columns. For counts the gradient also includes coefficients in an orthonormal
    /// basis for the population design.
    /// </para>
    /// <para>For a Gaussian response, see section 3 of
    /// <see href="https://doi.org/10.18637/jss.v067.i01">Bates, Mächler, Bolker and Walker (2015)</see>. For counts, see
    /// <see href="https://doi.org/10.18637/jss.v070.i05">Kristensen, Nielsen, Berg, Skaug and Bell (2016)</see> for the Laplace
    /// approximation and its gradient, and <see href="https://doi.org/10.48550/arXiv.2310.01589">Stringer (2024)</see> for
    /// adaptive quadrature.</para>
    /// <para>
    /// If an offset of a Gaussian model is more than about a million times the residual standard deviation, the solver subtracts
    /// the offsets together with the means of the same model without groups. <see cref="MixedModelFit.FittedValues"/> and
    /// <see cref="MixedModelFit.Residuals"/> then keep the digits that a difference from the offset alone would lose. The solver
    /// may need a first search to find that standard deviation. The iterations of both searches count.
    /// </para>
    /// <para>The covariance of the coefficients of counts comes from the second derivatives of the log likelihood. Pass a
    /// <see cref="MixedFitOptions"/> to choose <see cref="MixedCovarianceMethod.KnownVariances"/> instead.</para>
    /// </remarks>
    /// <param name="spec">The response, the population design and the varying blocks.</param>
    /// <param name="method">The criterion to optimize.</param>
    /// <param name="maxIterations">The most iterations to use in one attempt, over all its searches. A Gaussian fit can make
    /// several attempts. The default is 1,000.</param>
    /// <param name="tolerance">The largest projected gradient at convergence.</param>
    /// <param name="factorization">How to store and factor the penalized system.</param>
    /// <param name="quadratureOrder">The number of nodes for each group, from 1 through 256. Only
    /// <see cref="MixedModelMethod.AdaptiveQuadrature"/> uses it. With one node, it is the Laplace approximation.</param>
    /// <returns>A mixed fit or a failure, including a possible failure of the preliminary population fit.</returns>
    /// <exception cref="ArgumentException">There is no varying block, a block has fewer than two observed groups,
    /// or a Gaussian random intercept has only one row per group. The method may also be incompatible with
    /// the response or design, or a binomial row may have no trials.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The iteration limit is below one, the tolerance is not
    /// positive and finite, the factorization is unknown, or the quadrature order is outside 1 through 256.</exception>
    /// <example>
    /// The first school has a sample mean of 1. Sharing information across the four schools pulls its
    /// fitted mean partway toward the overall mean of 4.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    /// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
    ///
    /// var score = Series.Create([0d, 1, 2, 2, 3, 4, 4, 5, 6, 6, 7, 8], name: "score");
    /// var school = Series.Create([1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4], name: "school",
    ///     categories: new CategorySet&lt;int&gt;([1, 2, 3, 4]));
    /// var spec = Gaussian(score).On(Intercept + Varying(Intercept, school));
    /// var fit = GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow();
    /// double overall = fit.Coefficients[0];        // 4
    /// double conditional = fit.FittedValues[0];   // About 1.15 for the first school
    /// var test = fit.GetCoefficientTest(0);       // About 3 degrees of freedom for four schools
    /// </code>
    /// </example>
#pragma warning disable RS0026 // The other overload with optional settings needs a token, so a call is never ambiguous.
    public static FitResult<MixedModelFit> Fit(RegressionSpec spec, MixedModelMethod method = MixedModelMethod.Automatic,
        int maxIterations = MixedFitOptions.DefaultIterations, double tolerance = 1e-6,
        MixedModelFactorization factorization = MixedModelFactorization.Automatic, int quadratureOrder = 25) =>
        FitCore(spec, method, maxIterations, tolerance, factorization, quadratureOrder, null, default);
#pragma warning restore RS0026

    /// <inheritdoc cref="Fit(RegressionSpec,MixedModelMethod,int,double,MixedModelFactorization,int)"/>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    // Prefer the original overload when the caller passes the default literal for the method.
    [OverloadResolutionPriority(-1)]
#pragma warning disable RS0026 // A call must supply the token to select this set of optional settings.
    public static FitResult<MixedModelFit> Fit(RegressionSpec spec, CancellationToken cancellationToken,
        MixedModelMethod method = MixedModelMethod.Automatic, int maxIterations = MixedFitOptions.DefaultIterations,
        double tolerance = 1e-6, MixedModelFactorization factorization = MixedModelFactorization.Automatic, int quadratureOrder = 25) =>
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
        ArgumentNullException.ThrowIfNull(options);
        return Fit(spec, options, options.CovarianceMethod, cancellationToken);
    }

    // A refit for its likelihood can leave out the second derivatives. The record keeps the options of the caller.
    internal static RecordedFit<MixedModelFit> Fit(RegressionSpec spec, MixedFitOptions options,
        MixedCovarianceMethod covarianceMethod, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(spec);
        cancellationToken.ThrowIfCancellationRequested();
        var record = new FitRecord(spec, mixed: options);
        return new(FitCore(spec, options.Method, options.MaxIterations, options.Tolerance, options.Factorization,
            options.QuadratureOrder, record, new(cancellationToken), covarianceMethod, options.UseSeveralStarts), record);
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

    internal static MixedCovarianceMethod ResolveCovariance(bool gaussian, MixedCovarianceMethod covarianceMethod)
    {
        if (!Enum.IsDefined(covarianceMethod))
        {
            throw new ArgumentOutOfRangeException(nameof(covarianceMethod));
        }

        return (gaussian, covarianceMethod) switch
        {
            (true, MixedCovarianceMethod.Curvature) => throw new ArgumentException(
                "Only counts have a covariance from the curvature. Use Automatic for Gaussian data.", nameof(covarianceMethod)),
            (_, MixedCovarianceMethod.Automatic) => gaussian ? MixedCovarianceMethod.KnownVariances : MixedCovarianceMethod.Curvature,
            _ => covarianceMethod,
        };
    }

    internal static int ResolveOrder(MixedModelMethod method, int quadratureOrder) => method switch
    {
        MixedModelMethod.AdaptiveQuadrature => quadratureOrder,
        MixedModelMethod.Laplace => 1,
        _ => 0,
    };

    internal static FitResult<MixedModelFit> FitCore(RegressionSpec spec, MixedModelMethod method, int maxIterations,
        double tolerance, MixedModelFactorization factorization, int quadratureOrder, FitRecord? record,
        FitCancellation cancellation, MixedCovarianceMethod covarianceMethod = MixedCovarianceMethod.Automatic,
        bool useSeveralStarts = false)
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
        covarianceMethod = ResolveCovariance(gaussian, covarianceMethod);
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
            Fit(spec, population, method, order, maxIterations, tolerance, factorization, covarianceMethod, useSeveralStarts, record,
                cancellation));
        cancellation.Check();
        return result;
    }

    /// <summary>Reads one saved mixed-effects fit to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>
    /// The new fit retains the information needed for prediction. Kenward-Roger tests require a Gaussian
    /// restricted maximum likelihood fit saved with <c>includeKenwardRoger: true</c>. It has no training rows, so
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
        int order, int maxIterations, double tolerance, MixedModelFactorization factorization,
        MixedCovarianceMethod covarianceMethod, bool useSeveralStarts, FitRecord? record, FitCancellation cancellation)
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

        var shift = spec.Offset is { } offset ? GetLargest(offset.Values) : 0;
        if (population is not GaussianFit gaussian || shift == 0)
        {
            return Solve(null).Result;
        }

        var response = (GaussianResponse)spec.Response;
        if (IsLarge(gaussian.ResidualStandardDeviation))
        {
            return Solve(population.Coefficients).Result;
        }

        // The groups can explain most of the variation that a model without them leaves, so check again with what is left. A
        // smaller offset can also need large coefficients, for a predictor that is far from zero.
        var (usual, solver) = Solve(null);
        if (usual.Value is not MixedModelFit fit)
        {
            return usual;
        }

        var resolves = solver!.ResolvesResponse(fit.Coefficients.AsReadOnlySpan(), fit.Dispersion);
        if (resolves && !IsLarge(Math.Sqrt(fit.Dispersion)))
        {
            return usual;
        }

        // The other fit does not take the rounding of the offsets for noise. Keep the first one only if the residuals are the
        // rounding of the response, or if there is no other fit and the first one has enough digits.
        var precise = Solve(population.Coefficients, fit.Iterations).Result;
        var (keep, iterations) = precise.Value switch
        {
            MixedModelFit other => (IsRounding(Math.Sqrt(other.Dispersion)), other.Iterations),
            NotConverged stopped => (resolves || IsRounding(0), stopped.Iterations),
            _ => (false, 0),
        };
        if (!keep)
        {
            return precise;
        }

        fit.SetIterations(iterations);
        return usual;

        static double GetLargest(ReadOnlySpan<double> values) => Math.Abs(TensorPrimitives.MaxMagnitude(values));

        bool IsLarge(double noise) => shift > LargestOffset * noise && !IsRounding(noise);

        // Any offset is large next to residuals that are only the rounding of the response. An ordinary one is still harmless if
        // its rounding is small next to the finest detail of the response.
        bool IsRounding(double noise) => noise <= 8 * DoubleConstants.MachineEpsilon * GetLargest(response.Values) &&
            shift <= LargestOffset * GetFinestDifference(response.Values);

        // Both searches count towards the limit.
        (FitResult<MixedModelFit> Result, MixedModelSolver? Solver) Solve(CoefficientVector? start, int used = 0)
        {
            cancellation.Check();
            if (used >= maxIterations)
            {
                return (new NotConverged(used), null);
            }

            var solver = new MixedModelSolver(spec, method, order, factorization, cancellation, start);
            return (solver.Fit(population.Coefficients, maxIterations, tolerance, record,
                curvature: covarianceMethod == MixedCovarianceMethod.Curvature, used, useSeveralStarts), solver);
        }
    }

    // The smallest difference that is not zero between two responses, or between a response and zero.
    private static double GetFinestDifference(ReadOnlySpan<double> response)
    {
        double[] sorted = [0, .. response];
        Array.Sort(sorted);
        var finest = double.PositiveInfinity;
        for (var i = 1; i < sorted.Length; i++)
        {
            var difference = sorted[i] - sorted[i - 1];
            if (difference > 0)
            {
                finest = Math.Min(finest, difference);
            }
        }

        return finest;
    }
}
