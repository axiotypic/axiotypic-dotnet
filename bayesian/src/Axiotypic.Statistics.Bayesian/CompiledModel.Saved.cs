// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

// Draws from a file share no objects with a model that the caller declares again. These checks compare what the file
// holds. It names the distribution of each response, but does not hold the priors, the formulas or the data.
public sealed partial class CompiledModel
{
    // Another processor can round differently. Rounding adds to this if the covariance of a process is nearly singular.
    private const double RecomputedTolerance = 1e-6;

    // How much another processor changes the elements of a covariance, as a part of its largest element. With 300 points
    // or fewer and three other sets of processor instructions, no result needed more than 4 times the machine epsilon.
    private const double CovarianceRounding = 10 * DoubleConstants.MachineEpsilon;

    // A curve that differs by more than this part of its size is not accepted. If rounding can explain the difference, the
    // check cannot tell whether the model is another one.
    private const double MostCurveRounding = 0.05;

    // The same for a log density, for each point or unit of the density. Without a limit, two inputs that are almost equal
    // would make the covariance so close to singular that any density passes.
    private const double MostDensityRounding = 0.02;

    private static void CheckSavedBlock(ModelParameter block, ModelParameter? saved)
    {
        if (saved is null)
        {
            throw Mismatch($"The model has the parameter '{block.Name}', and the file has no parameter in that position.");
        }

        if (saved.Name != block.Name)
        {
            throw Mismatch($"The model has the parameter '{block.Name}' where the file has '{PlanText.Escape(saved.Name)}'. " +
                "Declare the parameters in the same order.");
        }

        if (saved.Length != block.Length)
        {
            throw Mismatch($"'{block.Name}' has length {block.Length} in the model and {saved.Length} in the file.");
        }

        if (saved.Transform != block.Transform)
        {
            throw Mismatch($"'{block.Name}' has the transform {block.Transform} in the model and {saved.Transform} in the file.");
        }

        if (saved.Bounds != block.Bounds)
        {
            throw Mismatch($"'{block.Name}' has different bounds in the model and the file.");
        }

        if (!block.ColumnSupports.AsSpan().SequenceEqual(saved.ColumnSupports))
        {
            throw Mismatch($"The columns of '{block.Name}' have different transforms or bounds in the file.");
        }

        if (!SameSchema(block.Schema, saved.Schema))
        {
            throw Mismatch($"The design of '{block.Name}' has other columns, centers or scales in the file. " +
                "Build it from the training rows, or use the schema in the file.");
        }

        if (!SameGroups(block.ProportionGroups, saved.ProportionGroups))
        {
            throw Mismatch($"The groups of '{block.Name}' have other keys or another order in the file.");
        }

        CheckSavedDimension(block.Name, block.Dimension, saved.Dimension);
    }

    internal ResponseRecord[] RecordResponses() => Array.ConvertAll(_observations, ResponseRecord.From);

    // Neither the parameters nor the draws show which likelihood they came from. The model can leave out a response, or
    // write the likelihood of a regression by hand, so compare only what both have.
    private void CheckSavedResponses(ParameterDraws source)
    {
        // A redeclared model usually keeps the order. Index by name only if a response moved or was omitted.
        Dictionary<string, ObservedFactor>? byName = null;
        for (var i = 0; i < source.Responses.Length && _observations.Length != 0; i++)
        {
            var saved = source.Responses[i];
            var observed = i < _observations.Length ? _observations[i] : null;
            if (observed?.Name != saved.Name)
            {
                byName ??= _observations.ToDictionary(item => item.Name, StringComparer.Ordinal);
                if (!byName.TryGetValue(saved.Name, out observed))
                {
                    continue;
                }
            }

            var response = ResponseRecord.From(observed);
            if (response.Distribution != saved.Distribution)
            {
                throw Differs(Distribution(response), Distribution(saved));
            }

            if (response.Link is not { } link || saved.Link is not { } other)
            {
                continue;
            }

            if (link != other)
            {
                throw Differs($"the link {link}", $"the link {other}");
            }

            if (response.Offset != saved.Offset)
            {
                throw Differs(Offset(response), Offset(saved));
            }

            ArgumentException Differs(string model, string file) =>
                Mismatch($"The response '{saved.Name}' has {model} in the model and {file} in the file.");
        }

        static string Distribution(ResponseRecord response) =>
            response.Distribution is { } name ? $"the distribution '{PlanText.Escape(name)}'" : "log likelihoods and no distribution";

        static string Offset(ResponseRecord response) => response.Offset switch
        {
            OffsetKind.LogExposure => "a log exposure",
            OffsetKind.Fixed => "a fixed offset",
            _ => "no offset",
        };
    }

    private static void CheckSavedDimension(string name, Dimension? dimension, Dimension? saved)
    {
        if (dimension?.Name != saved?.Name || dimension?.Length != saved?.Length)
        {
            throw Mismatch($"'{name}' has another dimension in the file.");
        }

        CheckSavedBasis(name, dimension, saved);

        if (!SameGroups(dimension?.Groups, saved?.Groups))
        {
            throw Mismatch($"The groups of '{name}' have other keys, or another order, in the file.");
        }

        // If only one has names, positions are all there is to compare.
        if (dimension?.ElementNames is { } names && saved?.ElementNames is { } others && !names.SequenceEqual(others))
        {
            throw Mismatch($"The elements of '{name}' have other names, or another order, in the file.");
        }

        if (!SameGroups(dimension?.RowGroups, saved?.RowGroups) || !SameGroups(dimension?.ColumnGroups, saved?.ColumnGroups))
        {
            throw Mismatch($"The groups of '{name}' have other keys in the file.");
        }
    }

    // The same coefficients on another interval give another curve, and nothing in their values shows that.
    private static void CheckSavedBasis(string name, Dimension? dimension, Dimension? saved)
    {
        if (dimension?.Basis is not { } basis)
        {
            if (saved?.Basis is not null)
            {
                throw Mismatch($"'{name}' belongs to an approximate curve in the file, and not in the model.");
            }

            return;
        }

        if (saved?.Basis is not { } other)
        {
            throw Mismatch($"'{name}' belongs to an approximate curve in the model, and the file has no interval for it.");
        }

        if (basis.Center != other.Center || basis.HalfWidth != other.HalfWidth)
        {
            throw Mismatch(FormattableString.Invariant(
                $"The interval of '{name}' has the center {basis.Center} and the half-width {basis.HalfWidth} in the model, ") +
                FormattableString.Invariant($"and {other.Center} and {other.HalfWidth} in the file."));
        }
    }

    // The parameters alone do not show how the design of calculated coefficients or of a varying block encodes its rows,
    // which group has which of the effects that add up to zero, which answers a threshold separates, where a latent curve
    // has its points, or how an approximate curve calculates its length scale and variance.
    private void CheckSavedOutputs(ParameterDraws source, VariableDraws[] inputs, CancellationToken token)
    {
        var curves = new List<(int Output, VariableDraws Saved)>();
        for (var i = 0; i < Outputs.Count; i++)
        {
            var output = Outputs[i];
            if (output.EffectColumn is null && output.Schema is null && !output.IsCurve && !output.IsThresholds && !output.IsZeroSum)
            {
                continue;
            }

            var saved = source.FindVariable(output.Name)
                ?? throw Mismatch($"The draws omit '{output.Name}', which shows whether they fit this model.");
            CheckSavedDimension(output.Name, output.Dimension, saved.Dimension);
            if (output.IsCurve)
            {
                curves.Add((i, saved));
            }
            else if (output.EffectColumn is not null && (saved.EffectColumn is not { } column || column.Index != output.EffectColumn.Index ||
                !SameSchema(output.EffectColumn.Owner, saved.EffectSchema)))
            {
                throw Mismatch($"The varying block of '{output.Name}' has other columns, centers or scales in the file. " +
                    "Build it from the training rows, or use the schema in the file.");
            }
            else if (output.Schema is not null && !SameSchema(output.Schema, saved.Schema))
            {
                throw Mismatch($"The design of '{output.Name}' has other columns, centers or scales in the file. " +
                    "Build it from the training rows, or use the schema in the file.");
            }
        }

        if (curves.Count != 0)
        {
            CheckSavedCurves(source, inputs, curves, token);
        }

        CheckSavedFunctions(source, inputs, token);
    }

    // A file holds neither the code of a custom function nor a sign that the model had one. It can hold results that
    // depend on the function, so calculate those again. A result that the caller did not keep cannot be compared.
    private void CheckSavedFunctions(ParameterDraws source, VariableDraws[] inputs, CancellationToken token)
    {
        var recorded = new List<(NamedOutput Output, VariableDraws Saved, string Function, double[] Accepted)>();
        foreach (var output in Outputs)
        {
            // The model can declare the same calculation for other rows. That does not show another function.
            if (Order([output.Expression.Unnamed]).Find(node => node.Operation == Operation.Custom) is { } node &&
                source.FindVariable(output.Name) is { } saved && saved.Length == output.Expression.Length)
            {
                recorded.Add((output, saved, node.Function!.Name, AcceptedDifferences(saved)));
            }
        }

        if (recorded.Count == 0)
        {
            return;
        }

        var plan = CompileSteps([.. recorded.Select(item => item.Output.Expression)], out var size, out _, out var offsets);
        var position = new double[CoordinateCount];
        var workspace = new double[size];
        for (var row = 0; row < source.Chains * source.Draws; row++)
        {
            token.ThrowIfCancellationRequested();
            var (chain, draw) = Math.DivRem(row, source.Draws);
            if (source.IsExcluded(chain, draw))
            {
                continue;
            }

            RestorePosition(inputs, position, chain, draw);
            Run(plan, position, workspace);
            for (var i = 0; i < recorded.Count; i++)
            {
                var (_, saved, function, accepted) = recorded[i];
                var values = saved.Row(chain, draw);
                for (var j = 0; j < values.Length; j++)
                {
                    var value = workspace[offsets[i] + j];
                    if (!values[j].Equals(value) && !(Math.Abs(values[j] - value) <= accepted[j]))
                    {
                        throw Mismatch($"'{saved.Name}' depends on the function '{PlanText.Escape(function)}' and has other " +
                            $"values in the file, first at chain {chain}, draw {draw}. Use the same function, inputs and data. " +
                            "If the calculation is meant to be another one, give it another name.");
                    }
                }
            }
        }

        // The values can have different units, so compare each one with the largest that it has in any draw.
        double[] AcceptedDifferences(VariableDraws saved)
        {
            var accepted = new double[saved.Length];
            for (var row = 0; row < source.Chains * source.Draws; row++)
            {
                var (chain, draw) = Math.DivRem(row, source.Draws);
                if (source.IsExcluded(chain, draw))
                {
                    continue;
                }

                var values = saved.Row(chain, draw);
                for (var j = 0; j < values.Length; j++)
                {
                    accepted[j] = double.IsFinite(values[j])
                        ? Math.Max(accepted[j], RecomputedTolerance * Math.Abs(values[j]))
                        : accepted[j];
                }
            }

            return accepted;
        }
    }

    // Compare every draw. If the length scale of a draw is short, a point can move and leave the curve of that draw the same.
    private void CheckSavedCurves(ParameterDraws source, VariableDraws[] inputs,
        List<(int Output, VariableDraws Saved)> curves, CancellationToken token)
    {
        // The other calculations of the model have no part in this comparison, and they can be large.
        var expressions = curves.Select(curve => Outputs[curve.Output].Expression).ToArray();
        var plan = CompileSteps(expressions, out var size, out _, out var offsets);
        var position = new double[CoordinateCount];
        var workspace = new double[size];
        for (var row = 0; row < source.Chains * source.Draws; row++)
        {
            token.ThrowIfCancellationRequested();
            var (chain, draw) = Math.DivRem(row, source.Draws);

            // Only an excluded draw can have no values. A finite log weight can regain mass in a later update.
            if (source.IsExcluded(chain, draw))
            {
                continue;
            }

            RestorePosition(inputs, position, chain, draw);
            foreach (var step in plan)
            {
                var output = workspace.AsSpan(step.Start, step.Node.Length);
                step.Forward(position, workspace, output);
                if (step.Node.Process is { } process && !Numerics.VectorKernels.AllFinite(output))
                {
                    throw CannotFactor(process, chain, draw);
                }
            }

            for (var curve = 0; curve < curves.Count; curve++)
            {
                var saved = curves[curve].Saved;
                var values = workspace.AsSpan(offsets[curve], saved.Length);
                var difference = 0.0;
                for (var i = 0; i < values.Length; i++)
                {
                    difference = Math.Max(difference, Math.Abs(saved.ChainValues(chain)[draw, i] - values[i]));
                }

                // The tolerance costs more than the curve, and the same processor gives the same bits.
                if (difference != 0)
                {
                    var (accepted, rounding) = CurveTolerance(plan, expressions[curve], values, workspace);
                    if (!(difference <= accepted))
                    {
                        throw difference <= rounding
                            ? CannotCompare($"curve '{saved.Name}'", chain, draw)
                            : Mismatch(saved.Dimension is { HoldsCoefficients: true }
                                ? $"The model calculates other values for '{saved.Name}' than the file has. " +
                                    "Use the same formulas and fixed values for the length scale and the variance."
                                : $"The curve '{saved.Name}' has other values in the file. " +
                                    "Use the same inputs, kernel, jitter and fixed parameters.");
                    }
                }
            }
        }
    }

    // A marginal process predicts from the training data. The file has no data, but it has the log density of each
    // original draw, which depends on the data. A selection loses the link from a row to its transition.
    private void CheckSavedDensity(ParameterDraws source, VariableDraws[] inputs, CancellationToken token)
    {
        if (source.Sampler is not { } sampler || source.ParticleRows)
        {
            return;
        }

        var copies = source.Draws / sampler.Options.Draws;
        var position = new double[CoordinateCount];
        var gradient = new double[CoordinateCount];
        var workspace = new double[WorkspaceLength];
        for (var chain = 0; chain < source.Chains; chain++)
        {
            for (var draw = 0; draw < sampler.Options.Draws; draw++)
            {
                token.ThrowIfCancellationRequested();
                RestorePosition(inputs, position, chain, draw * copies);

                // The gradient takes several times as long as the density, and only the tolerance needs it.
                var saved = sampler.Statistics(chain)[draw].LogDensity;
                var recomputed = EvaluateDensity(position, workspace);
                if (Math.Abs(saved - recomputed) <= RecomputedTolerance * Math.Max(1, Math.Abs(saved)))
                {
                    continue;
                }

                var density = EvaluateCore(position, gradient, workspace, null, 1, out var rejection);
                if (rejection.Process is { } process)
                {
                    throw CannotFactor(process, chain, draw * copies);
                }

                var difference = Math.Abs(saved - density);
                var (accepted, rounding) = double.IsFinite(density) ? DensityTolerance(saved, workspace) : (0, 0);
                if (!(difference <= accepted))
                {
                    throw difference <= rounding
                        ? CannotCompare("log density", chain, draw * copies)
                        : Mismatch("The log density of the model differs from the one in the file. " +
                            "Use the same priors, likelihood and training data.");
                }
            }
        }
    }

    // The largest difference to accept, and the largest that rounding can explain. Both follow the size of the curve, so
    // they mean the same in any unit of measurement.
    private static (double Accepted, double Rounding) CurveTolerance(Step[] plan, Expr curve, ReadOnlySpan<double> values,
        ReadOnlySpan<double> workspace)
    {
        var size = Math.Abs(TensorPrimitives.MaxMagnitude(values));
        var rounding = 0.0;
        foreach (var step in plan)
        {
            if (step.Node.Process is not null && step.Node == curve.Left)
            {
                size = Math.Max(size, Factor(step, workspace)[0]);
                rounding = CurveRounding(step, workspace);
            }
        }

        return (size * (RecomputedTolerance + Math.Min(MostCurveRounding, rounding)), size * (RecomputedTolerance + rounding));
    }

    // Call this after Evaluate, which leaves the values and then the derivatives of the density in the workspace.
    private (double Accepted, double Rounding) DensityTolerance(double saved, ReadOnlySpan<double> workspace)
    {
        var rounding = 0.0;
        var size = Math.Max(1, Math.Abs(saved));
        var points = 0;
        foreach (var step in _steps)
        {
            points += step.Node.Process?.Inputs.Length ?? 0;
            if (step.Node.Process is { Latent: true })
            {
                var slopes = workspace.Slice(_size + step.Start, step.Node.Length);
                rounding += Factor(step, workspace)[0] * CurveRounding(step, workspace) * PinnedPrimitives.SumOfMagnitudes(slopes);
            }
            else if (step.Node.Process is { } process)
            {
                // For residuals r and a = K^-1 r, a perturbation E of K changes the log density to first order
                // by (a'Ea - trace(K^-1 E)) / 2. Bound the two terms separately.
                var lower = Factor(step, workspace);
                var weights = workspace.Slice(step.Start - process.Inputs.Length, process.Inputs.Length).ToArray();

                // Scale before the solve, because the square of a weight can be too large for a double.
                PinnedPrimitives.Multiply(weights, lower[0], weights);
                GaussianProcessFactor.SolveTranspose(lower, weights);
                rounding += CovarianceRounding *
                    (ScaledInverseTrace(lower, weights.Length) + PinnedPrimitives.SumOfSquares(weights));
            }
        }

        var tolerance = RecomputedTolerance * size;
        return (tolerance + Math.Min(rounding, MostDensityRounding * Math.Max(size, points)), tolerance + rounding);
    }

    private static double CurveRounding(Step step, ReadOnlySpan<double> workspace) =>
        CovarianceRounding * ScaledInverseTrace(Factor(step, workspace), step.Node.Length);

    private static ReadOnlySpan<double> Factor(Step step, ReadOnlySpan<double> workspace)
    {
        var process = step.Node.Process!;
        return workspace.Slice(step.Start - process.WorkspaceLength, process.Inputs.Length * process.Inputs.Length);
    }

    // The first variance times the sum of the inverse eigenvalues, which is large if the covariance is nearly singular.
    // The diagonal of the factor does not always show that.
    private static double ScaledInverseTrace(ReadOnlySpan<double> lower, int count)
    {
        var unit = new double[count];
        var column = new double[count];
        var trace = 0.0;
        for (var i = 0; i < count; i++)
        {
            unit[i] = lower[0];
            GaussianProcessFactor.SolveLower(lower, unit, column);
            unit[i] = 0;
            trace += PinnedPrimitives.SumOfSquares(column);
        }

        return trace;
    }

    private static bool SameSchema(DesignSchema? first, DesignSchema? second) =>
        ReferenceEquals(first, second) ||
        (first is not null && second is not null && SameText(new ModelSchema(first), new ModelSchema(second)));

    private static bool SameGroups(GroupIndex? first, GroupIndex? second) =>
        ReferenceEquals(first, second) ||
        (first is not null && second is not null &&
            (first.SharesLevels(second) || SameText(new ModelSchema(null, [first]), new ModelSchema(null, [second]))));

    // The saved form has every property that gives a column or a key its meaning.
    private static bool SameText(ModelSchema first, ModelSchema second)
    {
        try
        {
            return Text(first).AsSpan().SequenceEqual(Text(second));
        }
        catch (NotSupportedException)
        {
            // A schema with no saved form cannot be the one in the file.
            return false;
        }

        static byte[] Text(ModelSchema schema)
        {
            // The writer replaces text that is not valid Unicode, so two different names could look equal.
            foreach (var column in schema.Population?.Columns ?? [])
            {
                SavedJson.CheckText(column.DisplayName, "The name of a column");
            }

            foreach (var input in schema.Population?.Inputs ?? [])
            {
                SavedJson.CheckText(input.Name, "The name of an input");
                input.CheckSaved();
            }

            foreach (var group in schema.Groups)
            {
                SavedJson.CheckText(group.Name, "The name of a group");
                group.CheckSaved();
            }

            var buffer = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(buffer))
            {
                SchemaFormat.Write(writer, schema);
            }

            return buffer.WrittenSpan.ToArray();
        }
    }

    // Rounding on another processor can also make a nearly singular covariance impossible to factor. That does not show
    // that the model is another one.
    private static ArithmeticException CannotFactor(GaussianProcessNode process, int chain, int draw) =>
        new($"{process.FailureMessage} Failed at chain {chain}, draw {draw} of the file.");

    private static ArithmeticException CannotCompare(string value, int chain, int draw) =>
        new($"The {value} of the model differs from the one in the file at chain {chain}, draw {draw}. The covariance is so " +
            "close to singular that rounding on another processor can explain this, so the check cannot show whether the " +
            "model is the same. Check the model and its training data, and fit it again with a larger jitter.");

    private static ArgumentException Mismatch(string message) =>
        new("The draws come from a file and do not match this model. " + message);
}
