// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Statistics.Bayesian.Samples.Planning;

internal sealed record FitResult(Job Job, StudyStatus Status, double? Probability, string? Reason);

internal sealed record PowerSummary(int Scheduled, int Completed, int Claims, int Disagreements, double? Rate, double Lowest, double Highest,
    double Lower, double Upper);

internal sealed record PowerRecord(int Workers, FitResult[] Results, PowerSummary Summary)
{
    // Count only the first attempts. A successful retry cannot fill a hole in the planned experiment.
    internal void Validate(PowerPlan plan)
    {
        var design = plan.Design;
        if (Workers <= 0 || Results.Length != plan.Jobs.Length)
        {
            throw new InvalidDataException("Invalid worker count or missing attempts.");
        }

        int completed = 0, claims = 0, disagreements = 0;
        for (var i = 0; i < Results.Length; i++)
        {
            var result = Results[i];
            if (result is null || result.Job != plan.Jobs[i])
            {
                throw new InvalidDataException("A result does not match its scheduled job.");
            }

            if (result.Job.Attempt != 0 && result.Status != StudyStatus.NotStarted
                && Results[result.Job.Study].Status != StudyStatus.Failed)
            {
                throw new InvalidDataException("Only a failed fit can have a retry.");
            }

            if (result.Status != StudyStatus.Completed)
            {
                if (!Enum.IsDefined(result.Status) || result.Probability.HasValue || string.IsNullOrWhiteSpace(result.Reason))
                {
                    throw new InvalidDataException("A missing fit needs a reason and cannot have an estimate.");
                }

                continue;
            }

            if (result.Probability is not (>= 0 and <= 1) || result.Reason is not null)
            {
                throw new InvalidDataException("Invalid fit result.");
            }

            if (result.Job.Attempt == 0)
            {
                completed++;
                var claim = result.Probability > design.Threshold;
                if (claim)
                {
                    claims++;
                }

                if (claim != design.ExactClaim(design.Replay(result.Job.Study)))
                {
                    disagreements++;
                }
            }
        }

        var total = design.Studies;
        var possible = claims + (total - completed);
        var lowest = (double)claims / total;
        var lower = ProportionInterval.Wilson(claims, total, design.Level).Lower;
        var upper = ProportionInterval.Wilson(possible, total, design.Level).Upper;
        if (Summary != new PowerSummary(total, completed, claims, disagreements, completed == total ? lowest : null, lowest,
            (double)possible / total, lower, upper))
        {
            throw new InvalidDataException("The saved power or interval does not match the attempts.");
        }
    }
}

// The files include simulation truth and private failure messages. Save only on request and never replace an earlier run.
internal static class StudyFiles
{
    internal static void SavePlan(string folder, PowerPlan plan)
    {
        plan.Validate();
        Directory.CreateDirectory(folder);
        Save(Path.Combine(folder, "plan.json"), plan, PowerCheckJson.Default.PowerPlan);
    }

    internal static void SaveResults(string folder, PowerRecord record) =>
        Save(Path.Combine(folder, "results.json"), record, PowerCheckJson.Default.PowerRecord);

    internal static (PowerPlan Plan, PowerRecord Record) Read(string folder)
    {
        var plan = Load(Path.Combine(folder, "plan.json"), PowerCheckJson.Default.PowerPlan);
        plan.Validate();
        var record = Load(Path.Combine(folder, "results.json"), PowerCheckJson.Default.PowerRecord);
        record.Validate(plan);
        return (plan, record);
    }

    private static void Save<T>(string path, T value, JsonTypeInfo<T> type)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        JsonSerializer.Serialize(file, value, type);
    }

    private static T Load<T>(string path, JsonTypeInfo<T> type)
    {
        using var file = File.OpenRead(path);
        if (file.Length > 8 * 1024 * 1024)
        {
            throw new InvalidDataException("The file exceeds the sample's 8 MiB limit.");
        }

        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return JsonSerializer.Deserialize(bytes, type) ?? throw new InvalidDataException("Empty study file.");
    }
}

[JsonSourceGenerationOptions(UseStringEnumConverter = true, RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true, AllowDuplicateProperties = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(PowerPlan))]
[JsonSerializable(typeof(PowerRecord))]
internal sealed partial class PowerCheckJson : JsonSerializerContext;
