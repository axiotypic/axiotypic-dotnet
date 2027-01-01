// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A case from <c>ReferenceValues/chain_diagnostics.json</c>, with its draws and the results from R.</summary>
internal sealed class ChainCase
{
    private readonly JsonElement _case;

    private ChainCase(JsonElement value) => _case = value;

    private static JsonElement Cases => ReferenceFile.Load("chain_diagnostics.json").GetProperty("cases");

    public static TheoryData<string> Names => ReferenceFile.Names(Cases);

    /// <summary>Gets whether the mean of each half of each chain was subtracted from the draws in the file.</summary>
    public bool HasCenteredHalves => _case.GetProperty("centering").GetString() switch
    {
        "none" => false,
        "eachHalf" => true,
        var other => throw new InvalidOperationException($"The file has an unknown centering, {other}."),
    };

    public static ChainCase Load(string name) => new(ReferenceFile.Find(Cases, name));

    /// <summary>Reads the whole chains, before any split. Each call returns new arrays, which a test can change.</summary>
    public double[][] ReadChains() => [.. _case.GetProperty("chains").EnumerateArray().Select(ReferenceFile.Doubles)];

    /// <summary>Runs the operation that the case names on these chains and compares every result with R.</summary>
    public void AssertMatches(double[][] chains)
    {
        switch (_case.GetProperty("operation").GetString())
        {
            case "rankDiagnostics":
                AssertMatches(ChainDiagnostics.EvaluateRanks(chains));
                break;
            case "originalScaleDiagnostics":
                AssertMatches("rHat", ChainDiagnostics.SplitRHat(chains));
                AssertMatches("effectiveSampleSize", ChainDiagnostics.EffectiveSampleSize(chains));
                break;
            case var other:
                Assert.Fail($"The file has an unknown operation, {other}.");
                break;
        }
    }

    public void AssertMatches(RankDiagnostics result)
    {
        AssertMatches("rHat", result.RankNormalizedRHat);
        AssertMatches("bulkEffectiveSampleSize", result.BulkEffectiveSampleSize);
        AssertMatches("tailEffectiveSampleSize", result.TailEffectiveSampleSize);
    }

    public void AssertMatches(string result, double actual)
    {
        Assert.Equal(_case.GetProperty(result).GetDouble(), actual,
            _case.GetProperty("tolerances").GetProperty(result).GetDouble());
    }
}
