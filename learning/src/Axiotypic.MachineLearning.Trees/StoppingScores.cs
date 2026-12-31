// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

internal static class StoppingScores
{
    internal static ValidationScore[] Copy(IReadOnlyList<ValidationScore> scores)
    {
        ValidationScore[] watched = [.. scores];
        if (watched.Length == 0)
        {
            throw new ArgumentException("Supply at least one score.", nameof(scores));
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var score in watched)
        {
            if (score is null || !names.Add(score.Name))
            {
                throw new ArgumentException("Supply scores that have different names, and no null.", nameof(scores));
            }
        }

        return watched;
    }
}
