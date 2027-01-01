// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;

namespace EmbeddedLaplaceTrial;

/// <summary>
/// A term of a model that averages out hidden values θ ~ Normal(0, K) with a Laplace approximation:
/// log p(y | φ) ≈ log p(y | θ*, φ) − ½ θ*ᵀ K⁻¹ θ* − ½ log |I + K W|.
/// </summary>
/// <remarks>
/// Each row depends on one hidden value. Its predictor is the mean of the row plus that value. Here θ* is the most probable
/// θ, and W is minus the second derivative of the log likelihood there.
/// The search is algorithm 3.1 of Rasmussen and Williams (2006), Gaussian Processes for Machine Learning. The derivative
/// follows their section 5.5.1, extended to settings of the likelihood and to the means.
/// </remarks>
internal sealed class EmbeddedLaplace
{
    private const int MaximumSteps = 100;

    // The search stops after a step that moves no hidden value by more than this. The next error is far smaller.
    private const double Tolerance = 1e-9;

    // With a very large prior variance, rounding can keep the steps above that. A step below this limit that is no smaller
    // than half the one before it also ends the search.
    private const double RoundingLimit = 1e-6;

    // The third derivative of each likelihood is no larger than the second, so the curvature hardly changes over a step this
    // small. The search then takes the whole step without a comparison of densities, which rounding could decide. It also
    // uses the last factorization again.
    private const double SmallStep = 0.1;

    // For the same reason, a step of s in the direction of a longer Newton step multiplies the curvature by at most exp(s).
    // It therefore raises a concave density if exp(s) < 1 + s + s², which holds up to 1.79.
    private const double LongestStep = 1.5;

    private readonly HiddenPrior _prior;
    private readonly RowLikelihood _likelihood;
    private readonly int[] _hidden;

    // Whether row i depends on hidden value i, for every row.
    private readonly bool _direct;
    private readonly Expr _mean;
    private readonly Expr _settings;
    private readonly Expr? _own;
    private long _searches;
    private long _failures;

    /// <summary>Adds the term to a model.</summary>
    /// <param name="model">The model that declares the settings.</param>
    /// <param name="prior">The prior of the hidden values.</param>
    /// <param name="likelihood">The likelihood of the rows.</param>
    /// <param name="hidden">The position of the hidden value of each row.</param>
    /// <param name="mean">The mean of every row, or one for each.</param>
    /// <param name="settings">The settings of the prior, in its order.</param>
    /// <param name="own">The setting of the likelihood, if it has one.</param>
    /// <param name="maximumSteps">The most steps that a search may take. A test uses fewer to make searches fail.</param>
    internal EmbeddedLaplace(Model model, HiddenPrior prior, RowLikelihood likelihood, int[] hidden, Expr mean, Expr settings,
        Expr? own = null, int maximumSteps = MaximumSteps)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(hidden.Length, likelihood.Rows);
        ArgumentOutOfRangeException.ThrowIfNotEqual(settings.Length, prior.SettingCount);
        ArgumentOutOfRangeException.ThrowIfNotEqual(own is not null, likelihood.HasSetting);
        (_prior, _likelihood, _hidden, _mean, _settings, _own) = (prior, likelihood, hidden, mean, settings, own);
        _direct = hidden.Length == prior.Count && hidden.Index().All(pair => pair.Index == pair.Item);
        Steps = maximumSteps;
        model.AddLogDensity(Functions.Custom("embedded Laplace", own is null ? [mean, settings] : [mean, settings, own], 1,
            Values, AddDerivatives, Work.Length(prior, likelihood)));
    }

    private int Steps { get; }

    /// <summary>Gets the number of searches so far, including those of warm-up.</summary>
    internal long Searches => Interlocked.Read(ref _searches);

    /// <summary>Gets the number of searches that found no mode. The sampler rejected each of those positions.</summary>
    internal long Failures => Interlocked.Read(ref _failures);

    /// <summary>
    /// Draws the hidden values for each draw of the settings, from the normal distribution fitted there. The result has one
    /// array for each hidden value, with the draws of one chain after the other.
    /// </summary>
    internal double[][] Draw(Model model, Posterior fit, ulong seed)
    {
        var inputs = Array.ConvertAll<Expr, VariableDraws>(_own is null ? [_mean, _settings] : [_mean, _settings, _own],
            expression => model.Calculate(fit, "input", expression));
        var (chains, draws) = (inputs[0].Chains, inputs[0].DrawsPerChain);
        var result = new double[_prior.Count][];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = new double[chains * draws];
        }

        Parallel.For(0, chains, chain =>
        {
            var rng = new Philox((UInt128)seed, (uint)chain);
            var work = new double[Work.Length(_prior, _likelihood)];
            var values = Array.ConvertAll(inputs, input => new double[input.Length]);
            var theta = new double[_prior.Count];
            for (var draw = 0; draw < draws; draw++)
            {
                for (var i = 0; i < inputs.Length; i++)
                {
                    for (var j = 0; j < values[i].Length; j++)
                    {
                        values[i][j] = inputs[i].ChainValues(chain)[draw, j];
                    }
                }

                DrawOnce(values[0], values[1], _own is null ? 0 : values[2][0], new Work(work, _prior, _likelihood), rng, theta);
                for (var i = 0; i < theta.Length; i++)
                {
                    result[i][(chain * draws) + draw] = theta[i];
                }
            }
        });
        return result;
    }

    // Draw z from the prior and e from a standard normal, as if z caused the observation √W z + e. Then move z by the
    // difference between the conditional means. The result has covariance (K⁻¹ + W)⁻¹.
    private void DrawOnce(ReadOnlySpan<double> mean, ReadOnlySpan<double> settings, double own, Work work, Philox rng,
        Span<double> result)
    {
        if (double.IsNaN(Search(mean, settings, own, work, out var factor)))
        {
            throw new ArithmeticException("The search failed at a position that the sampler kept.");
        }

        var z = work.Next;
        var e = work.Trial;
        var solved = work.Right;
        _prior.Draw(work.Covariance, rng, z);
        for (var i = 0; i < z.Length; i++)
        {
            e[i] = (work.Root[i] * z[i]) + NormalDistribution.Standard.Sample(rng);
        }

        _prior.Solve(work.Covariance, work.Root, factor, e, solved);
        TensorPrimitives.Multiply(solved, work.Root, solved);
        _prior.Multiply(work.Covariance, solved, result);
        TensorPrimitives.Subtract(z, result, result);
        TensorPrimitives.Add(result, work.Theta, result);
    }

    private void Values(FunctionInputs inputs, Span<double> result, Span<double> memory)
    {
        var work = new Work(memory, _prior, _likelihood);
        result[0] = Search(inputs[0], inputs[1], _own is null ? 0 : inputs[2][0], work, out var factor);
        Interlocked.Increment(ref _searches);
        if (double.IsNaN(result[0]))
        {
            Interlocked.Increment(ref _failures);
            return;
        }

        // Every gradient follows a call to this function, and the workspace holds no object.
        _prior.Invert(work.Covariance, work.Root, factor, work.Inverse);
    }

    // Finds the mode by Newton's method for a = K⁻¹ θ, from θ = 0. Returns the log density, or NaN without a mode.
    private double Search(ReadOnlySpan<double> mean, ReadOnlySpan<double> settings, double own, Work work,
        out CholeskyFactorization? factor)
    {
        factor = null;
        if (!_prior.TryFill(settings, work.Covariance))
        {
            return double.NaN;
        }

        work.Theta.Clear();
        work.A.Clear();
        var current = Evaluate(mean, own, work.Theta, work);
        var reuse = false;
        var last = double.PositiveInfinity;
        for (var step = 0; step < Steps; step++)
        {
            if (!reuse)
            {
                // The curvature of the factorization. It can be older than the slopes.
                TensorPrimitives.Negate(work.Second, work.Curvature);
                TensorPrimitives.Sqrt(work.Curvature, work.Root);
                if (double.IsNaN(_prior.Factor(work.Covariance, work.Root, work.Inverse, out factor)))
                {
                    return double.NaN;
                }
            }

            // a' = b − √W B⁻¹ √W K b for b = W θ + ∇ log p(y | θ).
            TensorPrimitives.MultiplyAdd(work.Curvature, work.Theta, work.First, work.Right);
            _prior.Multiply(work.Covariance, work.Right, work.Trial);
            TensorPrimitives.Multiply(work.Trial, work.Root, work.Trial);
            _prior.Solve(work.Covariance, work.Root, factor, work.Trial, work.Next);
            TensorPrimitives.Multiply(work.Next, work.Root, work.Next);
            TensorPrimitives.Subtract(work.Right, work.Next, work.Next);

            _prior.Multiply(work.Covariance, work.Next, work.Trial);
            TensorPrimitives.Subtract(work.Trial, work.Theta, work.Right);
            var moved = Math.Abs(TensorPrimitives.MaxMagnitude<double>(work.Right));
            if (_prior.IsIndependent && moved > LongestStep)
            {
                TensorPrimitives.Clamp(work.Right, -LongestStep, LongestStep, work.Right);
                TensorPrimitives.Add(work.Theta, work.Right, work.Trial);
                TensorPrimitives.Divide(work.Trial, work.Covariance, work.Next);
            }

            var value = Evaluate(mean, own, work.Trial, work) - (0.5 * TensorPrimitives.Dot<double>(work.Next, work.Trial));

            // Otherwise halve a large step until the density rises, which it must do near the start of the step.
            TensorPrimitives.Subtract(work.Next, work.A, work.Right);
            for (var size = 0.5; !_prior.IsIndependent && moved >= SmallStep && !(value >= current); size /= 2)
            {
                if (size < 1e-10)
                {
                    return double.NaN;
                }

                TensorPrimitives.MultiplyAdd(work.Right, size, work.A, work.Next);
                _prior.Multiply(work.Covariance, work.Next, work.Trial);
                value = Evaluate(mean, own, work.Trial, work) - (0.5 * TensorPrimitives.Dot<double>(work.Next, work.Trial));
            }

            current = value;
            work.Next.CopyTo(work.A);
            work.Trial.CopyTo(work.Theta);
            if (moved <= Tolerance || (moved <= RoundingLimit && moved >= last / 2))
            {
                TensorPrimitives.Negate(work.Second, work.Curvature);
                TensorPrimitives.Sqrt(work.Curvature, work.Root);
                return current - _prior.Factor(work.Covariance, work.Root, work.Inverse, out factor);
            }

            last = moved;
            reuse = !_prior.IsIndependent && moved < SmallStep;
        }

        return double.NaN;
    }

    // Returns the log likelihood, and adds up the derivatives of the rows of each hidden value.
    private double Evaluate(ReadOnlySpan<double> mean, double own, ReadOnlySpan<double> theta, Work work)
    {
        var predictor = work.Predictor;
        if (_direct)
        {
            if (mean.Length == 1)
            {
                TensorPrimitives.Add(theta, mean[0], predictor);
            }
            else
            {
                TensorPrimitives.Add(theta, mean, predictor);
            }

            var direct = _likelihood.Evaluate(predictor, own, work.RowFirst, work.RowSecond, work.RowThird);
            work.RowFirst.CopyTo(work.First);
            work.RowSecond.CopyTo(work.Second);
            return direct;
        }

        for (var i = 0; i < predictor.Length; i++)
        {
            predictor[i] = theta[_hidden[i]] + mean[mean.Length == 1 ? 0 : i];
        }

        var value = _likelihood.Evaluate(predictor, own, work.RowFirst, work.RowSecond, work.RowThird);
        work.First.Clear();
        work.Second.Clear();
        for (var i = 0; i < predictor.Length; i++)
        {
            work.First[_hidden[i]] += work.RowFirst[i];
            work.Second[_hidden[i]] += work.RowSecond[i];
        }

        return value;
    }

    // Write S = (K⁻¹ + W)⁻¹ for the covariance of the fitted normal distribution. A change of an input moves the density in
    // three ways: directly, through W, and through θ*. Only W depends on θ* to first order, because θ* is a maximum.
    private void AddDerivatives(FunctionInputs inputs, ReadOnlySpan<double> result, ReadOnlySpan<double> slopes,
        InputDerivatives derivatives, Span<double> memory)
    {
        var work = new Work(memory, _prior, _likelihood);
        var half = work.Second;
        var c = work.Next;
        var shift = work.Trial;
        var scratch = work.Right;

        // Half the variances. The sum of f‴ over the rows of a value is at most W in size, so the division loses nothing.
        for (var i = 0; i < half.Length; i++)
        {
            half[i] = work.Curvature[i] > 0
                ? 0.5 * (1 - _prior.InverseDiagonal(work.Inverse, i)) / work.Curvature[i]
                : 0;
        }

        // The slope s of −½ log |B| with respect to θ*.
        c.Clear();
        for (var i = 0; i < _hidden.Length; i++)
        {
            c[_hidden[i]] += half[_hidden[i]] * work.RowThird[i];
        }

        // c = (I + W K)⁻¹ s, and K c = S s says how far the density moves with a push on θ*.
        _prior.Multiply(work.Covariance, c, shift);
        TensorPrimitives.Multiply(shift, work.Root, shift);
        _prior.MultiplyInverse(work.Inverse, shift, scratch);
        TensorPrimitives.Multiply(scratch, work.Root, scratch);
        TensorPrimitives.Subtract(c, scratch, c);
        _prior.Multiply(work.Covariance, c, shift);

        var forMean = derivatives[0];
        for (var i = 0; i < _hidden.Length; i++)
        {
            var j = _hidden[i];
            forMean[forMean.Length == 1 ? 0 : i] +=
                slopes[0] * (work.RowFirst[i] + (half[j] * work.RowThird[i]) + (shift[j] * work.RowSecond[i]));
        }

        _prior.AddSlopes(inputs[1], work.Covariance, work.Inverse, work.Root, work.A, c, slopes[0], scratch, derivatives[1]);
        if (_own is not null)
        {
            // The rows need no second or third derivative after this.
            for (var i = 0; i < _hidden.Length; i++)
            {
                (work.RowSecond[i], work.RowThird[i]) = (shift[_hidden[i]], half[_hidden[i]]);
            }

            derivatives[2][0] += slopes[0] * _likelihood.SettingSlope(work.Predictor, inputs[2][0], work.RowSecond, work.RowThird);
        }
    }

    // The parts of the workspace. The derivative reads what the search left.
    private readonly ref struct Work
    {
        internal Work(Span<double> memory, HiddenPrior prior, RowLikelihood likelihood)
        {
            var (n, rows, matrix) = (prior.Count, likelihood.Rows, prior.MatrixLength);
            Covariance = memory[..matrix];
            Inverse = memory.Slice(matrix, matrix);
            var vectors = memory[(2 * matrix)..];
            Theta = vectors[..n];
            A = vectors.Slice(n, n);
            First = vectors.Slice(2 * n, n);
            Second = vectors.Slice(3 * n, n);
            Curvature = vectors.Slice(4 * n, n);
            Root = vectors.Slice(5 * n, n);
            Next = vectors.Slice(6 * n, n);
            Trial = vectors.Slice(7 * n, n);
            Right = vectors.Slice(8 * n, n);
            var byRow = vectors[(9 * n)..];
            Predictor = byRow[..rows];
            RowFirst = byRow.Slice(rows, rows);
            RowSecond = byRow.Slice(2 * rows, rows);
            RowThird = byRow.Slice(3 * rows, rows);
        }

        internal static int Length(HiddenPrior prior, RowLikelihood likelihood) =>
            checked((2 * prior.MatrixLength) + (9 * prior.Count) + (4 * likelihood.Rows));

        internal Span<double> Covariance { get; }

        // The search factors B here, and then it holds the inverse of B.
        internal Span<double> Inverse { get; }
        internal Span<double> Theta { get; }
        internal Span<double> A { get; }
        internal Span<double> First { get; }
        internal Span<double> Second { get; }
        internal Span<double> Curvature { get; }
        internal Span<double> Root { get; }
        internal Span<double> Next { get; }
        internal Span<double> Trial { get; }
        internal Span<double> Right { get; }
        internal Span<double> Predictor { get; }
        internal Span<double> RowFirst { get; }
        internal Span<double> RowSecond { get; }
        internal Span<double> RowThird { get; }
    }
}
