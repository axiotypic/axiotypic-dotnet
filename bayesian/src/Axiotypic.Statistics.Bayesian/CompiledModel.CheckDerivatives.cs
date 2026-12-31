// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    /// <summary>Compares the derivatives of custom functions in this snapshot of the model with finite differences.</summary>
    /// <remarks>Uses the positions, limits and exceptions of <see cref="Model.CheckDerivatives"/>.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The number of positions is less than one.</exception>
    /// <exception cref="InvalidOperationException">
    /// No custom function depends on a parameter, or a parameter lacks a prior or draw function.
    /// </exception>
    public DerivativeCheck CheckDerivatives(int positions, ulong seed, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(positions);
        cancellationToken.ThrowIfCancellationRequested();
        var functions = FindFunctions(out var active);
        if (functions.Length == 0)
        {
            throw new InvalidOperationException("The model has no function from Functions.Custom that depends on a parameter.");
        }

        // Several functions can use one input, so calculate the inputs of all of them together.
        var plan = CompileSteps([.. functions.Select(function => function.Left!)], out var size, out _, out var offsets);
        var inputs = Array.ConvertAll(functions, _ => new double[positions][]);
        var laws = Parameters.Select((block, i) => PriorLaw(block, DeclaredPriors[i])).ToArray();
        var draws = Parameters.Select(block => new VariableDraws(1, positions, block)).ToArray();
        var rng = InferenceStreams.Create(seed, InferenceOperation.Prior, 0, 0);
        var position = new double[CoordinateCount];
        var workspace = new double[Math.Max(size, PriorSampler.Compile(laws))];
        for (var p = 0; p < positions; p++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var i = 0; i < laws.Length; i++)
            {
                DrawPrior(Parameters[i], laws[i], draws[i], position, workspace, rng, 0, p);
            }

            Run(plan, position, workspace);
            for (var i = 0; i < functions.Length; i++)
            {
                inputs[i][p] = workspace.AsSpan(offsets[i], functions[i].Left!.Length).ToArray();
            }
        }

        return new DerivativeCheck(positions, [.. functions.SelectMany((function, i) =>
            new DerivativeDifferences(function, active).Run(inputs[i], cancellationToken))]);
    }

    // Finds the functions whose derivative a gradient can need. The active nodes depend on a parameter.
    private Expr[] FindFunctions(out HashSet<Expr> active)
    {
        active = new HashSet<Expr>(ReferenceEqualityComparer.Instance);
        var functions = new List<Expr>();
        foreach (var node in Order([_steps[^1].Node, .. Outputs.Select(output => output.Expression.Unnamed)]))
        {
            if (node.Operation == Operation.Parameter || (node.Left is { } left && active.Contains(left)) ||
                (node.Right is { } right && active.Contains(right)))
            {
                active.Add(node);
                if (node.Operation == Operation.Custom)
                {
                    functions.Add(node);
                }
            }
        }

        return [.. functions];
    }
}
