// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Statistics.Bayesian.Warnings;

[JsonSourceGenerationOptions(NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals)]
[JsonSerializable(typeof(Fit))]
internal sealed partial class EvaluationJson : JsonSerializerContext;

internal static class Evaluation
{
    internal static void Run(string[] args)
    {
        switch (args)
        {
            case ["calibrate", var file]:
                using (var output = new StreamWriter(File.Open(file, FileMode.CreateNew, FileAccess.Write)))
                {
                    Design.Calibrate(output);
                }

                break;
            case ["dev" or "evaluate" or "confirm-dev" or "confirm", var directory]:
                var dev = args[0] is "dev" or "confirm-dev";
                var confirm = args[0] is "confirm" or "confirm-dev";
                var plan = confirm ? Confirmation.Plan(dev) : Design.Plan(dev);
                Directory.CreateDirectory(directory);
                foreach (var group in plan.GroupBy(t => Part(t.Group)))
                {
                    Console.Error.WriteLine(group.Key);
                    Write(Path.Combine(directory, group.Key), group, confirm);
                }

                break;
            case ["report", var directory, var table, var outputDirectory]:
                Report.Write(Read(directory), File.ReadLines(table), outputDirectory);
                break;
            case ["compare", var archive, var table, var outputDirectory]:
                var limits = File.ReadAllLines(table);
                Report.Write(Read(archive).Select(Confirmation.Score), limits, Path.Combine(outputDirectory, "rescored"));
                Report.Write(Read(Path.Combine(archive, "confirmation"), true), limits,
                    Path.Combine(outputDirectory, "confirmation"), confirm: true);
                break;
            default:
                throw new ArgumentException("Use dev|evaluate|confirm-dev|confirm <directory>, calibrate <file> " +
                    "or report|compare <archive> <table> <output>.");
        }
    }

    private static string Part(string group) => group switch
    {
        "control" or "supplement" => "safety",
        "nuts" => "benefit",
        "matched" => "short",
        _ => group
    };

    private static void Write(string path, IEnumerable<Trial> plan, bool confirm)
    {
        using var archive = new GZipStream(File.Open(path + ".jsonl.gz", FileMode.CreateNew, FileAccess.Write),
            CompressionLevel.Optimal);
        using var records = new StreamWriter(archive);
        using var binary = File.Open(path + ".bin", FileMode.CreateNew, FileAccess.ReadWrite);
        foreach (var batch in plan.Chunk(24))
        {
            var results = new (Fit Fit, byte[] Data)[batch.Length];
            Parallel.For(0, batch.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
            {
                var trial = batch[i];
                using var buffer = new MemoryStream();
                using var export = new BinaryWriter(buffer);
                try
                {
                    var fit = trial.Nuts ? NutsStudy.Run(trial, export) : Simulation.Run(trial, export);
                    results[i] = (confirm ? Confirmation.Score(fit) : fit, buffer.ToArray());
                }
                catch (Exception error) when (error is ArgumentException or InvalidOperationException or ArithmeticException)
                {
                    results[i] = (new Fit(trial, [], Failure: error.Message), []);
                }
            });

            foreach (var (fit, data) in results)
            {
                records.WriteLine(JsonSerializer.Serialize(fit, EvaluationJson.Default.Fit));
                binary.Write(data);
            }
        }

        binary.Flush();
        binary.Position = 0;
        File.WriteAllText(path + ".sha256", Convert.ToHexString(SHA256.HashData(binary)));
    }

    private static IEnumerable<Fit> Read(string directory, bool confirm = false)
    {
        var plan = confirm ? Confirmation.Plan(false) : Design.Plan(false);
        foreach (var group in plan.GroupBy(t => Part(t.Group)))
        {
            var file = Path.Combine(directory, group.Key + ".jsonl.gz");
            using var reader = new StreamReader(new GZipStream(File.OpenRead(file), CompressionMode.Decompress));
            foreach (var trial in group)
            {
                var row = reader.ReadLine() ?? throw new EndOfStreamException(file);
                var fit = JsonSerializer.Deserialize<Fit>(row, EvaluationJson.Default.Fit);
                if (fit is null || fit.Trial != trial || (!fit.Complete && fit.Failure is null))
                {
                    throw new InvalidDataException($"Unexpected record for {trial}.");
                }

                yield return fit;
            }

            if (reader.ReadLine() is not null)
            {
                throw new InvalidDataException($"Extra rows in {file}.");
            }
        }
    }
}
