// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>Writes and reads the ridge step of a saved pipeline.</summary>
/// <remarks>
/// A model that has solved every coefficient exactly saves the solution. One that has not saves the sums that a later
/// query may need. A wide model can save both. Solving first could take very long for a wide model, because the exact numbers grow with its width.
/// </remarks>
internal static class RidgeFormat
{
    // The bits of every sum have positions between these two bounds. The widest are the centered products, which add
    // up terms D (Σx) (Σz) and W Σxz. Finite inputs give terms from 2^-4296 up to 2^4191.
    private const int SumBits = 4352;

    // Weights add two factors to those terms, D (Σwx) (Σwz) and W Σwxz, so they go from 2^-6444 up to 2^6240.
    private const int WeightedSumBits = 6528;

    // A solution divides minors of the normal equations. With weights, each row of a minor adds at most 26,000 bit
    // positions, and the constant terms add fewer than 15,000, so no fit can exceed this many for each coefficient.
    // Without weights the numbers are 17,000 and 10,000. A solution does not say whether its fit had weights.
    private const int SolutionBits = 30_000;

    // A shift is an int. No fit has enough features to reach this.
    private const int LargestSolutionBits = 1 << 30;

    // A fit fails unless every quotient rounds to a finite double. The first value that rounds to infinity is
    // (2^54 - 1) 2^970, halfway between the largest double and 2^1024. There is no such bound for small quotients: a
    // valid system can have the solution 1, 2^-k, 2^-2k and so on for any number of features.
    private const long OverflowSignificand = (1L << 54) - 1;
    private const int OverflowExponent = 970;

    public static void Write(StepWriter writer, RidgeRegressionModel model)
    {
        var json = writer.Json;
        SavedJson.WriteFiniteNumber(json, "penalty", model.Penalty);
        json.WriteBoolean("penalizeIntercept", model.PenalizeIntercept);
        if (model.Coefficients is not { } coefficients)
        {
            SavedJson.WriteFiniteNumber(json, "mean", model.Intercept);
            return;
        }

        // Another thread can finish a solve at any time. Read the state once.
        var snapshot = coefficients.TakeSnapshot();
        writer.WriteArray("coefficients", "coefficients", snapshot.Coefficients);
        json.WriteBoolean("fastPath", snapshot.FastPath);
        json.WriteBoolean("interceptResolved", snapshot.InterceptResolved);
        if (snapshot.Solution is { } solution)
        {
            json.WriteStartObject("solution");
            WriteSolution(writer, solution);
            json.WriteEndObject();
        }

        if (snapshot.Statistics is { } statistics)
        {
            json.WriteStartObject("sums");
            WriteStatistics(writer, statistics);
            json.WriteEndObject();
        }
    }

    public static RidgeRegressionModel Read(SavedFile file, SavedField step, int features, int version)
    {
        step.CheckObject("kind", "penalty", "penalizeIntercept", "mean", "coefficients", "fastPath", "interceptResolved",
            "solution", "sums");
        var penalty = step.Required("penalty").FiniteNumber();
        if (penalty <= 0)
        {
            throw step.Required("penalty").Invalid("a positive number");
        }

        var penalizeIntercept = step.Required("penalizeIntercept").Boolean();
        if (step.Optional("mean") is { } mean)
        {
            // Only a free intercept over constant features gives this model.
            step.CheckObject("kind", "penalty", "penalizeIntercept", "mean");
            return penalizeIntercept
                ? throw step.Required("penalizeIntercept").Invalid("false beside a mean")
                : new RidgeRegressionModel(mean.FiniteNumber(), penalty, features);
        }

        var count = PipelineFormat.CoefficientCount(step, features);
        var coefficients = PipelineFormat.Finite(file, step.Required("coefficients"), count);
        var solution = step.Optional("solution") is { } exact ? ReadSolution(file, exact, count) : null;
        var statistics = step.Optional("sums") is { } sums
            ? ReadStatistics(file, sums, features, penalty, penalizeIntercept, version) : null;
        if (solution is null && statistics is null)
        {
            _ = step.Required("sums");
        }

        var snapshot = new RidgeCoefficients.Snapshot(coefficients, step.Required("fastPath").Boolean(),
            step.Required("interceptResolved").Boolean(), solution, statistics);
        return new RidgeRegressionModel(new RidgeCoefficients(snapshot), penalty, penalizeIntercept);
    }

    // Write each fraction as n 2^e / d with n and d odd. Slopes from one block share a denominator, so save each once.
    private static void WriteSolution(StepWriter writer,
        (ExactProductSum Numerator, ExactProductSum Denominator)[] solution)
    {
        var numerators = new BigInteger[solution.Length];
        var exponents = new int[solution.Length];
        var positions = new int[solution.Length];
        var denominators = new Dictionary<BigInteger, int>();
        for (var i = 0; i < solution.Length; i++)
        {
            var (numerator, exponent) = solution[i].Numerator.GetOddPart();
            var (denominator, shift) = solution[i].Denominator.GetOddPart();
            numerators[i] = denominator.Sign < 0 ? -numerator : numerator;
            exponents[i] = numerator.IsZero ? 0 : exponent - shift;
            denominator = BigInteger.Abs(denominator);
            if (!denominators.TryGetValue(denominator, out positions[i]))
            {
                positions[i] = denominators.Count;
                denominators.Add(denominator, positions[i]);
            }
        }

        SavedIntegers.Write(writer, "numerators", "solution.numerators", numerators);
        writer.WriteArray("exponents", "solution.exponents", exponents);
        SavedIntegers.Write(writer, "denominators", "solution.denominators",
            [.. denominators.OrderBy(pair => pair.Value).Select(pair => pair.Key)]);
        writer.WriteArray("denominatorOf", "solution.denominatorOf", positions);
    }

    private static (ExactProductSum Numerator, ExactProductSum Denominator)[] ReadSolution(SavedFile file,
        SavedField field, int count)
    {
        field.CheckObject("numerators", "exponents", "denominators", "denominatorOf");
        var bits = Math.Min((long)SolutionBits * count, LargestSolutionBits);
        var numerators = SavedIntegers.ReadScaled(file, field.Required("numerators"), field.Required("exponents"), count, bits);
        var positions = file.Values<int>(field.Required("denominatorOf"), count).Span;
        var denominators = SavedIntegers.Read(file, field.Required("denominators"), count: null, bits);
        if (denominators.Length > count || positions.ContainsAnyExceptInRange(0, denominators.Length - 1))
        {
            throw SavedFileError.Load(SavedFileError.DimensionMismatch,
                $"The denominators at {field.Path} do not match the coefficients.");
        }

        if (Array.Exists(denominators, value => value.Sign <= 0 || value.IsEven))
        {
            throw field.Required("denominators").Invalid("positive odd integers");
        }

        var bounds = Array.ConvertAll(denominators, value => value * OverflowSignificand);
        var solution = new (ExactProductSum, ExactProductSum)[count];
        for (var i = 0; i < count; i++)
        {
            var (numerator, denominator) = (numerators[i], ExactProductSum.FromFixedPoint(denominators[positions[i]], 0));
            if (Overflows(numerator, denominator, bounds[positions[i]]))
            {
                throw SavedFileError.Load(SavedFileError.LimitExceeded, $"A quotient at {field.Path} is too large.");
            }

            solution[i] = (numerator, denominator);
        }

        return solution;
    }

    // Compare n 2^e with b 2^970, where b is (2^54 - 1) d. Shift only b, which gives it about the length of n, so
    // that many coefficients can share a long denominator at little cost. A right shift drops a nonzero part of the odd b.
    private static bool Overflows(ExactProductSum numerator, ExactProductSum denominator, BigInteger bound)
    {
        var difference = numerator.Sign == 0 ? int.MinValue : numerator.MagnitudeExponent - denominator.MagnitudeExponent;
        if (difference is < 1023 or > 1024)
        {
            return difference > 1024;
        }

        var (odd, exponent) = numerator.GetOddPart();
        odd = BigInteger.Abs(odd);
        var shift = exponent - OverflowExponent;
        return shift > 0 ? odd > bound >> shift : odd >= bound << -shift;
    }

    // One list holds Σy, then Σx and the centered cross product with y for each group, then the products of the columns
    // by row of the upper triangle. A fit with weights adds Σw.
    private static void WriteStatistics(StepWriter writer, RidgeStatistics statistics)
    {
        var groups = statistics.Groups;
        writer.Json.WriteNumber("observations", statistics.Observations);
        if (statistics.TotalWeight is not null)
        {
            writer.Json.WriteBoolean("weighted", true);
        }

        if (groups.Representatives is { } representatives)
        {
            writer.WriteArray("groups", "sums.groups", groups.Groups.ToArray());
            writer.WriteArray("representatives", "sums.representatives", representatives);
        }

        writer.WriteOptional("references", "sums.references", groups.References);

        // Standardized constant columns are all zero and have no effect.
        writer.WriteOptional("constants", "sums.constants",
            groups.Constants is { } constants && constants.AsSpan().ContainsAnyExcept(0) ? constants : null);
        var weighted = statistics.TotalWeight is not null;
        if (SumCount(groups.Count, weighted) > Array.MaxLength)
        {
            throw SavedFileError.Save(SavedFileError.LimitExceeded, "The ridge step has too many sums.");
        }

        var count = (int)SumCount(groups.Count, weighted);
        var values = new BigInteger[count];
        var exponents = new int[count];
        var next = 0;
        Add([statistics.SumY]);
        Add(statistics.Sums);
        Add(statistics.Crosses);
        foreach (var row in statistics.Products)
        {
            Add(row);
        }

        if (statistics.TotalWeight is { } total)
        {
            Add([total]);
        }

        SavedIntegers.Write(writer, "values", "sums.values", values);
        writer.WriteArray("exponents", "sums.exponents", exponents);

        void Add(ReadOnlySpan<ExactProductSum> sums)
        {
            foreach (var sum in sums)
            {
                (values[next], exponents[next]) = sum.GetOddPart();
                next++;
            }
        }
    }

    private static RidgeStatistics ReadStatistics(SavedFile file, SavedField field, int features, double penalty,
        bool penalizeIntercept, int version)
    {
        string[] added = version >= 2 ? ["weighted"] : [];
        field.CheckObject(["observations", "groups", "representatives", "references", "constants", "values", "exponents",
            .. added]);
        var observations = field.Required("observations").Integer<int>();
        if (observations < 1)
        {
            throw field.Required("observations").Invalid("a positive number");
        }

        var weighted = field.Optional("weighted") is not null;
        if (weighted && !field.Required("weighted").Boolean())
        {
            throw field.Required("weighted").Invalid("true, or no such field");
        }

        var columns = ReadColumns(file, field, features, penalizeIntercept);
        var count = columns.Count;
        if (SumCount(count, weighted) > Array.MaxLength)
        {
            throw SavedFileError.Load(SavedFileError.LimitExceeded, $"There are too many features at {field.Path}.");
        }

        var values = SavedIntegers.ReadScaled(file, field.Required("values"), field.Required("exponents"),
            (int)SumCount(count, weighted), weighted ? WeightedSumBits : SumBits);
        if (weighted && values[^1].Sign <= 0)
        {
            throw field.Required("values").Invalid("a positive total weight");
        }

        var products = new ExactProductSum[count][];
        var start = 1 + 2 * count;
        for (var i = 0; i < count; i++)
        {
            products[i] = values.AsSpan(start, count - i).ToArray();
            start += count - i;
        }

        var statistics = new RidgeStatistics(observations, penalty, penalizeIntercept, columns, values[0],
            values[1..(count + 1)], values[(count + 1)..(2 * count + 1)], products,
            weighted ? values[^1] : null);
        CheckProducts(statistics, field);
        return statistics;
    }

    private static RidgeColumns ReadColumns(SavedFile file, SavedField field, int features, bool penalizeIntercept)
    {
        var references = PipelineFormat.OptionalFinite(file, field, "references", features);
        var constants = PipelineFormat.OptionalFinite(file, field, "constants", features);
        if (field.Optional("groups") is not { } groupField)
        {
            // Every column has its own group.
            field.CheckObject("observations", "weighted", "values", "exponents");
            var identity = new int[features];
            for (var j = 0; j < features; j++)
            {
                identity[j] = j;
            }

            return new RidgeColumns(identity, features, representatives: null, references: null, constants: null);
        }

        var groups = file.Values<int>(groupField, features).ToArray();
        var representativeField = field.Required("representatives");
        var count = file.Array(representativeField).Count;
        var representatives = file.Values<int>(representativeField, count).ToArray();
        if (count > features || groups.AsSpan().ContainsAnyExceptInRange(-1, count - 1))
        {
            throw SavedFileError.Load(SavedFileError.DimensionMismatch, $"The groups at {field.Path} do not match.");
        }

        var sizes = new int[count];
        foreach (var group in groups)
        {
            if (group >= 0)
            {
                sizes[group]++;
            }
        }

        for (var group = 0; group < count; group++)
        {
            var column = representatives[group];
            if (column < 0 || column >= features || groups[column] != group)
            {
                throw representativeField.Invalid("one column of each group");
            }
        }

        // The solver relies on nonzero references for copies only, and on the largest for the representative.
        for (var j = 0; j < features; j++)
        {
            var group = groups[j];
            var reference = references?[j] ?? 0;
            if ((reference != 0) != (group >= 0 && sizes[group] > 1) ||
                (reference != 0 && Math.Abs(reference) > Math.Abs(references![representatives[group]])))
            {
                throw field.Invalid("references that match the groups");
            }

            if (constants is not null && constants[j] != 0 && (group >= 0 || !penalizeIntercept))
            {
                throw field.Required("constants").Invalid("zero for a column that is not constant");
            }
        }

        return new RidgeColumns(groups, count, representatives, references, constants);
    }

    // Real sums satisfy C(x,x) ≥ 0 and C(x,z)² ≤ C(x,x) C(z,z). The solver scales each equation by its diagonal, so
    // this also bounds the scaled values. It does not prove that the whole system is positive definite. Only a solve
    // shows that, and it reports a failure in the same way.
    private static void CheckProducts(RidgeStatistics statistics, SavedField field)
    {
        var count = statistics.Groups.Count;
        var diagonal = new ExactProductSum[count];
        for (var i = 0; i < count; i++)
        {
            diagonal[i] = statistics.Cross(i, i);
            if (diagonal[i].Sign < 0)
            {
                throw Inconsistent();
            }
        }

        for (var i = 0; i < count; i++)
        {
            for (var j = i + 1; j < count; j++)
            {
                var cross = statistics.Cross(i, j);
                cross.Multiply(cross);
                cross.Multiply(-1);
                var bound = diagonal[i];
                bound.Multiply(diagonal[j]);
                bound.Add(cross);
                if (bound.Sign < 0)
                {
                    throw Inconsistent();
                }
            }
        }

        FormatException Inconsistent() => field.Required("values").Invalid("sums that training rows can have");
    }

    private static long SumCount(long groups, bool weighted) =>
        1 + 2 * groups + groups * (groups + 1) / 2 + (weighted ? 1 : 0);
}
