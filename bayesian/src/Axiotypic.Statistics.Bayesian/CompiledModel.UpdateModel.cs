// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    internal static UpdatedPosterior ApplyUpdate(ParameterDraws source, UpdatePlan plan, int drawsEach, ulong seed,
        bool smooth, CancellationToken token)
    {
        var update = checked(source.UpdateCount + 1);
        var copies = plan.Parameters.Length == 0 ? 1 : drawsEach;
        var draws = checked(source.Draws * copies);
        var raw = new double[checked(draws * source.Chains)];
        var variables = new VariableDraws[plan.Retained.Length + plan.Parameters.Length + plan.Outputs.Length];
        if (variables.Length == 0)
        {
            throw new InvalidOperationException("Retain a fitted variable or declare a new parameter or output.");
        }

        for (var i = 0; i < plan.Retained.Length; i++)
        {
            variables[i] = plan.Retained[i].Repeat(copies, token);
        }

        var laws = new PriorSampler[plan.Parameters.Length];
        var start = plan.Retained.Length;
        for (var i = 0; i < laws.Length; i++)
        {
            var block = plan.Parameters[i];
            laws[i] = PriorLaw(block, plan.Priors[i]);
            variables[start + i] = new VariableDraws(source.Chains, draws, block);
        }

        var outputStart = start + laws.Length;
        AllocateOutputs(plan.Outputs, variables, outputStart, source.Chains, draws);

        // Only the new likelihoods enter the ratio. Shared subexpressions are evaluated once per proposal.
        // The inputs of each continuous distribution come last. They are already part of the evidence.
        var roots = plan.Outputs.Select(o => o.Expression).Concat(plan.Evidence)
            .Concat(plan.Continuous.SelectMany(o => o.Continuous!.Inputs)).ToArray();
        var firstInput = plan.Outputs.Length + plan.Evidence.Length;
        var steps = CompileSteps(roots, out var length, out _, out var offsets);
        var workspace = new double[Math.Max(length, PriorSampler.Compile(laws))];
        var position = new double[plan.CoordinateCount];
        for (var c = 0; c < source.Chains; c++)
        {
            var rng = InferenceStreams.Create(seed, InferenceOperation.Update, update, c);
            for (var d = 0; d < draws; d++)
            {
                token.ThrowIfCancellationRequested();
                var parent = d / copies;
                if (source.IsExcluded(c, parent))
                {
                    raw[c * draws + d] = double.NegativeInfinity;
                    for (var i = start; i < variables.Length; i++)
                    {
                        variables[i].MarkExcluded(c, d);
                    }

                    continue;
                }

                foreach (var (variable, offset) in plan.Inputs)
                {
                    variable.CopyFittedInput(c, parent, position.AsSpan(offset, variable.CoordinateCount));
                }

                for (var i = 0; i < laws.Length; i++)
                {
                    DrawPrior(plan.Parameters[i], laws[i], variables[start + i], position, workspace, rng, c, d);
                }

                Run(steps, position, workspace);

                for (var i = 0; i < plan.Outputs.Length; i++)
                {
                    var output = variables[outputStart + i];
                    output.Store(c, d, workspace.AsSpan(offsets[i], output.Length), ParameterTransform.Identity);
                }

                var increment = 0.0;
                for (var i = plan.Outputs.Length; i < firstInput; i++)
                {
                    var terms = workspace.AsSpan(offsets[i], roots[i].Length);
                    var sum = terms.Length == 1 ? terms[0] : InterleavedSums.Sum(terms);
                    // Only a row with zero likelihood can give a sum of minus infinity.
                    if (double.IsNegativeInfinity(sum) && !terms.Contains(double.NegativeInfinity))
                    {
                        throw new ArithmeticException($"The log likelihood overflowed at chain {c}, draw {d}.");
                    }

                    increment = ParameterDraws.AddLogWeight(increment, sum);
                }

                // Minus infinity rules a draw out for good. A scale that rounded to zero gives it too, but says nothing
                // about the draw. An input that the distribution refuses never gives a finite density.
                if (!double.IsFinite(increment))
                {
                    CheckInputs(plan.Continuous, workspace, offsets.AsSpan(firstInput), c, d);
                }

                raw[c * draws + d] = source.Accumulate(c, parent, increment);
            }
        }

        return new UpdatedPosterior(source, variables, [.. source.Parameters, .. plan.Parameters], raw, seed, smooth, token, plan);
    }
}
