// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.Numerics.RandomNumbers;

/// <summary>A small growth simulator, a design for its runs and the checks on that design and its splits.</summary>
internal static class GrowthStudy
{
    // The starting size and the capacity are in grams, the rate and the loss are per day, the lag is in days and the
    // temperature is in degrees Celsius.
    public static string[] Names { get; } = ["start", "rate", "capacity", "lag", "temperature", "loss", "day"];
    public static double[] Lower { get; } = [0.5, 0.2, 8, 0, 15, 0];
    public static double[] Upper { get; } = [1.5, 0.5, 12, 2, 25, 0.03];
    public static double[] Days { get; } = [2, 4, 6, 8, 10];

    /// <summary>The log of the size. Growth slows near the capacity and is fastest at 20 °C.</summary>
    public static double Simulate(ReadOnlySpan<double> input)
    {
        var (start, rate, capacity, lag, temperature, loss, day) =
            (input[0], input[1], input[2], input[3], input[4], input[5], input[6]);
        var warmth = (temperature - 20) / 12;
        var growth = rate * (1 - warmth * warmth) * (day - lag);
        return Math.Log(capacity / (1 + (capacity / start - 1) * Math.Exp(-growth))) - loss * day;
    }

    /// <summary>
    /// Cuts the range of each setting into as many equal strata as there are rows, and puts one point at random in each. A
    /// separate shuffle for each setting decides which strata meet in one row. Values are shares of each range.
    /// </summary>
    public static double[][] LatinHypercube(int rows, int settings, int seed)
    {
        var random = new Philox(seed);
        var design = new double[rows][];
        for (var row = 0; row < rows; row++)
        {
            design[row] = new double[settings];
        }

        for (var setting = 0; setting < settings; setting++)
        {
            int[] strata = [.. Enumerable.Range(0, rows)];
            random.Shuffle(strata.AsSpan());
            for (var row = 0; row < rows; row++)
            {
                design[row][setting] = (strata[row] + random.NextDouble()) / rows;
            }
        }

        return design;
    }

    /// <summary>Throws unless each stratum of each setting holds one row.</summary>
    public static void CheckStrata(double[][] design)
    {
        for (var setting = 0; setting < design[0].Length; setting++)
        {
            var strata = design.Select(row => (int)Math.Floor(row[setting] * design.Length)).Order();
            if (!strata.SequenceEqual(Enumerable.Range(0, design.Length)))
            {
                throw new InvalidOperationException($"The strata of {Names[setting]} do not hold one row each.");
            }
        }
    }

    /// <summary>One row for each day of each setting, in that order.</summary>
    public static double[][] Cross(double[][] design) =>
    [
        .. from row in design
           from day in Days
           select (double[])[.. row.Select((share, i) => Lower[i] + share * (Upper[i] - Lower[i])), day]
    ];

    public static Tensor<double> Matrix(double[][] rows) =>
        Tensor.Create<double>([.. rows.SelectMany(row => row)], [rows.Length, rows[0].Length]);

    /// <summary>Throws if a held-out group also has training rows, or if the scales are not from the training rows alone.</summary>
    public static void CheckHoldout(double[][] inputs, RowSplit split, double[] groups, FittedStandardizer scales)
    {
        var known = split.TrainingRows.Select(row => groups[row]).ToHashSet();
        foreach (var row in split.TestRows)
        {
            if (known.Contains(groups[row]))
            {
                throw new InvalidOperationException($"Group {groups[row]} is on both sides of the split.");
            }
        }

        var expected = Transforms.Standardize().Fit(Matrix([.. split.TrainingRows.Select(row => inputs[row])]));
        if (!scales.Means.SequenceEqual(expected.Means) || !scales.Scales.SequenceEqual(expected.Scales))
        {
            throw new InvalidOperationException("The scales use rows other than the training rows.");
        }
    }
}
