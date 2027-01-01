// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The likelihood of one person's answers at any ability, with what the scores need from it.</summary>
/// <remarks>
/// Each answer has a signed slope s, which is the discrimination for a yes and its negative for a no. With
/// z = s(θ − b), the chance of the answer is 1 / (1 + e^−z), and the chance of the other answer is 1 / (1 + e^z).
/// </remarks>
internal sealed class AbilityLikelihood(int capacity)
{
    // Each factor is from 1 to 2, so the product of this many is far below the largest double.
    private const int FactorsPerLogarithm = 512;

    private readonly double[] _slopes = new double[capacity];
    private readonly double[] _difficulties = new double[capacity];

    /// <summary>Gets the number of answers.</summary>
    public int Count { get; private set; }

    /// <summary>Gets the discrimination of each item that was answered, with a minus sign if the answer is a no.</summary>
    public ReadOnlySpan<double> Slopes => _slopes.AsSpan(0, Count);

    /// <summary>Gets the difficulty of each item that was answered.</summary>
    public ReadOnlySpan<double> Difficulties => _difficulties.AsSpan(0, Count);

    /// <summary>Gets the number of answers that are a yes.</summary>
    public int YesCount { get; private set; }

    /// <summary>Gets the sum of the squares of the discriminations. Four times the information is never larger.</summary>
    public double SumOfSquares { get; private set; }

    /// <summary>Gets the largest discrimination, or 0 without answers.</summary>
    public double Steepest { get; private set; }

    /// <summary>Gets the smallest difficulty, or +∞ without answers.</summary>
    public double Easiest { get; private set; } = double.PositiveInfinity;

    /// <summary>Gets the largest difficulty, or −∞ without answers.</summary>
    public double Hardest { get; private set; } = double.NegativeInfinity;

    /// <summary>Gets whether some ability makes the answers most likely, so that the likelihood has a highest point.</summary>
    public bool HasPeak => YesCount > 0 && YesCount < Count;

    public void Clear()
    {
        Count = 0;
        YesCount = 0;
        SumOfSquares = 0;
        Steepest = 0;
        Easiest = double.PositiveInfinity;
        Hardest = double.NegativeInfinity;
    }

    public void Add(BankItem item, bool answer)
    {
        _slopes[Count] = answer ? item.Discrimination : -item.Discrimination;
        _difficulties[Count] = item.Difficulty;
        Count++;
        YesCount += answer ? 1 : 0;
        SumOfSquares += item.Discrimination * item.Discrimination;
        Steepest = Math.Max(Steepest, item.Discrimination);
        Easiest = Math.Min(Easiest, item.Difficulty);
        Hardest = Math.Max(Hardest, item.Difficulty);
    }

    /// <summary>
    /// Puts the answers in order of difficulty, then of discrimination, with each no before a yes. Then nothing that uses them
    /// depends on the order in which they came, and identical items follow each other.
    /// </summary>
    public void Sort()
    {
        var answers = new (double Difficulty, double Size, double Slope)[Count];
        for (var i = 0; i < Count; i++)
        {
            answers[i] = (_difficulties[i], Math.Abs(_slopes[i]), _slopes[i]);
        }

        Array.Sort(answers);
        for (var i = 0; i < Count; i++)
        {
            (_difficulties[i], _, _slopes[i]) = answers[i];
        }
    }

    /// <summary>Gets the logarithm of the likelihood.</summary>
    public double GetLogLikelihood(double ability)
    {
        // The log chance of an answer is min(z, 0) − log(1 + e^−|z|). One logarithm of a product replaces many.
        var slopes = _slopes.AsSpan(0, Count);
        var difficulties = _difficulties.AsSpan(0, Count);
        var sum = 0.0;
        while (slopes.Length > 0)
        {
            var length = Math.Min(slopes.Length, FactorsPerLogarithm);
            var product = 1.0;
            for (var i = 0; i < length; i++)
            {
                var z = slopes[i] * (ability - difficulties[i]);
                sum += Math.Min(z, 0);
                product *= 1 + Math.Exp(-Math.Abs(z));
            }

            sum -= Math.Log(product);
            slopes = slopes[length..];
            difficulties = difficulties[length..];
        }

        return sum;
    }

    /// <summary>Gets the slope of the log likelihood, which always falls as ability rises.</summary>
    public double GetSlope(double ability)
    {
        var sum = 0.0;
        for (var i = 0; i < Count; i++)
        {
            sum += _slopes[i] / (1 + Math.Exp(_slopes[i] * (ability - _difficulties[i])));
        }

        return sum;
    }

    /// <summary>
    /// Gets the logarithm of what raises the slope of the log likelihood over what lowers it. It has the sign of the slope,
    /// so its one zero is the highest point of the likelihood.
    /// </summary>
    /// <remarks>
    /// The slope is the sum of a(answer − chance of a yes). Far from its difficulty an item has a chance of almost 0 or 1,
    /// and rounding would lose the difference. So take each chance as exactly 1 above the difficulty and 0 below it, and
    /// add up those terms without rounding. They often cancel. What is left of each chance then decides the sign, even if
    /// it is too small for a double.
    /// </remarks>
    public double GetLogSlopeRatio(double ability)
    {
        var (sum, lost) = (0.0, 0.0);
        var (nearestBelow, nearestAbove) = (double.PositiveInfinity, double.PositiveInfinity);
        for (var i = 0; i < Count; i++)
        {
            var offset = ability - _difficulties[i];
            var distance = Math.Abs(_slopes[i] * offset);
            if (offset >= 0)
            {
                nearestBelow = Math.Min(nearestBelow, distance);
            }
            else
            {
                nearestAbove = Math.Min(nearestAbove, distance);
            }

            // Here a yes to an item above the ability, or a no to one below it, leaves its whole slope.
            if (offset >= 0 != _slopes[i] > 0)
            {
                var next = sum + _slopes[i];
                lost += Math.Abs(sum) >= Math.Abs(_slopes[i]) ? sum - next + _slopes[i] : _slopes[i] - next + sum;
                sum = next;
            }
        }

        // An item below the ability has a chance of a yes just under 1, which raises the slope. One above it lowers it.
        var (raising, lowering) = (0.0, 0.0);
        for (var i = 0; i < Count; i++)
        {
            var offset = ability - _difficulties[i];
            var distance = Math.Abs(_slopes[i] * offset);
            var size = Math.Abs(_slopes[i]) / (1 + Math.Exp(-distance));
            if (offset >= 0)
            {
                raising += size * Math.Exp(nearestBelow - distance);
            }
            else
            {
                lowering += size * Math.Exp(nearestAbove - distance);
            }
        }

        var whole = sum + lost;
        return GetLogSum(Math.Max(whole, 0), raising, nearestBelow) - GetLogSum(Math.Max(-whole, 0), lowering, nearestAbove);

        // The logarithm of whole + part · e^−nearest.
        static double GetLogSum(double whole, double part, double nearest) =>
            whole > 0 ? Math.Log(whole + part * Math.Exp(-nearest)) : Math.Log(part) - nearest;
    }

    /// <summary>
    /// Gets a step from an ability over which the information stays below a multiple of its value at the start.
    /// </summary>
    /// <remarks>
    /// The information of an item with discrimination a changes at most by the factor e^(ah) over a distance h. It grows at
    /// most e times over a step of one over the largest discrimination.
    /// </remarks>
    /// <param name="information">The information at the start.</param>
    /// <param name="multiple">What multiple of the information the second derivative can reach.</param>
    /// <param name="other">What else the second derivative can reach.</param>
    /// <returns>The step, as <see cref="PeakSearch"/> needs it.</returns>
    public double GetStep(double information, double multiple, double other) =>
        Math.Min(1 / Steepest, 0.5 / Math.Sqrt(Math.E * multiple * information + other));

    /// <summary>
    /// Gets a bound on the third derivative of the log likelihood, over any step from <see cref="GetStep"/>.
    /// </summary>
    /// <param name="information">The information at the start of the step.</param>
    public double GetLargestThirdDerivative(double information) => Math.E * Steepest * information;

    /// <summary>Gets the information, which is minus the second derivative of the log likelihood.</summary>
    public double GetInformation(double ability) => Math.Exp(GetLogInformation(ability).Value);

    /// <summary>Gets the logarithm of the information, which exists even if the information is too small for a double.</summary>
    /// <param name="ability">Where to work it out.</param>
    /// <param name="direction">
    /// With 0, the information at the ability itself. With 1, a bound for every larger ability, and with −1 for every
    /// smaller one. An item whose difficulty lies on that side then counts with the most information it can give.
    /// </param>
    /// <returns>The logarithm and its first two derivatives. The derivatives have no meaning for a bound.</returns>
    public (double Value, double Slope, double Curvature) GetLogInformation(double ability, int direction = 0)
    {
        var nearest = double.PositiveInfinity;
        for (var i = 0; i < Count; i++)
        {
            nearest = Math.Min(nearest, GetDistance(i, ability, direction));
        }

        var (sum, first, second) = (0.0, 0.0, 0.0);
        for (var i = 0; i < Count; i++)
        {
            var distance = GetDistance(i, ability, direction);
            var odds = Math.Exp(-distance);
            var part = _slopes[i] * _slopes[i] * Math.Exp(nearest - distance) / ((1 + odds) * (1 + odds));
            sum += part;

            // The logarithm of the information of one item has the slope −a·tanh(z/2) and the second derivative
            // −2a²·e^−z / (1 + e^−z)². Moving away from the difficulty loses information, on either side.
            var slope = -Math.CopySign(_slopes[i] * (1 - odds) / (1 + odds), ability - _difficulties[i]);
            first += part * slope;
            second += part * (slope * slope - 2 * _slopes[i] * _slopes[i] * odds / ((1 + odds) * (1 + odds)));
        }

        first /= sum;
        return (Math.Log(sum) - nearest, first, second / sum - first * first);
    }

    /// <summary>
    /// Gets a range that holds the highest point of the likelihood. At that point the average chance of a yes, weighted by
    /// discrimination, equals the same average of the answers. Some item is then at or above that chance and some item at
    /// or below it.
    /// </summary>
    public (double Lower, double Upper) GetPeakRange()
    {
        var (yes, no) = (0.0, 0.0);
        for (var i = 0; i < Count; i++)
        {
            yes += Math.Max(_slopes[i], 0);
            no -= Math.Min(_slopes[i], 0);
        }

        var logOdds = Math.Log(yes / no);
        var (lower, upper) = (double.PositiveInfinity, double.NegativeInfinity);
        for (var i = 0; i < Count; i++)
        {
            var ability = _difficulties[i] + logOdds / Math.Abs(_slopes[i]);
            lower = Math.Min(lower, ability);
            upper = Math.Max(upper, ability);
        }

        return (lower, upper);
    }

    /// <summary>Gets the size of the log odds, or 0 for an item that lies on the side a bound covers.</summary>
    private double GetDistance(int i, double ability, int direction)
    {
        var offset = ability - _difficulties[i];
        return offset * direction < 0 ? 0 : Math.Abs(_slopes[i] * offset);
    }
}
