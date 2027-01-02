// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Bayesian;

/// <summary>Reads a complete vector of regression coefficients from either a named block or a tensor.</summary>
/// <remarks>Each vector represents one joint draw. Reading coefficients from different draws would
/// lose their dependence and could produce a combination that never occurred in the sample.</remarks>
internal sealed class CoefficientDraws
{
    private readonly ParameterDraws? _source;
    private readonly VariableDraws? _variable;
    private readonly Tensor<double>? _coefficients;
    private readonly Tensor<double>? _weights;

    internal CoefficientDraws(DesignSchema schema, ParameterDraws source, string coefficientBlockName)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(coefficientBlockName);
        _source = source;
        _variable = source[coefficientBlockName];
        if (_variable.Schema != schema)
        {
            throw new ArgumentException("Use a coefficient block declared with this regression schema.", nameof(coefficientBlockName));
        }

        Chains = source.Chains;
        Draws = source.Draws;
    }

    internal CoefficientDraws(DesignSchema schema, Tensor<double> coefficients, Tensor<double>? weights)
    {
        ArgumentNullException.ThrowIfNull(coefficients);
        var shape = coefficients.Lengths;
        if (shape.Length != 3 || shape[0] is <= 0 or > int.MaxValue || shape[1] is <= 0 or > int.MaxValue ||
            shape[2] != schema.ColumnCount)
        {
            throw new ArgumentException("Supply coefficients by chain, draw and design column.", nameof(coefficients));
        }

        if (weights is not null && !weights.Lengths.SequenceEqual(shape[..2]))
        {
            throw new ArgumentException("Supply one weight per chain and draw.", nameof(weights));
        }

        _coefficients = coefficients;
        _weights = weights;
        Chains = (int)shape[0];
        Draws = (int)shape[1];
    }

    internal int Chains { get; }
    internal int Draws { get; }

    // All chains share one total weight. Normalizing each chain separately would give chains
    // equal influence even if, for example, one chain holds most of the high-weight draws.
    internal double[] Weights(CancellationToken token)
    {
        if (_source is not null)
        {
            return _source.Weights();
        }

        var weights = new double[checked(Chains * Draws)];
        if (_weights is null)
        {
            Array.Fill(weights, 1.0 / weights.Length);
            return weights;
        }

        Normalize(_weights, weights, token);
        return weights;
    }

    private void Normalize(Tensor<double> source, double[] weights, CancellationToken token)
    {
        var maximum = 0.0;
        for (var i = 0; i < weights.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var weight = source[i / Draws, i % Draws];
            if (!double.IsFinite(weight) || weight < 0)
            {
                throw new ArgumentException("Weights must be finite and nonnegative.", nameof(weights));
            }

            weights[i] = weight;
            maximum = Math.Max(maximum, weight);
        }

        if (maximum == 0)
        {
            throw new ArgumentException("At least one draw must have positive weight.", nameof(weights));
        }

        // Scale before summing so even several weights close to double.MaxValue can be normalized.
        var total = new CompensatedTotal();
        for (var i = 0; i < weights.Length; i++)
        {
            weights[i] /= maximum;
            total.Add(weights[i]);
        }

        var sum = total.DivideBy(1);
        for (var i = 0; i < weights.Length; i++)
        {
            weights[i] /= sum;
        }
    }

    // The weight array lists all draws of one chain before moving to the next. Recover both
    // coordinates from the same index, even when a batch crosses a chain boundary.
    internal CoefficientVector? Bind(DesignSchema schema, int index, double weight, Span<double> coefficients)
    {
        var chain = index / Draws;
        var draw = index % Draws;
        var values = _variable is null ? default : _variable.ChainValues(chain);
        for (var i = 0; i < coefficients.Length; i++)
        {
            var value = _variable is null ? _coefficients![chain, draw, i] : values[draw, i];
            if (!double.IsFinite(value))
            {
                // A positive tensor weight can round to zero during normalization. Only an excluded
                // draw may omit coefficients, even when its normalized weight is unrepresentable.
                if (weight == 0 && (_weights is null || _weights[chain, draw] == 0))
                {
                    return null;
                }

                throw new ArgumentException($"Nonfinite coefficient {i} at chain {chain}, draw {draw}.",
                    _variable is null ? nameof(coefficients) : "source");
            }

            coefficients[i] = value;
        }

        return schema.BindCoefficients(coefficients);
    }
}
