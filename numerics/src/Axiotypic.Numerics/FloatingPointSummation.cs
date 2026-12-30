// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

// Shared streaming state keeps span and enumerable compensation rules identical.
internal struct FloatingPointSummation<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly SummationCompensation _method;
    private readonly T[]? _partials;
    private ulong _count;
    private T _sum;
    private T _correction;
    private UnboundedSum<T> _unbounded;

    public FloatingPointSummation(SummationCompensation summation)
    {
        if ((uint)summation > (uint)SummationCompensation.KahanBabushkaNeumaier)
        {
            throw new ArgumentOutOfRangeException(nameof(summation), summation, "The summation method is unknown.");
        }
        _method = summation;
        _partials = summation == SummationCompensation.Pairwise ? new T[64] : null;
        _count = 0;
        _sum = T.Zero;
        _correction = T.Zero;
    }

    public void Add(T value)
    {
        if (_partials is not null)
        {
            if (_count == ulong.MaxValue)
            {
                throw new OverflowException("The sequence contains too many values.");
            }
            _unbounded.Add(value);
            var occupied = _count;
            var level = 0;
            while ((occupied & 1) != 0)
            {
                value = checked(_partials[level] + value);
                occupied >>= 1;
                level++;
            }
            _partials[level] = value;
            _count = checked(_count + 1);
            return;
        }

        if (_method == SummationCompensation.None)
        {
            _sum = checked(_sum + value);
            return;
        }

        if (_method == SummationCompensation.KahanBabushka)
        {
            var adjusted = value - _correction;
            var next = checked(_sum + adjusted);
            _correction = T.IsFinite(next) ? (next - _sum) - adjusted : T.Zero;
            _sum = next;
            return;
        }

        AddNeumaier(ref _sum, ref _correction, value);
    }

    internal static void AddNeumaier(ref T sum, ref T correction, T value)
    {
        var next = checked(sum + value);
        // Compensation would subtract infinity from itself and turn a lone infinity into NaN.
        correction = T.IsFinite(next) ? correction + RoundingError(sum, value, next) : T.Zero;
        sum = next;
    }

    /// <summary>Gets a + b less its rounded value, exactly, when nothing overflows.</summary>
    public static T RoundingError(T a, T b, T sum)
        => T.Abs(a) >= T.Abs(b) ? (a - sum) + b : (b - sum) + a;

    public readonly T GetSum()
    {
        if (_partials is null)
        {
            return _method == SummationCompensation.KahanBabushkaNeumaier ? _sum + _correction : _sum;
        }
        var result = T.Zero;
        for (var level = _partials.Length - 1; level >= 0; level--)
        {
            if ((_count & (1UL << level)) != 0)
            {
                result = checked(result + _partials[level]);
            }
        }
        // A block can overflow although the sum fits. Two that overflow in opposite directions give NaN, which can mean
        // that a value is missing.
        return T.IsFinite(result) ? result : _unbounded.Total;
    }
}

// Callers that always use Neumaier compensation need only two values to copy a running sum.
internal struct NeumaierSum<T>() where T : struct, IFloatingPointIeee754<T>
{
    private T _sum = T.Zero;
    private T _correction = T.Zero;

    public void Add(T value) => FloatingPointSummation<T>.AddNeumaier(ref _sum, ref _correction, value);

    public readonly T GetSum() => _sum + _correction;
}
