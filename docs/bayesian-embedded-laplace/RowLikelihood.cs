// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace EmbeddedLaplaceTrial;

/// <summary>
/// The log density of independent rows, each with its own predictor. All four are concave in the predictor, so the search
/// for the most probable hidden values has one answer.
/// </summary>
internal abstract class RowLikelihood(int rows)
{
    internal int Rows => rows;

    /// <summary>Whether the density has a positive setting of its own, such as a precision.</summary>
    internal virtual bool HasSetting => false;

    /// <summary>
    /// Returns the sum of the log densities, with their constants. Writes the first three derivatives of each row with
    /// respect to its predictor.
    /// </summary>
    internal abstract double Evaluate(ReadOnlySpan<double> predictor, double setting, Span<double> first, Span<double> second,
        Span<double> third);

    /// <summary>
    /// Returns the sum over rows of the derivative with respect to the setting of f + shift · f′ + weight · f″, where f is
    /// the log density of the row.
    /// </summary>
    internal virtual double SettingSlope(ReadOnlySpan<double> predictor, double setting, ReadOnlySpan<double> shift,
        ReadOnlySpan<double> weight) => throw new NotSupportedException("This likelihood has no setting.");

    // log(1 + exp(x)) without overflow.
    private protected static double Softplus(double x) => x > 0 ? x + double.LogP1(Math.Exp(-x)) : double.LogP1(Math.Exp(x));
}

/// <summary>Values with normal errors. The setting is the variance of the errors.</summary>
internal sealed class NormalRows(double[] observed) : RowLikelihood(observed.Length)
{
    internal override bool HasSetting => true;

    internal override double Evaluate(ReadOnlySpan<double> predictor, double setting, Span<double> first, Span<double> second,
        Span<double> third)
    {
        TensorPrimitives.Subtract(observed, predictor, first);
        var squares = TensorPrimitives.SumOfSquares<double>(first);
        TensorPrimitives.Divide(first, setting, first);
        second.Fill(-1 / setting);
        third.Clear();
        return -0.5 * ((squares / setting) + (Rows * Math.Log(2 * Math.PI * setting)));
    }

    internal override double SettingSlope(ReadOnlySpan<double> predictor, double setting, ReadOnlySpan<double> shift,
        ReadOnlySpan<double> weight)
    {
        var sum = 0.0;
        for (var i = 0; i < predictor.Length; i++)
        {
            var z = (observed[i] - predictor[i]) / setting;
            sum += (0.5 * ((z * z) - (1 / setting))) - (shift[i] * z / setting) + (weight[i] / (setting * setting));
        }

        return sum;
    }
}

/// <summary>Poisson counts. The predictor is the log of the mean.</summary>
internal sealed class PoissonRows : RowLikelihood
{
    private readonly double[] _counts;
    private readonly double _constant;

    internal PoissonRows(int[] counts) : base(counts.Length)
    {
        _counts = Array.ConvertAll(counts, count => (double)count);
        _constant = -_counts.Sum(count => SpecialFunctions.LogGamma(count + 1));
    }

    internal override double Evaluate(ReadOnlySpan<double> predictor, double setting, Span<double> first, Span<double> second,
        Span<double> third)
    {
        TensorPrimitives.Exp(predictor, second);
        TensorPrimitives.Subtract(_counts, second, first);
        var value = TensorPrimitives.Dot<double>(_counts, predictor) - TensorPrimitives.Sum<double>(second) + _constant;
        TensorPrimitives.Negate(second, second);
        second.CopyTo(third);
        return value;
    }
}

/// <summary>Numbers of successes. The predictor is the log odds.</summary>
internal sealed class BinomialRows : RowLikelihood
{
    private readonly double[] _successes;
    private readonly double[] _trials;
    private readonly double _constant;

    internal BinomialRows(int[] successes, int[] trials) : base(successes.Length)
    {
        _successes = Array.ConvertAll(successes, count => (double)count);
        _trials = Array.ConvertAll(trials, count => (double)count);
        for (var i = 0; i < successes.Length; i++)
        {
            _constant += SpecialFunctions.LogGamma(_trials[i] + 1) - SpecialFunctions.LogGamma(_successes[i] + 1) -
                SpecialFunctions.LogGamma(_trials[i] - _successes[i] + 1);
        }
    }

    internal override double Evaluate(ReadOnlySpan<double> predictor, double setting, Span<double> first, Span<double> second,
        Span<double> third)
    {
        // log(1 + exp(x)) = max(x, 0) + log(1 + exp(−|x|)), which cannot overflow.
        TensorPrimitives.Max(predictor, 0, first);
        var value = _constant + TensorPrimitives.Dot<double>(_successes, predictor) - TensorPrimitives.Dot<double>(_trials, first);
        TensorPrimitives.Abs(predictor, first);
        TensorPrimitives.Negate(first, first);
        TensorPrimitives.Exp(first, first);
        TensorPrimitives.LogP1<double>(first, first);
        value -= TensorPrimitives.Dot<double>(_trials, first);

        // For p = logistic(x), the derivatives are k − n p, −n p (1 − p) and −n p (1 − p)(1 − 2p).
        TensorPrimitives.Sigmoid(predictor, third);
        TensorPrimitives.Multiply(_trials, third, first);
        TensorPrimitives.Subtract(1, third, second);
        TensorPrimitives.Multiply(second, first, second);
        TensorPrimitives.Negate(second, second);
        TensorPrimitives.Subtract(_successes, first, first);
        TensorPrimitives.Multiply(third, -2, third);
        TensorPrimitives.Add(third, 1, third);
        TensorPrimitives.Multiply(third, second, third);
        return value;
    }
}

/// <summary>
/// Negative binomial counts. The predictor is the log of the mean μ. The setting is the precision r, and the variance is
/// μ + μ² / r.
/// </summary>
internal sealed class NegativeBinomialRows : RowLikelihood
{
    private readonly int[] _counts;
    private readonly double _constant;

    internal NegativeBinomialRows(int[] counts) : base(counts.Length)
    {
        _counts = counts;
        _constant = -counts.Sum(count => SpecialFunctions.LogGamma(count + 1.0));
    }

    internal override bool HasSetting => true;

    internal override double Evaluate(ReadOnlySpan<double> predictor, double setting, Span<double> first, Span<double> second,
        Span<double> third)
    {
        // The mean is r times the odds of q, so the density is binomial in form with y + r trials.
        var value = _constant - (Rows * SpecialFunctions.LogGamma(setting));
        var log = Math.Log(setting);
        for (var i = 0; i < predictor.Length; i++)
        {
            var (y, x) = (_counts[i], predictor[i] - log);
            var q = 1 / (1 + Math.Exp(-x));
            value += SpecialFunctions.LogGamma(y + setting) + (y * x) - ((y + setting) * Softplus(x));
            first[i] = y - ((y + setting) * q);
            second[i] = -(y + setting) * q * (1 - q);
            third[i] = second[i] * (1 - (2 * q));
        }

        return value;
    }

    internal override double SettingSlope(ReadOnlySpan<double> predictor, double setting, ReadOnlySpan<double> shift,
        ReadOnlySpan<double> weight)
    {
        var sum = -Rows * SpecialFunctions.Digamma(setting);
        var log = Math.Log(setting);
        for (var i = 0; i < predictor.Length; i++)
        {
            var (trials, x) = (_counts[i] + setting, predictor[i] - log);
            var q = 1 / (1 + Math.Exp(-x));
            var spread = q * (1 - q);

            // A larger precision lowers x = predictor − log r by 1 / r, and adds one trial for each unit.
            sum += SpecialFunctions.Digamma(trials) - Softplus(x) - ((_counts[i] - (trials * q)) / setting);
            sum += shift[i] * ((trials * spread / setting) - q);
            sum += weight[i] * ((trials * spread * (1 - (2 * q)) / setting) - spread);
        }

        return sum;
    }
}
