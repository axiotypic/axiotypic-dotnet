// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.Intrinsics;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

// Derivatives are with respect to the linear predictor including its fixed offset.
internal readonly record struct CountRow(double Score, double RootWeight, double Deviance, double LogKernel)
{
    internal static CountRow Evaluate(Response response, int index, double eta)
    {
        if (response is PoissonResponse poisson)
        {
            var count = poisson.Counts[index];
            var mean = Math.Exp(eta);
            var loss = UnitDeviance(count, 1, mean, eta);
            return new(count - mean, Math.Sqrt(mean), 2 * loss, -loss);
        }

        var binomial = (BinomialResponse)response;
        var (p, q, logP, logQ) = Probabilities(eta);
        var n = binomial.Trials[index];
        var y = binomial.Successes[index];
        var failures = n - y;
        var deviance = UnitDeviance(y, n, p, logP) + UnitDeviance(failures, n, q, logQ);
        return new(y * q - failures * p, Math.Sqrt(n * p * q), 2 * deviance, y * logP + failures * logQ);
    }

    /// <summary>Gets the row for observations with this total weight. The score and the information are both proportional to it.</summary>
    internal CountRow Multiply(double weight) =>
        new(weight * Score, Math.Sqrt(weight) * RootWeight, weight * Deviance, weight * LogKernel);

    /// <summary>Gets how much rounding in the linear predictors can change the deviance of the rows.</summary>
    /// <remarks>
    /// To first order, an error of e in one linear predictor changes the deviance by −2e times its row score. With large counts
    /// this exceeds the rounding of the deviance itself.
    /// </remarks>
    internal static double GetDevianceRounding(ReadOnlySpan<CountRow> rows)
    {
        var scores = 0.0;
        foreach (ref readonly var row in rows)
        {
            scores += Math.Abs(row.Score);
        }

        return 1e-13 * scores;
    }

    // The score and the row log likelihood, less a constant. Only compare values of eta for the same row.
    internal static (double Score, double LogLikelihood) Compare(Response response, int index, double eta)
    {
        // Near the mean, a Poisson log kernel can be as large as y log(y). Above 1,024 counts or trials, compare
        // deviances to keep the small differences between quadrature nodes. Below that limit, the cheaper kernels
        // at the mean have magnitude below 10,000, so rounding there costs at most about 1e-12 per term.
        var size = response is PoissonResponse pCount ? pCount.Counts[index] : ((BinomialResponse)response).Trials[index];
        if (size > 1024)
        {
            var row = Evaluate(response, index, eta);
            return (row.Score, -0.5 * row.Deviance);
        }

        if (response is PoissonResponse poisson)
        {
            var count = poisson.Counts[index];
            var mean = Math.Exp(eta);
            return (count - mean, count * eta - mean);
        }

        var binomial = (BinomialResponse)response;
        var (p, q, logP, logQ) = Probabilities(eta);
        var y = binomial.Successes[index];
        var failures = binomial.Trials[index] - y;
        return (y * q - failures * p, y * logP + failures * logQ);
    }

    // Correct log(1 + tail) for rounding in the sum. See theorem 4 of Goldberg (1991),
    // https://docs.oracle.com/cd/E19957-01/806-3568/ncg_goldberg.html.
    internal static (double P, double Q, double LogP, double LogQ) Probabilities(double eta)
    {
        var tail = Math.Exp(-Math.Abs(eta));
        var sum = 1 + tail;
        var correction = sum == 1 ? tail : Math.Log(sum) * (tail / (sum - 1));
        return ((eta < 0 ? tail : 1) / sum, (eta < 0 ? 1 : tail) / sum, Math.Min(eta, 0) - correction,
            Math.Min(-eta, 0) - correction);
    }

    // The part of the row log likelihood that LogKernel leaves out, because it does not depend on the mean.
    internal static double LogConstant(Response response, int index) => response is PoissonResponse poisson
        ? poisson.SaturatedLogLikelihood(index) : ((BinomialResponse)response).LogCombinations(index);

    // Sum y log(y/mu) + mu - y for successes and failures. Use the series around
    // equality to resolve small deviances and log probabilities for underflowed tails.
    internal static double UnitDeviance(double y, double n, double probability, double logProbability)
    {
        var mean = n * probability;
        if (y == 0)
        {
            return mean;
        }

        var delta = mean - y;
        if (Math.Abs(delta) > 0.1 * y)
        {
            return y * (Math.Log(y / n) - logProbability) + delta;
        }

        var ratio = delta / y;
        var term = delta * ratio;
        var result = term / 2;
        for (var k = 3; k <= 20; k++)
        {
            term *= -ratio;
            result += term / k;
        }

        return result;
    }
}

internal enum FitTrial { Count, Objective, Mode }

// One fit, including its preliminary population solve, owns this state. Keep it out of the saved controls.
// Tests observe the start of a trial to request cancellation without racing a timer or another fit.
internal readonly struct FitCancellation(CancellationToken token, Action<FitTrial>? started = null)
{
    internal void Check() => token.ThrowIfCancellationRequested();

    internal void CheckRow(int row)
    {
        if ((row & 255) == 0)
        {
            Check();
        }
    }

    internal void Start(FitTrial trial)
    {
        Check();
        started?.Invoke(trial);
    }
}

internal sealed record CountSolution(int Iterations)
{
    internal required double[] Coefficients { get; init; }
    internal required double[] Factor { get; init; }
    internal required double[] Leverage { get; init; }
    internal required CountRow[] Rows { get; init; }

    // The linear predictor of each row without its offset.
    internal required double[] Predictors { get; init; }
    internal required double Deviance { get; init; }
    internal required double LogLikelihood { get; init; }

    // The solver works in a rotated basis. Reconstructing the same predictor from rounded coefficients
    // can lose many digits when two large terms cancel.
    internal double FittedMean(RegressionSpec spec, int row) => spec.InverseLink(Predictors[row] + spec.OffsetAt(row));
}

/// <summary>What each row counts for in <see cref="CountSolver"/>.</summary>
/// <param name="Values">The frequency times the precision of each row, up to a common factor.</param>
/// <param name="Frequencies">The frequency of each row, or an empty array if every frequency is one.</param>
/// <param name="HasEqualPrecisions">Whether the values are the frequencies times one number.</param>
internal sealed record RowWeights(double[] Values, double[] Frequencies, bool HasEqualPrecisions)
{
    internal double[] Roots { get; } = Array.ConvertAll(Values, Math.Sqrt);
    internal double[] FrequencyRoots { get; } = Array.ConvertAll(Frequencies, Math.Sqrt);
}

// Fisher scoring for canonical count models. See sections 2.1 and 2.2 of Nelder and Wedderburn (1972),
// Generalized Linear Models, https://doi.org/10.2307/2344614. For the least-squares problem of each step, see section 2.5
// of Green (1984), Iteratively Reweighted Least Squares for Maximum Likelihood Estimation, and Some Robust and Resistant
// Alternatives, https://doi.org/10.1111/j.2517-6161.1984.tb01288.x.
// A weight multiplies the score, information and deviance of its row, so whole weights give the sums of repeated rows.
// WeightedGlm also solves Gaussian models here, with FitGaussian. Without weights, those use LeastSquares.
// FitGeneral solves models with another link or variance law.
internal sealed partial class CountSolver
{
    private const int MinVectorColumns = 8;

    private readonly RegressionSpec _spec;
    private readonly FitCancellation _cancellation;
    private readonly RowWeights? _weights;
    // Null for the canonical models. FitGeneral sets it.
    private readonly GlmRows? _general;
    private readonly CountRow[] _rows;
    private readonly int _n;
    private readonly int _p;
    private readonly double[] _scale;
    private readonly double[] _design;
    private readonly double[] _weighted;
    private readonly double[] _working;
    private readonly double[] _tailScore;
    private readonly double[] _change;
    private readonly double[] _columns;
    private readonly double[] _eta;
    private readonly double[] _partial;
    private readonly double[] _rotation;

    private CountSolver(RegressionSpec spec, FitCancellation cancellation = default, RowWeights? weights = null,
        bool fitCounts = false, GlmRows? general = null)
    {
        _general = general;
        _cancellation = cancellation;
        _spec = spec;
        _weights = weights;
        _n = spec.Response.Count;
        _p = spec.Design.ColumnCount;
        _scale = new double[_p];
        _design = new double[checked(_n * _p)];
        _weighted = new double[_design.Length];
        _working = new double[_n];
        _rotation = new double[checked(_p * _p)];
        // Gaussian fits and repeated factorizations use the same design but never evaluate a count likelihood.
        _rows = fitCounts ? new CountRow[_n] : [];
        _tailScore = fitCounts ? new double[_p] : [];
        _change = fitCounts ? new double[_n] : [];
        _columns = fitCounts ? new double[_design.Length] : [];
        _eta = fitCounts ? new double[_n] : [];
        _partial = fitCounts ? new double[_n] : [];

        for (var j = 0; j < _p; j++)
        {
            cancellation.Check();
            for (var i = 0; i < _n; i++)
            {
                _scale[j] = Math.Max(_scale[j], Math.Abs(spec.Design[i, j]));
            }

            if (_scale[j] > 0)
            {
                // Dividing by a power of two is exact unless the result underflows.
                _scale[j] = Math.ScaleB(1.0, Math.ILogB(_scale[j]));
                for (var i = 0; i < _n; i++)
                {
                    _design[i * _p + j] = spec.Design[i, j] / _scale[j];
                }
            }
        }
    }

    // Null gives each row a weight of one.
    internal static FitResult<CountSolution> Fit(RegressionSpec spec, int maxIterations, double tolerance,
        FitRecord? record, FitCancellation cancellation, RowWeights? weights = null)
    {
        cancellation.Check();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxIterations);
        if (tolerance is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance));
        }

        record?.Count?.Validate();
        if (spec.Missing.Count != 0)
        {
            return new MissingData(spec.Missing);
        }

        // Such a row has no proportion, so it has no residual. It would also count as an observation.
        if (spec.Response is BinomialResponse counts && counts.Trials.IndexOf(0) is >= 0 and var row)
        {
            throw new ArgumentException($"Row {row} has no trials. Leave out such rows, for example with SelectRows.",
                nameof(spec));
        }

        if (spec.Design.ColumnCount > spec.Response.Count || (record?.Count?.RankTolerance is { } rankTolerance
            && DesignRank.FindWithRoots(spec.Design, rankTolerance, weights?.FrequencyRoots).Rank < spec.Design.ColumnCount))
        {
            return new RankDeficient();
        }

        cancellation.Check();
        var result = new CountSolver(spec, cancellation, weights, fitCounts: true).Run(maxIterations, tolerance, record);
        cancellation.Check();
        return result;
    }

    private FitResult<CountSolution> Run(int maxIterations, double tolerance, FitRecord? record)
    {
        var design = FactorDesign();
        if (design is null)
        {
            return new NotConverged(0);
        }

        if (design.Rank < _p)
        {
            return new RankDeficient();
        }

        // Work with coefficients of an orthonormal basis. Predictors far from zero or strongly
        // correlated would otherwise cancel in Xβ and hide the final decreases in deviance.
        Rotate(design);

        // A column-major copy lets each linear predictor accumulate in passes over the observations.
        for (var i = 0; i < _n; i++)
        {
            _cancellation.CheckRow(i);
            for (var j = 0; j < _p; j++)
            {
                _columns[j * _n + i] = _design[i * _p + j];
            }
        }

        var beta = Initial();
        if (beta is null)
        {
            return new NotConverged(0);
        }

        var next = new double[_p];
        var direction = new double[_p];
        var deviance = Evaluate(beta, update: true);
        for (var iteration = 1; iteration <= maxIterations; iteration++)
        {
            _cancellation.Check();
            if (!double.IsFinite(deviance) || !NewtonStep(direction))
            {
                return new NotConverged(iteration);
            }

            var largest = 0.0;
            Predict(direction, _change);
            for (var i = 0; i < _n; i++)
            {
                _cancellation.CheckRow(i);
                largest = Math.Max(largest, Math.Abs(_change[i]));
            }

            if (!double.IsFinite(largest))
            {
                return new NotConverged(iteration);
            }

            if (largest > 0 && Separates(direction))
            {
                return new Separated(iteration);
            }

            // Allow for rounding in the linear predictors too if the step is small. A weight changes by a factor of at
            // most exp(|d|) when its linear predictor changes by d, so a full step with no |d| above 1 cannot raise the
            // exact deviance. A larger step can, and a large score must not hide that.
            var allowance = 1e-13 * Math.Max(1, deviance);
            if (largest <= 1)
            {
                allowance += CountRow.GetDevianceRounding(_rows);
            }

            // Backtrack on the deviance. A shortened step cannot establish convergence.
            var step = 1.0;
            while (true)
            {
                _cancellation.Start(FitTrial.Count);
                for (var j = 0; j < _p; j++)
                {
                    next[j] = Math.FusedMultiplyAdd(step, direction[j], beta[j]);
                }

                var candidate = Evaluate(next, update: false);
                // A step within the tolerance can change the deviance by less than its rounding error.
                if (double.IsFinite(candidate) &&
                    (largest <= tolerance || candidate <= deviance + allowance))
                {
                    break;
                }

                if (record is not null)
                {
                    record.StepHalvings++;
                }

                step *= 0.5;
                if (step < 1e-12)
                {
                    return new NotConverged(iteration);
                }
            }

            (beta, next) = (next, beta);
            deviance = Evaluate(beta, update: true);
            if (step == 1 && largest <= tolerance)
            {
                return Finish(beta, iteration, deviance);
            }
        }

        return new NotConverged(maxIterations);
    }

    // A frequency repeats its row, and then the root of the frequency takes the place of the copies. So the rank, the basis and
    // the start are the same as with the copies.
    private SvdFactorization? FactorDesign()
    {
        if (_weights is null or { Frequencies.Length: 0 })
        {
            return TryFactor(_design);
        }

        SetWeighted(_weights.FrequencyRoots);
        return TryFactor(_weighted);
    }

    private void SetWeighted(double[] roots)
    {
        for (var i = 0; i < _n; i++)
        {
            PinnedPrimitives.Multiply(Row(i), roots[i], _weighted.AsSpan(i * _p, _p));
        }
    }

    // Factor the information on retained rows at the original fit's weights. Rescale the design
    // after deletion since the omitted row can be much larger than every remaining row.
    internal static FitResult<double[]> InformationFactor(RegressionSpec spec, double[] roots)
    {
        var solver = new CountSolver(spec);
        var design = solver.FactorDesign();
        if (design is null)
        {
            return new NotConverged(0);
        }

        if (design.Rank < solver._p)
        {
            return new RankDeficient();
        }

        solver.Rotate(design);
        solver.SetWeighted(roots);
        var weighted = solver.TryFactor(solver._weighted);
        if (weighted is null || weighted.Rank < solver._p)
        {
            return new NotConverged(0);
        }

        var factor = solver.UnscaledFactor(weighted);
        return TensorPrimitives.IsFiniteAll<double>(factor) ? factor : new NotConverged(0);
    }

    /// <summary>
    /// Repeats the last factorization of a fit, and gives each row of the design in the coordinates of the covariance
    /// factor. Their products with the scores of the rows add up to zero.
    /// </summary>
    /// <remarks>
    /// The weighted rows are orthonormal. These have no weight, because a weight can round to zero beside a score that
    /// does not.
    /// </remarks>
    internal static double[] GetUnweightedRows(RegressionSpec spec, ReadOnlySpan<CountRow> rows)
    {
        var solver = new CountSolver(spec);
        var (n, p) = (solver._n, solver._p);
        if (solver.TryFactor(solver._design) is { } design)
        {
            // Repeat the numbers of the fit exactly. If the weights are equal, rounding alone settles the axes, and other
            // axes than those of the covariance factor would give wrong errors.
            solver.Rotate(design);
            for (var i = 0; i < n; i++)
            {
                PinnedPrimitives.Multiply(solver.Row(i), rows[i].RootWeight, solver._weighted.AsSpan(i * p, p));
            }
        }
        else
        {
            throw NotRepeated();
        }

        var svd = solver.TryFactor(solver._weighted) ?? throw NotRepeated();

        // sqrt(W) D = U S Vᵀ, so the row d of the design has the coordinates d V S⁻¹.
        var vt = svd.CopyVT();
        var result = new double[solver._design.Length];
        for (var i = 0; i < n; i++)
        {
            for (var k = 0; k < p; k++)
            {
                result[i * p + k] =
                    PinnedPrimitives.Dot(solver.Row(i), vt.AsSpan(k * p, p)) / svd.SingularValues[k];
            }
        }

        return result;

        static InvalidOperationException NotRepeated() => new("The weighted design could not be factored again.");
    }

    // Replaces the design X = U S Vᵀ by XW, where W = V S⁻¹. This is U apart from rounding. The computed U spans the
    // columns of X only to rounding error times the condition of X, which can hide a separating direction or invent one.
    // XW spans them for any nonsingular W, so rounding in W does no harm, but the product itself must be accurate.
    private void Rotate(SvdFactorization design)
    {
        var vt = design.CopyVT();
        for (var j = 0; j < _p; j++)
        {
            for (var m = 0; m < _p; m++)
            {
                _rotation[j * _p + m] = vt[m * _p + j] / design.SingularValues[m];
            }
        }

        MultiplyRows(_design, _rotation, _p, _cancellation);
    }

    // Replaces each row x by xW. Large terms cancel, so carry the rounding error of each product and sum. See Ogita,
    // Rump and Oishi (2005), Accurate Sum and Dot Product, https://doi.org/10.1137/030601818.
    internal static void MultiplyRows(Span<double> rows, ReadOnlySpan<double> rotation, int count,
        FitCancellation cancellation = default)
    {
        var sums = new double[count];
        var errors = new double[count];
        for (var start = 0; start < rows.Length; start += count)
        {
            cancellation.Check();
            var row = rows.Slice(start, count);
            Array.Clear(sums);
            Array.Clear(errors);
            for (var j = 0; j < count; j++)
            {
                // A row of a design with categories is mostly zeros. W is finite, so they change no sum and no error.
                if (row[j] != 0)
                {
                    AddProducts(row[j], rotation.Slice(j * count, count), sums, errors);
                }
            }

            PinnedPrimitives.Add(sums, errors, row);
        }
    }

    // Adds x times each weight to its sum, and the rounding errors of the product and the sum to its error.
    private static void AddProducts(double x, ReadOnlySpan<double> weights, Span<double> sums, Span<double> errors)
    {
        var m = 0;
        // With fewer coefficients, the calls can take longer than the vectors save.
        if (CompensatedLanes.IsHardwareAccelerated && weights.Length >= MinVectorColumns)
        {
            if (Vector512.IsHardwareAccelerated)
            {
                m = AddProducts<Vector512<double>, Lanes512>(x, weights, sums, errors, m);
            }

            m = Vector256.IsHardwareAccelerated
                ? AddProducts<Vector256<double>, Lanes256>(x, weights, sums, errors, m)
                : AddProducts<Vector128<double>, Lanes128>(x, weights, sums, errors, m);
        }

        for (; m < weights.Length; m++)
        {
            var product = x * weights[m];
            var sum = sums[m];
            var next = sum + product;
            var added = next - sum;
            errors[m] += Math.FusedMultiplyAdd(x, weights[m], -product) + (sum - (next - added)) + (product - added);
            sums[m] = next;
        }
    }

    // Takes whole vectors from index m through the steps of the scalar loop, in the same order, so the bits do not depend
    // on the vector width. Returns the first index that is left.
    private static int AddProducts<TVector, TLanes>(double x, ReadOnlySpan<double> weights, Span<double> sums,
        Span<double> errors, int m)
        where TVector : struct where TLanes : IDoubleLanes<TVector>
    {
        var factor = TLanes.Create(x);
        for (; m <= weights.Length - TLanes.Count; m += TLanes.Count)
        {
            var weight = TLanes.Load(weights.Slice(m, TLanes.Count));
            var sum = TLanes.Load(sums.Slice(m, TLanes.Count));
            var product = TLanes.Multiply(factor, weight);
            var next = TLanes.Add(sum, product);
            var added = TLanes.Subtract(next, sum);
            var error = TLanes.FusedMultiplyAdd(factor, weight, TLanes.Negate(product));
            error = TLanes.Add(error, TLanes.Subtract(sum, TLanes.Subtract(next, added)));
            error = TLanes.Add(error, TLanes.Subtract(product, added));
            TLanes.Store(TLanes.Add(TLanes.Load(errors.Slice(m, TLanes.Count)), error), errors.Slice(m, TLanes.Count));
            TLanes.Store(next, sums.Slice(m, TLanes.Count));
        }

        return m;
    }

    private double WeightAt(int row) => _weights is null ? 1 : _weights.Values[row];

    // Null if rounding hides the rows with tiny weights.
    private double[]? Initial()
    {
        if (_spec.Response is PoissonResponse events)
        {
            if (_spec.Design.Schema.Terms[0].Kind != TermKind.Intercept)
            {
                var empirical = new double[_n];
                for (var i = 0; i < _n; i++)
                {
                    empirical[i] = Math.Log(events.Counts[i] + 0.5) - _spec.OffsetAt(i);
                }

                return Project(empirical);
            }

            // Start at the constant-rate fit. Sum exposures relative to the
            // largest log offset to handle rates on very different scales.
            var largest = _spec.Offset is null ? 0 : TensorPrimitives.Max(_spec.Offset.Values);
            var exposure = 0.0;
            var total = 0.0;
            for (var i = 0; i < _n; i++)
            {
                exposure += WeightAt(i) * Math.Exp(_spec.OffsetAt(i) - largest);
                total += WeightAt(i) * events.Counts[i];
            }

            var constant = new double[_n];
            Array.Fill(constant, Math.Log((total > 0 ? total : 0.5) / exposure) - largest);
            return Project(constant);
        }

        // A finite empirical logit for every row, including zeros and all-success rows.
        var counts = (BinomialResponse)_spec.Response;
        var initial = new double[_n];
        for (var i = 0; i < _n; i++)
        {
            var y = counts.Successes[i];
            initial[i] = Math.Log((y + 0.5) / (counts.Trials[i] - y + 0.5)) - _spec.OffsetAt(i);
        }

        return Project(initial);
    }

    // The coefficients of the closest predictor in the column space, or null if they have no solution. The rows of the basis,
    // repeated by their frequencies, are orthonormal. So its transpose times η gives them, unless the precisions differ.
    private double[]? Project(ReadOnlySpan<double> predictor)
    {
        var beta = new double[_p];
        if (_weights is { HasEqualPrecisions: false })
        {
            SetWeighted(_weights.Roots);
            PinnedPrimitives.Multiply(predictor, _weights.Roots, _working);
            if (TryFactor(_weighted) is not { } svd || svd.Rank < _p)
            {
                return null;
            }

            svd.Solve(_working, beta);
            return beta;
        }

        for (var i = 0; i < _n; i++)
        {
            _cancellation.CheckRow(i);
            var frequency = _weights is null or { Frequencies.Length: 0 } ? 1 : _weights.Frequencies[i];
            PinnedPrimitives.MultiplyAdd(Row(i), frequency * predictor[i], beta, beta);
        }

        return beta;
    }

    private ReadOnlySpan<double> Row(int i) => _design.AsSpan(i * _p, _p);

    // Computes the basis times the coefficients one column at a time. From four columns, alternate
    // between two sums, which keeps the rounding error within that of a vectorized dot product.
    private void Predict(ReadOnlySpan<double> coefficients, Span<double> destination)
    {
        var chains = _p < 4 ? 1 : 2;
        for (var c = 0; c < chains; c++)
        {
            var sum = c == 0 ? destination : _partial;
            PinnedPrimitives.Multiply(_columns.AsSpan(c * _n, _n), coefficients[c], sum);
            for (var j = c + chains; j < _p; j += chains)
            {
                PinnedPrimitives.FusedMultiplyAdd(_columns.AsSpan(j * _n, _n), coefficients[j], sum, sum);
            }
        }

        if (chains == 2)
        {
            PinnedPrimitives.Add(destination, _partial, destination);
        }
    }

    private double Evaluate(ReadOnlySpan<double> beta, bool update)
    {
        _cancellation.Check();
        // Many rows can share a linear predictor. In a plain sum their rounding errors go the same way and add up, and
        // a good step can then look worse.
        var deviance = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        if (update)
        {
            Array.Clear(_tailScore);
        }

        Predict(beta, _eta);
        for (var i = 0; i < _n; i++)
        {
            _cancellation.CheckRow(i);
            var x = Row(i);
            var eta = _eta[i] + _spec.OffsetAt(i);
            if (!double.IsFinite(eta))
            {
                return double.PositiveInfinity;
            }

            var row = CountRow.Evaluate(_spec.Response, i, eta);
            if (_weights is not null)
            {
                row = row.Multiply(_weights.Values[i]);
            }

            deviance.Add(row.Deviance);
            if (update)
            {
                _rows[i] = row;
                var rootWeight = row.RootWeight;
                var residual = row.Score;
                // A vanishing weight can coexist with a nonzero score for a badly
                // misclassified observation. Keep its contribution out of the division.
                var tailRow = rootWeight < 1e-10 && Math.Abs(residual) > rootWeight;
                _working[i] = tailRow || rootWeight == 0 ? 0 : residual / rootWeight;
                for (var j = 0; j < _p; j++)
                {
                    _weighted[i * _p + j] = x[j] * rootWeight;
                    if (tailRow)
                    {
                        _tailScore[j] = Math.FusedMultiplyAdd(x[j], residual, _tailScore[j]);
                    }
                }
            }
        }

        return deviance.GetSum();
    }

    private SvdFactorization? TryFactor(double[] matrix)
    {
        _cancellation.Check();
        try
        {
            var factor = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(matrix, [_n, _p]));
            _cancellation.Check();
            return factor;
        }
        catch (InvalidOperationException)
        {
            // Jacobi iteration exhausted its sweeps. Report a failed fit so other refits can continue.
            return null;
        }
    }

    private bool NewtonStep(Span<double> direction)
    {
        var svd = TryFactor(_weighted);
        if (svd is null || svd.Rank < _p)
        {
            return false;
        }

        // Solve for an increment, keeping the offset out of the working response.
        svd.Solve(_working, direction);
        if (_tailScore.AsSpan().IndexOfAnyExcept(0d) < 0)
        {
            return true;
        }

        // sqrt(W) X = U S Vᵀ. Add V S⁻² Vᵀ times the remaining score.
        var vt = svd.CopyVT();
        for (var j = 0; j < _p; j++)
        {
            var vector = vt.AsSpan(j * _p, _p);
            var s = svd.SingularValues[j];
            var step = PinnedPrimitives.Dot<double>(vector, _tailScore) / s / s;
            for (var k = 0; k < _p; k++)
            {
                direction[k] = Math.FusedMultiplyAdd(step, vector[k], direction[k]);
            }
        }

        return true;
    }

    // For Poisson data a separating direction lowers at least one zero-count
    // mean while preserving every positive-count mean. In a binomial model
    // pure rows can improve, while rows with both outcomes must stay fixed.
    // See proposition 1 of Correia, Guimarães and Zylkin (2026), Verifying the existence of maximum likelihood estimates
    // for generalized linear models, https://doi.org/10.1080/07474938.2026.2673989.
    private bool Separates(ReadOnlySpan<double> direction)
    {
        var tolerance = 32 * _p * DoubleConstants.MachineEpsilon * Math.Abs(TensorPrimitives.MaxMagnitude(direction));
        for (var i = 0; i < _n; i++)
        {
            _cancellation.CheckRow(i);
            // Do not discard opposing evidence just because a row is small.
            var slack = tolerance * Math.Abs(TensorPrimitives.MaxMagnitude(Row(i)));
            var binomial = _spec.Response as BinomialResponse;
            var y = binomial is null ? ((PoissonResponse)_spec.Response).Counts[i] : binomial.Successes[i];
            var opposes = (y > 0 && _change[i] < -slack) ||
                ((binomial is null || y < binomial.Trials[i]) && _change[i] > slack);
            if (opposes && Math.Abs(_change[i]) > slack + StorageError(i, direction))
            {
                return false;
            }
        }

        return true;
    }

    // A value such as 2000.1 is stored rounded. This can move an observation that lies on the boundary of a separating
    // direction to the wrong side of it. Returns the most that rounding each value by one unit in its last place, or up
    // to two, changes the linear predictor. Whole numbers up to 2^53 are stored exactly.
    private double StorageError(int row, ReadOnlySpan<double> direction)
    {
        var values = _spec.Design.RowSpan(row);
        var error = 0.0;
        for (var j = 0; j < _p; j++)
        {
            if (Math.Abs(values[j]) > 1L << 53 || values[j] != Math.Floor(values[j]))
            {
                var change = PinnedPrimitives.Dot(_rotation.AsSpan(j * _p, _p), direction);
                error += Math.Abs(values[j] / _scale[j] * change);
            }
        }

        return DoubleConstants.MachineEpsilon * error;
    }

    private FitResult<CountSolution> Finish(double[] rotated, int iterations, double deviance)
    {
        var svd = TryFactor(_weighted);
        if (svd is null || svd.Rank < _p)
        {
            return new NotConverged(iterations);
        }

        // The basis is XW, so W maps the coefficients and their covariance factor back.
        var beta = new double[_p];
        var factor = UnscaledFactor(svd);
        for (var j = 0; j < _p; j++)
        {
            for (var m = 0; m < _p; m++)
            {
                beta[j] = Math.FusedMultiplyAdd(_rotation[j * _p + m], rotated[m], beta[j]);
            }

            beta[j] /= _scale[j];
        }

        // Both arrays are nonempty, as IsFiniteAll requires: the SVD above needs at least one column.
        if (!TensorPrimitives.IsFiniteAll<double>(beta) || !TensorPrimitives.IsFiniteAll<double>(factor))
        {
            return new NotConverged(iterations);
        }

        var u = svd.CopyU();
        var leverage = new double[_n];
        var logLikelihood = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var i = 0; i < _n; i++)
        {
            _cancellation.CheckRow(i);
            var row = u.AsSpan(i * _p, _p);
            leverage[i] = PinnedPrimitives.Dot<double>(row, row);
            logLikelihood.Add(_rows[i].LogKernel);
            logLikelihood.Add(WeightAt(i) * (_general is null ? CountRow.LogConstant(_spec.Response, i) : _general.GetLogConstant(i)));
        }

        return new CountSolution(iterations)
        {
            Coefficients = beta,
            Factor = factor,
            Leverage = leverage,
            Rows = _rows,
            Predictors = _eta,
            Deviance = deviance,
            LogLikelihood = logLikelihood.GetSum(),
        };
    }

    private double[] UnscaledFactor(SvdFactorization svd)
    {
        var factor = GetFactor(svd);
        for (var j = 0; j < _p; j++)
        {
            var row = factor.AsSpan(j * _p, _p);
            PinnedPrimitives.Divide(row, _scale[j], row);
        }

        return factor;
    }

    // The matrix WVS⁻¹, for the weighted basis USVᵀ. The columns of the design still have to be divided by their scales.
    private double[] GetFactor(SvdFactorization svd)
    {
        var vt = svd.CopyVT();
        var factor = new double[vt.Length];
        for (var j = 0; j < _p; j++)
        {
            _cancellation.Check();
            for (var m = 0; m < _p; m++)
            {
                var weight = _rotation[j * _p + m];
                for (var k = 0; k < _p; k++)
                {
                    factor[j * _p + k] += weight * (vt[k * _p + m] / svd.SingularValues[k]);
                }
            }
        }

        return factor;
    }
}
