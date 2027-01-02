// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Conditioning;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Causal.Samples;

/// <summary>A linear regression on earlier variables, with an independent Gaussian error of mean zero.</summary>
internal sealed record Equation(string Name, double Intercept, params (string Parent, double Slope)[] Terms)
{
    /// <summary>The variance of the error.</summary>
    public double Variance { get; init; } = 1;
}

/// <summary>A graph and one equation per variable. Each equation follows those of its parents.</summary>
internal sealed class Network
{
    private readonly Equation[] _equations;
    private readonly Dictionary<string, DagVariable> _variables = [];

    // The equations declare the arrows too, so the graph and the numbers cannot disagree.
    public Network(params Equation[] equations)
    {
        // A caller can reuse both arrays. The numbers must keep matching the arrows after the build.
        _equations = Array.ConvertAll(equations, equation => equation with { Terms = [.. equation.Terms] });
        var builder = new DagBuilder();
        foreach (var equation in _equations)
        {
            var variable = builder.AddObservedVariable(equation.Name);
            foreach (var (parent, _) in equation.Terms)
            {
                builder.AddArrow(_variables[parent], variable);
            }

            _variables.Add(equation.Name, variable);
        }

        Graph = builder.Build();
    }

    public static Network Chain { get; } = new(new("X", 1), new("M", -1, ("X", 2)), new("Y", 2, ("M", 3)));

    public static Network Fork { get; } = new(new("M", 1), new("X", -1, ("M", 2)), new("Y", 2, ("M", 3)));

    public static Network Collider { get; } = new(new("X", 1), new("Y", 2), new("M", -1, ("X", 2), ("Y", 3)));

    // X raises Y by 2 × 3 through M and lowers it by 6 directly.
    public static Network Cancellation { get; } =
        new(new("X", 1), new("M", -1, ("X", 2)), new("Y", 2, ("M", 3), ("X", -6)));

    public Dag Graph { get; }

    public DagVariable this[string name] => _variables[name];

    public bool Separates(string first, string second, params string[] given) =>
        Graph.IsDSeparated(this[first], this[second], given.Select(name => this[name]));

    /// <summary>
    /// Adds one variable at a time. The slopes carry the covariances of its parents over to the new variable.
    /// </summary>
    public Joint Joint()
    {
        var names = Array.ConvertAll(_equations, equation => equation.Name);
        var mean = new double[names.Length];
        var covariance = new NumericMatrix<double>(names.Length, names.Length);
        for (var j = 0; j < names.Length; j++)
        {
            mean[j] = _equations[j].Intercept;
            covariance[j, j] = _equations[j].Variance;
            foreach (var (parent, slope) in _equations[j].Terms)
            {
                var k = Array.IndexOf(names, parent);
                mean[j] += slope * mean[k];
                for (var i = 0; i < j; i++)
                {
                    covariance[i, j] = covariance[j, i] += slope * covariance[k, i];
                }
            }

            foreach (var (parent, slope) in _equations[j].Terms)
            {
                covariance[j, j] += slope * covariance[Array.IndexOf(names, parent), j];
            }
        }

        return new Joint(names, mean, covariance);
    }

    /// <summary>Sets a variable by intervention. Its arrows from parents and its error no longer apply.</summary>
    public Network Set(string name, double value)
    {
        if (!_variables.ContainsKey(name))
        {
            throw new ArgumentException("The network has no such variable.", nameof(name));
        }

        return new(Array.ConvertAll(_equations, equation =>
            equation.Name == name ? new Equation(name, value) { Variance = 0 } : equation));
    }

    /// <summary>Draws every variable after its parents. The result has one array per variable.</summary>
    public double[][] Draw(int count, int seed)
    {
        var random = new Philox(seed);
        var names = Array.ConvertAll(_equations, equation => equation.Name);
        var draws = Array.ConvertAll(_equations, _ => new double[count]);
        // Resolve the parent names once, in the same order as the equations.
        var steps = Array.ConvertAll(_equations, equation => (
            equation.Intercept, Scale: Math.Sqrt(equation.Variance),
            Terms: Array.ConvertAll(equation.Terms, term => (draws[Array.IndexOf(names, term.Parent)], term.Slope))));
        for (var i = 0; i < count; i++)
        {
            for (var j = 0; j < draws.Length; j++)
            {
                var (intercept, scale, terms) = steps[j];
                var value = intercept + scale * NormalDistribution.Standard.Sample(random);
                foreach (var (parent, slope) in terms)
                {
                    value += slope * parent[i];
                }

                draws[j][i] = value;
            }
        }

        return draws;
    }
}

/// <summary>The joint Gaussian distribution of the named variables.</summary>
internal sealed record Joint(string[] Names, double[] Mean, NumericMatrix<double> Covariance)
{
    public double MeanOf(string name) => Mean[Array.IndexOf(Names, name)];

    public double CovarianceOf(string first, string second) =>
        Covariance[Array.IndexOf(Names, first), Array.IndexOf(Names, second)];

    public double VarianceOf(string name) => CovarianceOf(name, name);

    /// <summary>The distribution of the other variables after observing one without error.</summary>
    public Joint Given(string name, double value)
    {
        var variance = VarianceOf(name);
        if (variance == 0)
        {
            throw new InvalidOperationException("The observed variable is already fixed.");
        }

        string[] rest = [.. Names.Where(other => other != name)];
        var surprise = value - MeanOf(name);
        var covariance = new NumericMatrix<double>(rest.Length, rest.Length);
        for (var i = 0; i < rest.Length; i++)
        {
            for (var j = 0; j < rest.Length; j++)
            {
                covariance[i, j] = CovarianceOf(rest[i], rest[j])
                    - CovarianceOf(rest[i], name) * CovarianceOf(rest[j], name) / variance;
            }
        }

        double[] mean = [.. rest.Select(other => MeanOf(other) + CovarianceOf(other, name) * surprise / variance)];
        return new Joint(rest, mean, covariance);
    }

    /// <summary>The distribution of the other variables after observing several at once. The library does the work.</summary>
    public Joint Observe(params (string Name, double Value)[] observations)
    {
        var observed = Array.ConvertAll(observations, observation => observation.Name);
        string[] rest = [.. Names.Except(observed)];
        var result = GaussianConditioning.Joint(
            Array.ConvertAll(rest, MeanOf),
            Block(rest, rest).AsReadOnlyTensorSpan(),
            Block(rest, observed).AsReadOnlyTensorSpan(),
            Array.ConvertAll(observed, MeanOf),
            Block(observed, observed).AsReadOnlyTensorSpan(),
            Array.ConvertAll(observations, observation => observation.Value));
        return new Joint(rest, result.Mean.ToArray(), Matrix.Create(result.Covariance));
    }

    /// <summary>Regresses each variable on all that precede it in the order, whether or not an arrow joins them.</summary>
    public Equation[] Regressions(params string[] order)
    {
        var equations = new Equation[order.Length];
        for (var j = 0; j < order.Length; j++)
        {
            var name = order[j];
            var predecessors = order[..j];
            var covariances = Array.ConvertAll(predecessors, other => CovarianceOf(other, name));
            var slopes = j == 0 ? [] : CholeskyFactorization.Create(Block(predecessors, predecessors).AsReadOnlyTensorSpan()).Solve(covariances);
            var intercept = MeanOf(name);
            var variance = VarianceOf(name);
            for (var k = 0; k < j; k++)
            {
                intercept -= slopes[k] * MeanOf(predecessors[k]);
                variance -= slopes[k] * covariances[k];
            }

            equations[j] = new Equation(name, intercept, [.. predecessors.Zip(slopes)]) { Variance = variance };
        }

        return equations;
    }

    /// <summary>
    /// The largest absolute error of the sample means, in standard deviations, and of the sample covariances, in
    /// products of two standard deviations.
    /// </summary>
    public (double Mean, double Covariance) LargestErrors(double[][] draws)
    {
        if (draws.Length != Names.Length || draws.Any(values => values.Length < 2 || values.Length != draws[0].Length))
        {
            throw new ArgumentException("Supply the same number of draws for every variable, at least two.", nameof(draws));
        }

        var scales = new double[draws.Length];
        for (var i = 0; i < draws.Length; i++)
        {
            scales[i] = Math.Sqrt(Covariance[i, i]);
            if (scales[i] == 0)
            {
                throw new InvalidOperationException("A fixed variable has no standardized error.");
            }
        }

        var means = Array.ConvertAll(draws, values => values.Average());
        var (meanError, covarianceError) = (0.0, 0.0);
        for (var i = 0; i < draws.Length; i++)
        {
            meanError = Math.Max(meanError, Math.Abs(means[i] - Mean[i]) / scales[i]);
            for (var j = 0; j <= i; j++)
            {
                var sum = 0.0;
                for (var k = 0; k < draws[i].Length; k++)
                {
                    sum += (draws[i][k] - means[i]) * (draws[j][k] - means[j]);
                }

                var error = Math.Abs(sum / (draws[i].Length - 1) - Covariance[i, j]);
                covarianceError = Math.Max(covarianceError, error / (scales[i] * scales[j]));
            }
        }

        return (meanError, covarianceError);
    }

    private NumericMatrix<double> Block(string[] rows, string[] columns)
    {
        var block = new NumericMatrix<double>(rows.Length, columns.Length);
        for (var i = 0; i < rows.Length; i++)
        {
            for (var j = 0; j < columns.Length; j++)
            {
                block[i, j] = CovarianceOf(rows[i], columns[j]);
            }
        }

        return block;
    }
}
