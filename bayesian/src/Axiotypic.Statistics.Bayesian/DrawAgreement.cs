// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Compares two calculations of the same quantities in every draw, without keeping the draws.</summary>
/// <remarks>
/// The largest difference of a quantity can be a thousandth of its posterior standard deviation. A quantity with the same value
/// in every draw has a standard deviation of zero, so its limit comes from the size of its terms.
/// </remarks>
internal sealed class DrawAgreement(int count)
{
    private const double LargestPartOfDeviation = 1e-3;

    // Rounding alone can give equal draws a standard deviation of this part of their terms.
    private const double RoundedDeviation = 1e-12;

    // About 16 times the most that one conversion to 4 bytes changes a number. Rounding in 8 bytes is far less.
    private const double RoundedTerms = 1e-6;

    private readonly Quantity[] _quantities = new Quantity[count];
    private int _draw;
    private double _weight;
    private double _total;

    /// <summary>Starts the next draw. Compare every quantity once in each draw.</summary>
    public void Start(int draw, double weight)
    {
        (_draw, _weight) = (draw, weight);
        _total += weight;
    }

    /// <summary>Compares one quantity, and returns whether this is its largest difference so far.</summary>
    /// <remarks>If it is, give the size of the terms to <see cref="SetSize"/>.</remarks>
    public bool Compare(int index, double expected, double actual)
    {
        ref var quantity = ref _quantities[index];
        var change = expected - quantity.Mean;
        quantity.Mean += change * (_weight / _total);
        quantity.Squares += _weight * change * (expected - quantity.Mean);
        var difference = Math.Abs(expected - actual);
        // This also finds NaN, which no number is above.
        if (difference <= quantity.Difference)
        {
            return false;
        }

        (quantity.Difference, quantity.Draw) = (double.IsNaN(difference) ? double.PositiveInfinity : difference, _draw);
        return true;
    }

    /// <summary>Records the sum of the sizes of the terms of a quantity in the current draw.</summary>
    public void SetSize(int index, double size) => _quantities[index].Size = size;

    /// <summary>Finds the first quantity with a difference above its limit, or null for none.</summary>
    public Failure? FindFailure()
    {
        for (var i = 0; i < _quantities.Length; i++)
        {
            var (difference, size) = (_quantities[i].Difference, _quantities[i].Size);
            var deviation = Math.Sqrt(_quantities[i].Squares / _total);
            var limit = deviation <= RoundedDeviation * size ? RoundedTerms * size : LargestPartOfDeviation * deviation;
            if (!(difference <= limit))
            {
                return new Failure(i, _quantities[i].Draw, difference, limit);
            }
        }

        return null;
    }

    internal readonly record struct Failure(int Index, int Draw, double Difference, double Limit);

    private struct Quantity
    {
        public double Mean;
        public double Squares;
        public double Difference;
        public double Size;
        public int Draw;
    }
}
