// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Checks the arguments that planned tests share, and searches for a size.</summary>
internal static class PlannedStudy
{
    /// <summary>The largest size that a search considers if the caller does not say.</summary>
    public const int DefaultLargestSize = 1_000_000;

    public static void ValidateLevel(double level)
    {
        // With one degree of freedom, a t-test at a smaller level would need an effect beyond the range of its distribution.
        if (level is not (>= 1e-12 and < 0.5))
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "The level must be at least 1e-12 and below 0.5.");
        }
    }

    public static void ValidateTarget(double target, double lowest)
    {
        if (!(target > lowest && target < 1.0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(target), target, $"The target must be above {lowest.ToString(CultureInfo.InvariantCulture)} and below one.");
        }
    }

    public static PlannedSizeStatus GetStatus(int? size, bool isReachable)
    {
        return size is not null ? PlannedSizeStatus.Found
            : isReachable ? PlannedSizeStatus.LargestSizeTooSmall
            : PlannedSizeStatus.OutOfReach;
    }

    public static void ValidatePositive(double value, string name)
    {
        if (!(value > 0.0 && double.IsFinite(value)))
        {
            throw new ArgumentOutOfRangeException(name, value, "The value must be positive and finite.");
        }
    }

    /// <summary>
    /// Finds the first size at which a probability that rises with the size reaches the target. If none does, gives the
    /// probability at the largest one.
    /// </summary>
    public static (int? Size, double Probability) Search(
        double target, bool isReachable, Func<int, double> getProbability, int smallestSize, int largestSize)
    {
        var (low, high) = (smallestSize - 1, smallestSize);
        var probability = getProbability(isReachable ? high : largestSize);

        while (isReachable && probability < target && high < largestSize)
        {
            low = high;
            high = (int)Math.Min(largestSize, 2L * high);
            probability = getProbability(high);
        }

        if (!isReachable || probability < target)
        {
            return (null, probability);
        }

        while (high - low > 1)
        {
            var middle = low + ((high - low) / 2);
            var atMiddle = getProbability(middle);
            if (atMiddle >= target)
            {
                (high, probability) = (middle, atMiddle);
            }
            else
            {
                low = middle;
            }
        }

        return (high, probability);
    }
}
