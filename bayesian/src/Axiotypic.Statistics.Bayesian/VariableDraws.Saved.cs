// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class VariableDraws
{
    /// <summary>Restores a variable from arrays in [chain, draw, element] order.</summary>
    internal VariableDraws(int chains, int draws, ModelParameter block, bool derived, ReadOnlySpan<double> values,
        ReadOnlySpan<double> coordinates)
        : this(draws, block, derived, Split(values, chains),
            block.Transform == ParameterTransform.Identity ? null : Split(coordinates, chains))
    {
    }

    /// <summary>Restores a variable from one array in [draw, element] order for each chain, and keeps the arrays.</summary>
    internal VariableDraws(int draws, ModelParameter block, bool derived, double[][] values, double[][]? coordinates)
    {
        Name = block.Name;
        Length = block.ValueCount;
        CoordinateCount = block.Length;
        Dimension = block.Dimension;
        Schema = block.Schema;
        IsDeterministic = derived;
        DrawsPerChain = draws;
        _values = values;
        _positions = coordinates;
        KeepsLogOdds = block.Transform == ParameterTransform.Logit;
        ColumnSupports = block.ColumnSupports;
    }

    internal double[] PackValues() => Pack(_values, DrawsPerChain * Length);

    /// <summary>Copies the unconstrained coordinates. A chain with no live draw never stored any, so it has zeros.</summary>
    internal double[] PackCoordinates() => Pack(_positions ?? new double[]?[Chains], DrawsPerChain * CoordinateCount);

    private static double[][] Split(ReadOnlySpan<double> values, int chains)
    {
        var parts = new double[chains][];
        var size = values.Length / chains;
        for (var i = 0; i < chains; i++)
        {
            parts[i] = values.Slice(i * size, size).ToArray();
        }

        return parts;
    }

    /// <summary>Joins one array of the given size for each chain. A missing one gives zeros.</summary>
    internal static double[] Pack(double[]?[] parts, int size)
    {
        var values = new double[parts.Length * size];
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i]?.CopyTo(values, i * size);
        }

        return values;
    }
}
