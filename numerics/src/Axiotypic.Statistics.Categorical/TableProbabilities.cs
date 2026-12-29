// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Divides fitted counts by their sum over one axis.</summary>
internal static class TableProbabilities
{
    internal static double[] ForAllLevels(IReadOnlyList<TableAxis> axes, double[] means, TableAxis axis) =>
        Divide(axes, means, axis, null);

    internal static double[] ForEvent<T>(IReadOnlyList<TableAxis> axes, double[] means, TableAxis axis, T eventKey)
        where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(axis);
        ArgumentNullException.ThrowIfNull(eventKey);
        var level = axis.Levels<T>().IndexOf(eventKey);
        if (level < 0)
            throw new ArgumentException("The event is not a level of the selected axis.", nameof(eventKey));

        return Divide(axes, means, axis, level);
    }

    private static double[] Divide(IReadOnlyList<TableAxis> axes, double[] means, TableAxis axis, int? level)
    {
        ArgumentNullException.ThrowIfNull(axis);
        var stride = 1;
        var index = axes.Count - 1;
        while (index >= 0 && axes[index] != axis)
            stride *= axes[index--].LevelCount;
        if (index < 0)
            throw new ArgumentException("Use an axis of the fitted table.", nameof(axis));

        var size = axis.LevelCount;
        var output = new double[level is null ? means.Length : means.Length / size];
        for (var profile = 0; profile < means.Length / size; profile++)
        {
            var first = (profile / stride * size * stride) + profile % stride;
            var sum = 0.0;
            for (var k = 0; k < size; k++)
                sum += means[first + k * stride];

            if (level is int selected)
                output[profile] = means[first + selected * stride] / sum;
            else
            {
                for (var k = 0; k < size; k++)
                    output[first + k * stride] = means[first + k * stride] / sum;
            }
        }

        return output;
    }
}
