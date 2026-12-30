// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>The likelihood of the counts of one profile, and its derivatives by the logits.</summary>
internal static class MultinomialRow
{
    /// <summary>Writes the probabilities of the classes and their logs. Only differences between the logits matter.</summary>
    /// <remarks>A probability can round to zero, but its log stays finite. No logit is too large.</remarks>
    internal static void Normalize(ReadOnlySpan<double> logits, Span<double> probabilities, Span<double> logs)
    {
        var largest = 0;
        for (var k = 1; k < logits.Length; k++)
        {
            if (logits[k] > logits[largest])
                largest = k;
        }

        // Leave the largest term out of the sum, so that a class with a probability near one keeps the small ones.
        var others = 0.0;
        for (var k = 0; k < logits.Length; k++)
        {
            probabilities[k] = k == largest ? 1 : Math.Exp(logits[k] - logits[largest]);
            if (k != largest)
                others += probabilities[k];
        }

        var correction = double.LogP1(others);
        for (var k = 0; k < logits.Length; k++)
        {
            probabilities[k] /= 1 + others;
            logs[k] = logits[k] - logits[largest] - correction;
        }
    }

    /// <summary>Writes the observed less the expected count of each class, which is the score by its logit.</summary>
    /// <remarks>
    /// This is the sum of y[k] p[l] - y[l] p[k] over the other classes l. It keeps its digits when p[k] is near one, unlike
    /// y[k] - n p[k].
    /// </remarks>
    internal static void Score(ReadOnlySpan<int> counts, ReadOnlySpan<double> probabilities, Span<double> score)
    {
        for (var k = 0; k < score.Length; k++)
        {
            double gained = 0, lost = 0;
            for (var l = 0; l < score.Length; l++)
            {
                if (l != k)
                {
                    gained += probabilities[l];
                    lost += counts[l];
                }
            }

            score[k] = (counts[k] * gained) - (lost * probabilities[k]);
        }
    }

    /// <summary>Gets the deviance, which is twice the sum of y log(y / m) + m - y for the expected counts m.</summary>
    internal static double Deviance(ReadOnlySpan<int> counts, int trials, ReadOnlySpan<double> probabilities,
        ReadOnlySpan<double> logs)
    {
        var sum = 0.0;
        for (var k = 0; k < counts.Length; k++)
        {
            double count = counts[k];
            var mean = trials * probabilities[k];
            // With no count the term is m. Near m = y the two parts cancel, so use the relative difference.
            var change = (mean - count) / count;
            sum += count == 0 ? mean
                : Math.Abs(change) > 0.1 ? (count * (Math.Log(count / trials) - logs[k])) + (mean - count)
                : count * RelativeLoss(change);
        }

        return 2 * sum;
    }

    /// <summary>Gets c - log(1 + c), also for a small c, where the two parts cancel.</summary>
    internal static double RelativeLoss(double change) => Math.Abs(change) < 1e-5
        ? change * change * (0.5 - change / 3 + change * change / 4)
        : change - double.LogP1(change);
}
