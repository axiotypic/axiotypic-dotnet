// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.GaussianProcesses;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Bayesian;

/// <summary>Reads format 1 of NetMC, one JSON object with every number as text.</summary>
/// <remarks>
/// The layout is that of SavedDraws.cs in NetMC, https://github.com/frankbuckley/netmc, at commit c73a1b9884f2. The file
/// uses its British spelling.
/// </remarks>
internal static class NetMCFormat
{
    internal const int Version = 1;
    internal const int DeepestTree = 31;

    internal static SavedFileLimits DefaultLimits { get; } = new() { MaxFileBytes = 256 << 20 };

    internal static ImportedPosterior Read(Stream source, SavedFileLimits limits)
    {
        var file = SavedField.Parse(ReadText(source, limits.MaxFileBytes).Span, limits.MaxDepth, "$", "the NetMC file");

        // A later version can have other fields, so check the version before them.
        var version = file.Required("format");
        if (version.Integer<int>() != Version)
        {
            throw SavedFileError.Load(SavedFileError.UnknownVersion, $"This library reads format {Version} of NetMC.");
        }

        CheckObject(file, ["logWeights"], "format", "seed", "updates", "variables", "statistics", "logWeights", "moves");
        var seed = file.Required("seed").Integer<ulong>();
        var updatesField = file.Required("updates");
        var updates = Whole(updatesField, 0);
        var statistics = file.Required("statistics");
        var chains = Count(statistics);
        var run = new ImportedRun((uint)updates, ReadStatistics(statistics, chains));

        // NetMC wrote null here for draws that count equally, so an absent field is an error and not the same thing.
        var weightsField = file.Required("logWeights");
        var weighted = weightsField.Value.ValueKind != JsonValueKind.Null;
        if (weighted && updates == 0)
        {
            throw weightsField.Invalid("null for draws without an update");
        }

        CheckMoves(file, updates, weighted);
        var list = file.Required("variables");
        var variables = new PosteriorVariable[Count(list)];
        var names = new HashSet<string>(StringComparer.Ordinal);
        var draws = 0;
        ImportanceWeights? importance = null;
        var position = 0;
        foreach (var element in list.Value.EnumerateArray())
        {
            var item = list.At(element, position);
            CheckObject(item, ["interval"], "name", "length", "chains", "interval");
            var length = Whole(item.Required("length"), 1);
            var values = Rows(item.Required("chains"), chains);
            if (position == 0)
            {
                draws = Count(values.At(0)) / length;
                if (draws == 0 || draws % run.Draws != 0 || (updates == 0 && draws != run.Draws))
                {
                    throw Mismatch(values, "The number of draws does not match the fit");
                }

                importance = weighted ? ReadWeights(weightsField, run, draws) : null;
            }

            variables[position++] = ReadVariable(item, values, length, chains, draws, importance?.Raw, names);
        }

        return new ImportedPosterior(new SavedDraws(seed, variables, [], 0, Importance: importance, Import: run));
    }

    // Files from before NetMC could move draws have no count.
    private static void CheckMoves(SavedField file, int updates, bool weighted)
    {
        if (file.Optional("moves") is not { } field || Whole(field, 0) == 0)
        {
            return;
        }

        throw updates == 0 || weighted
            ? field.Invalid("0 for draws with weights or without an update")
            : SavedFileError.Load(SavedFileError.UnsupportedContent,
                $"This library does not import draws that NetMC resampled and moved, at {field.Path}.");
    }

    private static ImportedDrawDiagnostics[][] ReadStatistics(SavedField list, int chains)
    {
        var result = new ImportedDrawDiagnostics[chains][];
        var draws = 0;
        for (var chain = 0; chain < chains; chain++)
        {
            var item = list.At(chain);
            CheckObject(item, [], "logDensity", "acceptanceProbability", "stepSize", "treeDepth", "leapfrogSteps", "diverged");
            var logDensity = item.Required("logDensity");
            draws = chain == 0 ? Count(logDensity) : draws;
            var densities = Numbers(logDensity, draws, double.IsFinite, "a finite number");
            var acceptance = Numbers(item.Required("acceptanceProbability"), draws, value => value is >= 0 and <= 1,
                "a number from 0 to 1");
            var steps = Numbers(item.Required("stepSize"), draws, value => value > 0 && double.IsFinite(value), "a positive number");
            var depth = Items(item.Required("treeDepth"), draws, value => Whole(value, 0, DeepestTree));
            var leapfrog = Items(item.Required("leapfrogSteps"), draws, value => Whole(value, 1));
            var diverged = Items(item.Required("diverged"), draws, value => value.Boolean());
            var records = new ImportedDrawDiagnostics[draws];
            for (var i = 0; i < draws; i++)
            {
                records[i] = new(densities[i], acceptance[i], steps[i], depth[i], leapfrog[i], diverged[i]);
            }

            result[chain] = records;
        }

        return result;
    }

    private static ImportanceWeights ReadWeights(SavedField field, ImportedRun run, int draws)
    {
        var rows = Rows(field, run.Chains);
        var raw = new double[checked(run.Chains * draws)];
        for (var chain = 0; chain < run.Chains; chain++)
        {
            Numbers(rows.At(chain), draws, value => value < double.PositiveInfinity, "a log weight below infinity")
                .CopyTo(raw, chain * draws);
        }

        return Array.TrueForAll(raw, double.IsNegativeInfinity)
            ? throw field.Invalid("at least one finite log weight")
            : new ImportanceWeights(raw, run.Chains, run.Draws, independent: false, smooth: true);
    }

    private static PosteriorVariable ReadVariable(SavedField item, SavedField rows, int length, int chains, int draws,
        double[]? raw, HashSet<string> names)
    {
        var nameField = item.Required("name");
        var name = nameField.NonblankText();
        if (name.Any(char.IsControl))
        {
            throw nameField.Invalid("text without control characters");
        }

        if (!names.Add(name))
        {
            throw nameField.Invalid("a different name for each variable");
        }

        var values = new List<double[]>(chains);
        for (var chain = 0; chain < chains; chain++)
        {
            var row = rows.At(chain);

            // A length from the file can make a product wrap round to the expected value in 32 bits.
            if (Count(row) != (long)draws * length)
            {
                throw Mismatch(row, "The number of values does not match the draws");
            }

            var numbers = Items(row, draws * length, value => value.Number());
            for (var i = 0; i < numbers.Length; i++)
            {
                if (double.IsFinite(numbers[i]))
                {
                    continue;
                }

                // A draw without weight counts for nothing, and this library marks its missing values with NaN.
                numbers[i] = raw is not null && double.IsNegativeInfinity(raw[(chain * draws) + (i / length)])
                    ? double.NaN
                    : throw row.At(i).Invalid("a finite number for a draw with weight");
            }

            values.Add(numbers);
        }

        return new PosteriorVariable(chains, draws, new ParameterBlock(name, 0, length, null, ParameterTransform.Identity, null),
            false, values.SelectMany(row => row).ToArray(), default)
        {
            IsImported = true,
            CurveBasis = ReadInterval(item, length),
        };
    }

    // The elements of a curve are the weights of its waves, one for each, and mean nothing without the interval.
    private static HilbertSpaceBasis? ReadInterval(SavedField item, int length)
    {
        if (item.Optional("interval") is not { } field || field.Value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        CheckObject(field, [], "centre", "halfWidth");
        return PosteriorFormat.ReadBasis(field.Required("centre"), field.Required("halfWidth"), length);
    }

    private static SavedField Rows(SavedField field, int chains) =>
        field.Count() == chains ? field : throw Mismatch(field, "The number of chains does not match the statistics");

    private static double[] Numbers(SavedField field, int count, Predicate<double> valid, string expected) =>
        Items(field, count, item => item.Number() is var value && valid(value) ? value : throw item.Invalid(expected));

    private static T[] Items<T>(SavedField field, int count, Func<SavedField, T> read)
    {
        if (field.Count() != count)
        {
            throw Mismatch(field, "The number of values does not match the draws");
        }

        var values = new T[count];
        var index = 0;
        foreach (var element in field.Value.EnumerateArray())
        {
            values[index] = read(field.At(element, index));
            index++;
        }

        return values;
    }

    private static int Count(SavedField field) => field.Count() is > 0 and var count ? count : throw field.Invalid("at least one item");

    private static int Whole(SavedField field, int minimum, int maximum = int.MaxValue) =>
        field.Integer<int>() is var value && value >= minimum && value <= maximum
            ? value
            : throw field.Invalid(FormattableString.Invariant($"a whole number from {minimum} to {maximum}"));

    // NetMC writes null for some fields, which this library's own files never do.
    private static void CheckObject(SavedField field, ReadOnlySpan<string> nullable, params ReadOnlySpan<string> allowed)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, member) in field.Members())
        {
            if (!allowed.Contains(name))
            {
                throw SavedFileError.Load(SavedFileError.UnknownField, $"The field at {member.Path} is unknown.");
            }

            if (!seen.Add(name))
            {
                throw SavedFileError.Load(SavedFileError.RepeatedField, $"The field at {member.Path} is repeated.");
            }

            if (member.Value.ValueKind == JsonValueKind.Null && !nullable.Contains(name))
            {
                throw member.Invalid("a value that is not null");
            }
        }
    }

    private static FormatException Mismatch(SavedField field, string problem) =>
        SavedFileError.Load(SavedFileError.DimensionMismatch, $"{problem} at {field.Path}.");

    private static ReadOnlyMemory<byte> ReadText(Stream source, long limit)
    {
        var most = Math.Min(limit, Array.MaxLength);
        if (source.CanSeek && source.Length - source.Position > most)
        {
            throw TooLong();
        }

        using var text = new MemoryStream();
        var buffer = new byte[1 << 16];
        int count;
        while ((count = source.Read(buffer)) != 0)
        {
            if (text.Length + count > most)
            {
                throw TooLong();
            }

            text.Write(buffer, 0, count);
        }

        return text.GetBuffer().AsMemory(0, (int)text.Length);

        static FormatException TooLong() => SavedFileError.Load(SavedFileError.LimitExceeded, "The file is too long.");
    }
}
