// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    /// <inheritdoc cref="Model.Sample(NutsOptions, ReadOnlySpan{IReadOnlyDictionary{string, double[]}}, CancellationToken)"/>
#pragma warning disable RS0026 // The required starting values separate the overloads. No call without them can select this one.
    [OverloadResolutionPriority(-1)] // A null or an empty list by position keeps the meaning that it had before.
    public Posterior Sample(NutsOptions options, ReadOnlySpan<IReadOnlyDictionary<string, double[]>> startingValues,
        CancellationToken cancellationToken = default)
#pragma warning restore RS0026
        => NutsSampler.SampleFromValues(this, options, startingValues, cancellationToken).ToPosterior(cancellationToken);

    // One position per chain or search, on the scale of the sampler. NaN stands for a coordinate of a parameter without a value.
    internal double[][] ToPositions(ReadOnlySpan<IReadOnlyDictionary<string, double[]>> startingValues, int count, string units = "chains")
    {
        if (startingValues.Length != 1 && startingValues.Length != count)
        {
            throw new ArgumentException($"Supply one set of starting values for all {units}, or one for each of the {count} {units}. " +
                $"There are {startingValues.Length}.", nameof(startingValues));
        }

        var positions = new double[count][];
        for (var i = 0; i < count; i++)
        {
            positions[i] = i > 0 && startingValues.Length == 1 ? positions[0] : ToPosition(startingValues[i]);
        }

        return positions;
    }

    private double[] ToPosition(IReadOnlyDictionary<string, double[]> startingValues)
    {
        if (startingValues is null)
        {
            throw new ArgumentException("A set of starting values is null.", nameof(startingValues));
        }

        var position = new double[CoordinateCount];
        Array.Fill(position, double.NaN);
        foreach (var (name, values) in startingValues)
        {
            var parameter = Parameters.FirstOrDefault(parameter => parameter.Name == name)
                ?? throw new ArgumentException(DescribeUnknown(name), nameof(startingValues));
            if (values?.Length != parameter.ValueCount)
            {
                throw new ArgumentException($"'{name}' needs {parameter.ValueCount} starting value{(parameter.ValueCount == 1 ? "" : "s")}, " +
                    $"not {values?.Length ?? 0}.", nameof(startingValues));
            }

            var destination = position.AsSpan(parameter.Offset, parameter.Length);
            if (parameter.Transform == ParameterTransform.StickBreaking)
            {
                var width = values.Length / (values.Length - parameter.Length);
                for (var i = 0; i < values.Length; i += width)
                {
                    var row = values.AsSpan(i, width);
                    if (!Multinomial.Valid(row, false) || row.Contains(0))
                    {
                        throw new ArgumentException($"The starting values of '{name}' must be above 0 and add up to 1" +
                            (width == values.Length ? "." : " in each group."), nameof(startingValues));
                    }
                }

                StickBreaking.Coordinates(values, destination);
                continue;
            }

            for (var i = 0; i < values.Length; i++)
            {
                var support = parameter.SupportAt(i);
                destination[i] = support.Allows(values[i]) ? support.Coordinate(values[i])
                    : throw new ArgumentException(FormattableString.Invariant(
                        $"'{parameter.ElementName(i)}' cannot start at {values[i]}. Use a value {support.Range}."), nameof(startingValues));
            }
        }

        return position;
    }

    private string DescribeUnknown(string name)
    {
        const int Most = 10;
        return Outputs.Any(output => output.Name == name)
            ? $"'{name}' is a calculation, so it cannot have a starting value. Set the parameters that it comes from."
            : $"The model has no parameter named '{name}'. It has {string.Join(", ", Parameters.Take(Most).Select(p => $"'{p.Name}'"))}" +
                (Parameters.Count > Most ? $" and {Parameters.Count - Most} more." : ".");
    }
}
