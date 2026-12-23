// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Bayesian;

/// <summary>
/// The ArviZ results in <c>ReferenceValues/pareto_smoothing.json</c>, which <c>pareto_smoothing.py</c> writes. Each
/// case also holds the log likelihoods that ArviZ had, so the library gets exactly the same input.
/// </summary>
internal sealed class ParetoSmoothingReference
{
    private static readonly JsonElement s_cases = JsonElement.Parse(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "pareto_smoothing.json"))).GetProperty("cases");

    private readonly JsonElement _case;

    private ParetoSmoothingReference(JsonElement reference)
    {
        _case = reference;
    }

    internal static IEnumerable<(int Draws, double Power, double Efficiency)> Cases =>
        s_cases.EnumerateArray().Select(Key);

    internal static ParetoSmoothingReference Find(int draws, double power, double efficiency)
    {
        return new(s_cases.EnumerateArray().Single(c => Key(c) == (draws, power, efficiency)));
    }

    internal double Number(string name) => _case.GetProperty(name).GetDouble();

    internal double[] Numbers(string name) => [.. _case.GetProperty(name).EnumerateArray().Select(v => v.GetDouble())];

    private static (int Draws, double Power, double Efficiency) Key(JsonElement reference)
    {
        return (reference.GetProperty("draws").GetInt32(), reference.GetProperty("power").GetDouble(),
            reference.GetProperty("relativeEfficiency").GetDouble());
    }
}
