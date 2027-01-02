// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics.Optimization;

/// <summary>Batch losses and their gradients with respect to predictions or logits.</summary>
/// <remarks>
/// Use finite float or double inputs. Generic code can check <see cref="IsSupported{T}"/> first. Each call accumulates the loss in double precision.
/// The gradient must have the exact input shape and may replace the predictions or logits in place.
/// All other overlap with the output is invalid. An out-of-range loss returns positive infinity.
/// </remarks>
public static class Losses
{
    /// <summary>Returns whether every loss in this class accepts <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">The type of the predictions or logits and of the gradient.</typeparam>
    /// <returns>True for float and double. For any other type, each loss throws
    /// <see cref="NotSupportedException"/>.</returns>
    /// <remarks>The answer covers only these losses. Other operations can support other types.</remarks>
    public static bool IsSupported<T>() where T : struct, IFloatingPointIeee754<T> =>
        typeof(T) == typeof(double) || typeof(T) == typeof(float);

    /// <summary>Returns half the squared error and writes the scaled residuals, prediction minus target.</summary>
    /// <exception cref="ArgumentException">
    /// There is no observation, an input is not finite, the lengths differ, or the storage overlaps in a way
    /// that is not allowed.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The reduction is not defined.</exception>
    /// <exception cref="NotSupportedException">The type is not float or double.</exception>
    /// <exception cref="OverflowException">A gradient is outside the range of the output type.</exception>
    public static double HalfSquaredError<T>(ReadOnlySpan<T> predictions, ReadOnlySpan<T> targets,
        Span<T> gradient, LossReduction reduction = LossReduction.Mean) where T : struct, IFloatingPointIeee754<T>
    {
        var divisor = Divisor<T>(predictions.Length, reduction, nameof(predictions));
        ValidateOutput(predictions, gradient);
        if (targets.Length != predictions.Length || targets.Overlaps(gradient))
        {
            throw new ArgumentException("Supply one disjoint target per prediction.", nameof(targets));
        }

        double maximum = 0;
        for (var i = 0; i < predictions.Length; i++)
        {
            RequireFinite(predictions[i], nameof(predictions));
            RequireFinite(targets[i], nameof(targets));
            maximum = Math.Max(maximum, Math.Abs(double.CreateChecked(predictions[i]) - double.CreateChecked(targets[i])));
        }

        if (divisor == 1 && !T.IsFinite(T.CreateTruncating(maximum)))
        {
            throw new OverflowException("A residual exceeds the gradient range.");
        }

        // Normalize extreme residuals before squaring. A difference beyond double range still
        // has a representable mean derivative for a batch of at least two observations.
        var scale = maximum > 0 && double.IsFinite(maximum) ? Math.ScaleB(1, Math.ILogB(maximum)) : 1;
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var i = 0; i < predictions.Length; i++)
        {
            var prediction = double.CreateChecked(predictions[i]);
            var target = double.CreateChecked(targets[i]);
            var residual = prediction - target;
            var normalized = residual / scale;
            sum.Add(normalized * normalized);
            gradient[i] = T.CreateChecked(double.IsFinite(residual)
                ? residual / divisor
                : prediction / divisor - target / divisor);
        }

        return scale * (scale * (0.5 * sum.GetSum() / divisor));
    }

    /// <summary>Returns binary cross-entropy for labels 0 or 1 and writes the scaled sigmoid residuals.</summary>
    /// <exception cref="ArgumentException">
    /// There is no observation, a logit is not finite, the lengths differ, or the storage overlaps in a way
    /// that is not allowed.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A label is not 0 or 1, or the reduction is not defined.
    /// </exception>
    /// <exception cref="NotSupportedException">The type is not float or double.</exception>
    public static double BinaryCrossEntropyFromLogits<T>(ReadOnlySpan<T> logits, ReadOnlySpan<int> labels,
        Span<T> gradient, LossReduction reduction = LossReduction.Mean) where T : struct, IFloatingPointIeee754<T>
    {
        var divisor = Divisor<T>(logits.Length, reduction, nameof(logits));
        ValidateOutput(logits, gradient);
        ValidateLabels(labels, logits.Length, 2);
        MatrixOutput.Disjoint(new ReadOnlyTensorSpan<int>(labels, [labels.Length, 1]), gradient);
        foreach (var logit in logits)
        {
            RequireFinite(logit, nameof(logits));
        }

        var loss = new CrossEntropySum();
        for (var i = 0; i < logits.Length; i++)
        {
            var x = double.CreateChecked(logits[i]);
            var margin = labels[i] == 1 ? x : -x;
            var tail = ScaledExp(-Math.Abs(margin));
            if (margin < 0)
            {
                loss.AddGap(-margin);
            }

            loss.AddLogOnePlus(tail);
            // Computing sigmoid(x) - 1 directly loses the tail of a confident prediction.
            var error = (margin >= 0 ? tail : TailScale) / divisor / (TailScale + tail);
            gradient[i] = T.CreateChecked(labels[i] == 1 ? -error : error);
        }

        return loss.Reduce(divisor);
    }

    /// <summary>Returns cross-entropy for [observations, classes] logits and writes scaled softmax residuals.</summary>
    /// <remarks>Supply one zero-based label per row. At least two classes are required.</remarks>
    /// <exception cref="ArgumentException">
    /// There is no observation or only one class, a logit is not finite, the shapes differ, or the storage overlaps
    /// in a way that is not allowed.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A label is outside the class range, or the reduction is not defined.
    /// </exception>
    /// <exception cref="NotSupportedException">The type is not float or double.</exception>
    public static double CrossEntropyFromLogits<T>(in ReadOnlyTensorSpan<T> logits, ReadOnlySpan<int> labels,
        in TensorSpan<T> gradient, LossReduction reduction = LossReduction.Mean) where T : struct, IFloatingPointIeee754<T>
    {
        var (rows, classes) = TensorViews.Dimensions(logits);
        var divisor = Divisor<T>(rows, reduction, nameof(logits));
        if (classes < 2)
        {
            throw new ArgumentException("Supply at least two classes.", nameof(logits));
        }

        MatrixOutput.Validate(gradient, rows, classes);
        if (!MatrixOutput.Identical(logits, gradient))
        {
            MatrixOutput.Disjoint(logits, gradient);
        }

        ValidateLabels(labels, rows, classes);
        MatrixOutput.Disjoint(new ReadOnlyTensorSpan<int>(labels, [rows, 1]), gradient);
        using var lanes = new MatrixLanes<T>(logits, reread: true);
        for (var i = 0; i < rows; i++)
        {
            foreach (var logit in lanes.Get(i))
            {
                RequireFinite(logit, nameof(logits));
            }
        }

        using var buffer = new PooledBuffer<double>(classes);
        var weights = buffer.Values;
        var loss = new CrossEntropySum();
        for (var i = 0; i < rows; i++)
        {
            var row = lanes.Get(i);
            var label = labels[i];
            var pivot = 0;
            for (var j = 1; j < classes; j++)
            {
                if (row[j] > row[pivot])
                {
                    pivot = j;
                }
            }

            // Keep the leading 1 separate so both log(1 + tail) and the winning class
            // derivative retain small nonzero contributions even when 1 + tail rounds to 1.
            var maximum = double.CreateChecked(row[pivot]);
            var others = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
            for (var j = 0; j < classes; j++)
            {
                if (j != pivot)
                {
                    weights[j] = ScaledExp(double.CreateChecked(row[j]) - maximum);
                    others.Add(weights[j]);
                }
            }

            var tail = others.GetSum();
            var target = double.CreateChecked(row[label]);
            var gap = maximum - target;
            if (double.IsFinite(gap))
            {
                loss.AddGap(gap);
            }
            else
            {
                // The gap can overflow before the batch mean brings it back into range.
                loss.AddGap(maximum);
                loss.AddGap(-target);
            }

            loss.AddLogOnePlus(tail);
            var denominator = TailScale + tail;
            weights[pivot] = TailScale;
            // The gradient can replace this row of logits, so read nothing more from it.
            for (var j = 0; j < classes; j++)
            {
                var error = j == label ? (j == pivot ? -tail : weights[j] - denominator) : weights[j];
                gradient[i, j] = T.CreateChecked(error / divisor / denominator);
            }
        }

        return loss.Reduce(divisor);
    }

    private static int Divisor<T>(int count, LossReduction reduction, string name)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (!IsSupported<T>())
        {
            throw new NotSupportedException("Use float or double scores.");
        }

        if (count == 0)
        {
            throw new ArgumentException("Supply at least one observation.", name);
        }

        return reduction switch
        {
            LossReduction.Mean => count,
            LossReduction.Sum => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(reduction)),
        };
    }

    private static void RequireFinite<T>(T value, string name) where T : IFloatingPointIeee754<T>
    {
        if (!T.IsFinite(value))
        {
            throw new ArgumentException("Every input must be finite.", name);
        }
    }

    private static void ValidateOutput<T>(ReadOnlySpan<T> input, Span<T> gradient)
    {
        if (input.Length != gradient.Length || (input.Overlaps(gradient, out var offset) && offset != 0))
        {
            throw new ArgumentException("Supply one derivative per score, disjoint or exactly in place.", nameof(gradient));
        }
    }

    private static void ValidateLabels(ReadOnlySpan<int> labels, int count, int classes)
    {
        if (labels.Length != count)
        {
            throw new ArgumentException("Supply one label per observation.", nameof(labels));
        }

        foreach (var label in labels)
        {
            if (label < 0 || label >= classes)
            {
                throw new ArgumentOutOfRangeException(nameof(labels), "A label is outside the class range.");
            }
        }
    }

    // Keep the smallest double probabilities in the normal range through summation and
    // mean reduction. Inputs are nonpositive, so the scaled exponentials cannot overflow.
    private const double TailScale = 1L << 60;

    private static double ScaledExp(double x)
    {
        if (x >= -700)
        {
            return TailScale * Math.Exp(x);
        }

        // Applying the scale after exp(x) would already have lost subnormal precision.
        var root = Math.Exp(0.5 * x);
        return (TailScale * root) * root;
    }

    private struct CrossEntropySum()
    {
        private FloatingPointSummation<double> _sum = new(SummationCompensation.KahanBabushkaNeumaier);
        private double _scale = TailScale;

        internal void AddLogOnePlus(double scaledTail)
        {
            // Below 2^-60, log(1 + t) rounds to t. Keep the scale through the batch sum.
            _sum.Add(scaledTail < 1 && _scale == TailScale
                ? scaledTail
                : GammaFunctions.LogOnePlus(scaledTail / TailScale) * _scale);
        }

        internal void AddGap(double value)
        {
            // A finite mean need not have a finite sum. For a huge gap, switch scales
            // once to reserve room for two finite logits per row and up to int.MaxValue rows.
            const double headroom = 1L << 32;
            if (value > double.MaxValue / headroom / TailScale && _scale == TailScale)
            {
                _scale = 1 / headroom;
                var previous = _sum.GetSum() / TailScale;
                _sum = new(SummationCompensation.KahanBabushkaNeumaier);
                _sum.Add(previous * _scale);
            }

            _sum.Add(value * _scale);
        }

        internal readonly double Reduce(int divisor) => _sum.GetSum() / divisor / _scale;
    }
}
