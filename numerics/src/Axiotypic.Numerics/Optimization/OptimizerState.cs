// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics.Optimization;

/// <summary>A mutable sequence of SGD or Adam steps for one parameter vector.</summary>
/// <remarks>Use a separate state per run. Do not step or copy the same state concurrently.</remarks>
public sealed class OptimizerState<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly StochasticOptimizer _rule;
    private readonly ParameterBlock[] _blocks;
    private T[] _parameters;
    private T[] _nextParameters;
    private double[] _first;
    private double[] _nextFirst;
    private double[] _rootMeanSquare;
    private double[] _nextRootMeanSquare;
    private double _firstWeight;
    private double _secondWeight;

    internal OptimizerState(StochasticOptimizer rule, ReadOnlySpan<T> initial, ParameterBlock[] blocks)
    {
        _rule = rule;
        _blocks = blocks;
        // Both buffers start with the same frozen values. Only trainable slots are ever written.
        _parameters = initial.ToArray();
        _nextParameters = initial.ToArray();
        var history = rule.IsAdam || rule.FirstDecay != 0;
        _first = history ? new double[initial.Length] : [];
        _nextFirst = history ? new double[initial.Length] : [];
        _rootMeanSquare = rule.IsAdam ? new double[initial.Length] : [];
        _nextRootMeanSquare = rule.IsAdam ? new double[initial.Length] : [];
    }

    /// <summary>Current parameters. Borrow this view only until the next step.</summary>
    public ReadOnlySpan<T> Parameters => _parameters;

    /// <summary>The number of successful steps.</summary>
    public long StepCount { get; private set; }

    /// <summary>Copies parameters, configuration, step count and moment history for independent continuation.</summary>
    /// <remarks>Batch order, random sources and learning rate schedules belong to the caller.</remarks>
    public OptimizerState<T> Copy()
    {
        var copy = new OptimizerState<T>(_rule, _parameters, _blocks)
        {
            StepCount = StepCount,
            _firstWeight = _firstWeight,
            _secondWeight = _secondWeight,
        };
        _first.CopyTo(copy._first, 0);
        _rootMeanSquare.CopyTo(copy._rootMeanSquare, 0);
        return copy;
    }

    /// <summary>Applies one gradient of a loss to minimize, with optional global norm clipping.</summary>
    /// <param name="gradient">One finite derivative per coordinate, including frozen slots.</param>
    /// <param name="learningRate">A positive finite override for this step only.</param>
    /// <param name="maxGradientNorm">Optional positive finite bound on the trainable gradient norm, before momentum.</param>
    /// <returns>
    /// The Euclidean norm of the trainable gradient before clipping, or positive infinity if it exceeds double range.
    /// </returns>
    /// <remarks>An invalid input or unrepresentable update leaves parameters, history and step count unchanged.</remarks>
    /// <exception cref="ArgumentException">The gradient has the wrong length or a value that is not finite.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The learning rate or norm bound is not positive and finite.
    /// </exception>
    /// <exception cref="OverflowException">
    /// An updated parameter, velocity or step count is outside the range of its type.
    /// </exception>
    public double Step(ReadOnlySpan<T> gradient, double? learningRate = null, double? maxGradientNorm = null)
    {
        if (gradient.Length != _parameters.Length)
        {
            throw new ArgumentException("Supply one derivative per parameter.", nameof(gradient));
        }

        var rate = learningRate ?? _rule.LearningRate;
        Optimizers.CheckPositive(rate, nameof(learningRate));
        var limit = maxGradientNorm ?? double.PositiveInfinity;
        if (maxGradientNorm.HasValue)
        {
            Optimizers.CheckPositive(limit, nameof(maxGradientNorm));
        }

        var step = checked(StepCount + 1);
        var (scale, length) = Measure(gradient);
        var norm = scale * length;
        var clip = norm > limit;
        var (multiplier, shift) = clip ? ClipFactor(limit, scale, length) : (1.0, 0);

        // The sum 1 + beta + ... + beta^(t-1) normalizes the moving average directly.
        // This avoids cancellation in 1 - beta^t and gives unit weight on the first step.
        var oldFirst = _rule.FirstDecay * _firstWeight;
        var oldSecond = _rule.SecondDecay * _secondWeight;
        var firstWeight = oldFirst + 1;
        var secondWeight = oldSecond + 1;
        var newFraction = 1 / firstWeight;
        var oldRoot = _rule.IsAdam ? Math.Sqrt(oldSecond / secondWeight) : 0;
        var newRoot = _rule.IsAdam ? Math.Sqrt(1 / secondWeight) : 0;
        var start = 0;
        foreach (var block in _blocks)
        {
            var end = start + block.Length;
            if (!block.Frozen)
            {
                for (var i = start; i < end; i++)
                {
                    var g = double.CreateChecked(gradient[i]);
                    if (clip)
                    {
                        g *= multiplier;
                        if (shift != 0)
                        {
                            g = Math.ScaleB(g, shift);
                        }
                    }

                    var current = double.CreateChecked(_parameters[i]);
                    double next;
                    if (_rule.IsAdam)
                    {
                        var (mean, rms) = AdamMoments(i, g, oldFirst, newFraction, oldRoot, newRoot);
                        var direction = mean / (rms + _rule.Epsilon);
                        next = double.IsNormal(direction) || mean == 0
                            ? Math.FusedMultiplyAdd(-rate, direction, current)
                            : ScaledAdamUpdate(current, rate, mean, rms, _rule.Epsilon);
                    }
                    else
                    {
                        if (_rule.FirstDecay != 0)
                        {
                            g = Math.FusedMultiplyAdd(_rule.FirstDecay, _first[i], g);
                            _nextFirst[i] = g;
                        }

                        next = Math.FusedMultiplyAdd(-rate, g, current);
                    }

                    var value = T.CreateChecked(next);
                    if (!T.IsFinite(value))
                    {
                        throw new OverflowException("The optimizer update is outside the range of the parameter type.");
                    }

                    _nextParameters[i] = value;
                }
            }

            start = end;
        }

        // Publish only after every proposed update succeeded. A retry overwrites all candidate slots.
        (_parameters, _nextParameters) = (_nextParameters, _parameters);
        (_first, _nextFirst) = (_nextFirst, _first);
        (_rootMeanSquare, _nextRootMeanSquare) = (_nextRootMeanSquare, _rootMeanSquare);
        _firstWeight = firstWeight;
        _secondWeight = secondWeight;
        StepCount = step;
        return norm;
    }

    private static (double Multiplier, int Shift) ClipFactor(double limit, double scale, double length)
    {
        // Preserve the usual operation order unless the clipped maximum itself loses precision.
        var maximum = limit / length;
        var multiplier = double.IsNormal(maximum) ? maximum / scale : limit / scale / length;
        if (double.IsNormal(multiplier))
        {
            return (multiplier, 0);
        }

        // Dividing a small component by scale first could erase it. Defer the power of two until
        // after multiplication and keep the multiplier below one to avoid overflow at the other end.
        var limitExponent = Math.ILogB(limit) + 1;
        var scaleExponent = Math.ILogB(scale);
        multiplier = Math.ScaleB(limit, -limitExponent) / Math.ScaleB(scale, -scaleExponent) / length;
        return (multiplier, limitExponent - scaleExponent);
    }

    // Keep subnormal terms in the normal range until a moment is ready to round.
    private const double MomentScale = 1L << 54;

    private static double AdamMean(double previous, double g, double oldWeight, double newFraction)
    {
        if (double.IsNegative(previous) == double.IsNegative(g))
        {
            // Interpolate from the more heavily weighted endpoint.
            return oldWeight < 1
                ? Math.FusedMultiplyAdd(previous - g, oldWeight * newFraction, g)
                : Math.FusedMultiplyAdd(g - previous, newFraction, previous);
        }

        // Let opposite signs cancel before normalizing. A spurious residue can
        // dominate a later step if the second moment decays faster than the first.
        var sum = Math.FusedMultiplyAdd(oldWeight, previous, g);
        if (double.IsInfinity(sum))
        {
            // Only the unnormalized sum overflowed. Each weighted term fits.
            return previous * (oldWeight * newFraction) + g * newFraction;
        }

        return double.IsSubnormal(sum)
            ? Math.FusedMultiplyAdd(oldWeight * MomentScale, previous, g * MomentScale) * newFraction / MomentScale
            : sum * newFraction;
    }

    private (double Mean, double Rms) AdamMoments(int i, double g, double oldWeight, double newFraction,
        double oldRoot, double newRoot)
    {
        var mean = AdamMean(_first[i], g, oldWeight, newFraction);

        // Retain sqrt(v-hat) so a square cannot overflow or underflow. Its exact value cannot exceed
        // the larger input magnitude, even when rounding the two square roots increases their norm.
        var oldPart = oldRoot * _rootMeanSquare[i];
        var newPart = newRoot * g;
        double rms;
        if (double.IsSubnormal(Math.Max(oldPart, Math.Abs(newPart))))
        {
            // Scale the weights to avoid overflowing a large input with a tiny weight.
            rms = double.Hypot((oldRoot * MomentScale) * _rootMeanSquare[i], (newRoot * MomentScale) * g) / MomentScale;
        }
        else
        {
            rms = double.Hypot(oldPart, newPart);
        }

        rms = Math.Min(rms, Math.Max(_rootMeanSquare[i], Math.Abs(g)));
        _nextFirst[i] = mean;
        _nextRootMeanSquare[i] = rms;
        return (mean, rms);
    }

    // The quotient can overflow or underflow even when the learning rate brings the step back into range.
    // Normalize each operand before division, then split the net exponent between the two factors so
    // the final multiply and subtraction still round just once.
    private static double ScaledAdamUpdate(double current, double rate, double mean, double rms, double epsilon)
    {
        var divisorExponent = Math.ILogB(Math.Max(rms, epsilon));
        var divisor = Math.ScaleB(rms, -divisorExponent) + Math.ScaleB(epsilon, -divisorExponent);
        var meanExponent = Math.ILogB(mean);
        var rateExponent = Math.ILogB(rate);
        var direction = Math.ScaleB(mean, -meanExponent) / divisor;
        var exponent = meanExponent - divisorExponent + rateExponent;
        var half = exponent / 2;
        return Math.FusedMultiplyAdd(-Math.ScaleB(rate, half - rateExponent),
            Math.ScaleB(direction, exponent - half), current);
    }

    // Keep the scale separate so clipping also works when the true norm exceeds double.MaxValue.
    private (double Scale, double Length) Measure(ReadOnlySpan<T> gradient)
    {
        double scale = 0;
        double sum = 0;
        var index = 0;
        foreach (var block in _blocks)
        {
            var end = index + block.Length;
            for (; index < end; index++)
            {
                var magnitude = Math.Abs(double.CreateChecked(gradient[index]));
                if (!double.IsFinite(magnitude))
                {
                    throw new ArgumentException("All gradient entries must be finite.", nameof(gradient));
                }

                if (block.Frozen || magnitude == 0)
                {
                    continue;
                }

                if (magnitude > scale)
                {
                    var ratio = scale / magnitude;
                    sum = 1 + sum * ratio * ratio;
                    scale = magnitude;
                }
                else
                {
                    var ratio = magnitude / scale;
                    sum += ratio * ratio;
                }
            }
        }

        return (scale, Math.Sqrt(sum));
    }
}
