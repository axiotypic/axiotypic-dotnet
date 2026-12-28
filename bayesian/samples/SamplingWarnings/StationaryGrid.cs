// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian.WarningStudy;

// One path per seed. Prefixes of a path are paired measurements, never independent replicates.
internal static class StationaryGrid
{
    internal const int Replicates = 32;
    internal const int FirstSeed = 47010001;
    internal static ReadOnlySpan<int> ChainCounts => [2, 4, 8, 16];
    internal static ReadOnlySpan<int> Lengths => [250, 500, 1000, 2000, 4000];

    internal static int Run(string directory, double[] correlations)
    {
        if (Directory.Exists(directory) || File.Exists(directory))
        {
            Console.Error.WriteLine("Choose a new directory for the grid.");
            return 2;
        }

        Directory.CreateDirectory(directory);
        using var paths = new FileStream(Path.Combine(directory, "paths.bin"), FileMode.CreateNew, FileAccess.Write);
        using var records = new StreamWriter(Path.Combine(directory, "fits.jsonl"));
        using var summaries = new StreamWriter(Path.Combine(directory, "summaries.jsonl"));
        var fits = new List<StudyFit>();
        var seed = FirstSeed;
        foreach (var chains in ChainCounts)
        {
            foreach (var rho in correlations)
            {
                for (var replicate = 0; replicate < Replicates; replicate++)
                {
                    foreach (var row in WritePath(paths, seed++, chains, rho, Lengths))
                    {
                        records.WriteLine(JsonSerializer.Serialize(row, GridJson.Default.GridFit));
                        fits.Add(row.Fit);
                    }
                }
            }
        }

        foreach (var summary in GridSummary.Group(fits))
        {
            summaries.WriteLine(JsonSerializer.Serialize(summary, GridJson.Default.GridSummary));
        }

        var failures = fits.Count(fit => fit.Failure is not null);
        Console.WriteLine($"{seed - FirstSeed} paths, {fits.Count} fits, {failures} failures.");
        return failures == 0 ? 0 : 1;
    }

    internal static GridFit[] WritePath(Stream paths, int seed, int chains, double rho, ReadOnlySpan<int> lengths)
    {
        var offset = paths.Position;
        var longest = lengths[^1];
        var data = new double[checked(chains * longest)];
        new StationaryNormal(chains, longest, rho).Fill(data, new Philox(seed));
        var bytes = new byte[checked(data.Length * sizeof(double))];
        Encode(data, bytes);
        paths.Write(bytes);

        var rows = new GridFit[lengths.Length];
        var buffer = new double[data.Length];
        for (var i = 0; i < lengths.Length; i++)
        {
            var draws = lengths[i];
            var prefix = buffer.AsSpan(0, chains * draws);
            for (var chain = 0; chain < chains; chain++)
            {
                data.AsSpan(chain * longest, draws).CopyTo(prefix[(chain * draws)..]);
            }

            // Hash exactly the chain-major prefix handed to Measure, independently of the on-disk stride.
            var encoded = bytes.AsSpan(0, prefix.Length * sizeof(double));
            Encode(prefix, encoded);
            var digest = Convert.ToHexStringLower(SHA256.HashData(encoded));
            var fit = new StationaryNormal(chains, draws, rho).Measure(seed, prefix);
            rows[i] = new GridFit(offset, digest, fit);
        }

        return rows;
    }

    private static void Encode(ReadOnlySpan<double> data, Span<byte> bytes)
    {
        for (var i = 0; i < data.Length; i++)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(bytes[(i * sizeof(double))..], data[i]);
        }
    }
}

internal sealed record GridFit(long ByteOffset, string DrawsSha256, StudyFit Fit)
{
    public string Band => GridSummary.BandOf(Fit);
}

[JsonSourceGenerationOptions(NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals)]
[JsonSerializable(typeof(GridFit))]
[JsonSerializable(typeof(GridSummary))]
internal sealed partial class GridJson : JsonSerializerContext;
