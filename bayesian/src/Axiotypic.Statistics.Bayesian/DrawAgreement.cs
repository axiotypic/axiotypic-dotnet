// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Compares two calculations of the same quantities in every draw, without keeping the draws.</summary>
/// <remarks>
/// The largest difference of a quantity can be a thousandth of its posterior standard deviation. A quantity with the same value
/// in every draw has no spread. Its limit is a millionth of the largest value in its column. The terms of a quantity can cancel
/// and be far larger than it is, so their size allows only for rounding in 8 bytes.
/// </remarks>
/// <param name="count">The number of quantities.</param>
/// <param name="columns">The number of columns. The quantities have the order of a matrix by rows.</param>
internal sealed class DrawAgreement(int count, int columns = 1)
{
    private const double LargestPartOfDeviation = 1e-3;

    // About 16 times the most that a conversion to 4 bytes changes a number.
    private const double LargestPartOfValue = 1e-6;

    // About 90 times the most that rounding in 8 bytes changes a number, because it happens once or twice for each term. It
    // can also give equal draws a small standard deviation.
    private const double RoundedPartOfTerms = 1e-14;

    private readonly Quantity[] _quantities = new Quantity[count];
    private int _draw;
    private double _previous;
    private double _total;
    private double _share;

    /// <summary>Starts the next draw. Compare every quantity once in each draw.</summary>
    public void Start(int draw, double weight)
    {
        (_draw, _previous) = (draw, _total);
        _total += weight;
        _share = weight / _total;
    }

    /// <summary>Compares one quantity, and returns whether this is its largest difference so far.</summary>
    /// <remarks>If it is, give the size of the terms to <see cref="SetSize"/>.</remarks>
    public bool Compare(int index, double expected, double actual)
    {
        ref var quantity = ref _quantities[index];
        var change = expected - quantity.Mean;
        quantity.Mean += change * _share;
        // No factor is negative. The product of the changes from the old and the new mean can be, because the new mean is rounded.
        quantity.Squares += change * change * _previous * _share;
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
        var largest = new double[columns];
        for (var i = 0; i < _quantities.Length; i++)
        {
            largest[i % columns] = Math.Max(largest[i % columns], Math.Abs(_quantities[i].Mean));
        }

        for (var i = 0; i < _quantities.Length; i++)
        {
            var difference = _quantities[i].Difference;
            var deviation = Math.Sqrt(_quantities[i].Squares / _total);
            var rounding = RoundedPartOfTerms * _quantities[i].Size;
            var limit = Math.Max(rounding,
                deviation <= rounding ? LargestPartOfValue * largest[i % columns] : LargestPartOfDeviation * deviation);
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
