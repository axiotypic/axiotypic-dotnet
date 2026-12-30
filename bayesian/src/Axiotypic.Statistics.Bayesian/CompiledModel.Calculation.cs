// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    /// <summary>Gets the identity of the model that declared the parameters, or null for an update graph.</summary>
    internal object? Owner { get; init; }

    /// <summary>Calculates one quantity at every joint draw of an existing fit or prior.</summary>
    /// <remarks>
    /// This follows <see cref="Model.Calculate"/>, for the parameters and the density of this snapshot. Compiling the
    /// model again for each quantity takes time, so use a snapshot to calculate several.
    /// </remarks>
    /// <inheritdoc cref="Model.Calculate" path="/param|/returns"/>
    /// <exception cref="ArgumentException">
    /// The expression belongs to another model or uses a parameter declared after this snapshot, the name is blank, or the
    /// dimension does not match the expression. Or the draws do not match the model, omit a parameter or come from a fit
    /// with another density.
    /// </exception>
    /// <exception cref="ArithmeticException">A value is not finite.</exception>
    public VariableDraws Calculate(ParameterDraws source, string name, Expr value, Dimension? dimension = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        dimension = Model.CheckCalculation(Owner, value, dimension);
        cancellationToken.ThrowIfCancellationRequested();

        var plan = CompileSteps([value], out var size, out _, out var offsets);
        var offsetsInUse = new HashSet<int>();
        foreach (var step in plan)
        {
            if (step.Node.Operation != Operation.Parameter)
            {
                continue;
            }

            if (step.Node.Offset >= CoordinateCount)
            {
                throw new ArgumentException("The expression uses a parameter that was declared after this model was " +
                    "compiled. Compile the model again and fit it.", nameof(value));
            }

            offsetsInUse.Add(step.Node.Offset);
        }

        // Check every parameter, as predictions do, but read only those in the expression.
        var bound = Bind(source, cancellationToken);
        if (HasDifferentFittedDensity(source))
        {
            throw new ArgumentException("The data, priors or log factors of this model differ from those of the original " +
                "fit. Use the compiled model that you fitted, or fit this one.", nameof(source));
        }

        var inputs = bound.Zip(Parameters).Where(pair => offsetsInUse.Contains(pair.Second.Offset)).ToArray();
        var result = new VariableDraws(source.Chains, source.Draws, name, value.Length, dimension, null, derived: true);
        var position = new double[CoordinateCount];
        var workspace = new double[size];
        var values = workspace.AsSpan(offsets[0], value.Length);
        for (var chain = 0; chain < source.Chains; chain++)
        {
            for (var draw = 0; draw < source.Draws; draw++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (source.SkipPrediction(chain, draw, simulate: false))
                {
                    result.MarkExcluded(chain, draw);
                    continue;
                }

                foreach (var (variable, block) in inputs)
                {
                    variable.RestorePosition(chain, draw, position.AsSpan(block.Offset, block.Length));
                }

                RunOutputs(plan, position, workspace, chain, draw);
                CheckFinite(name, values, chain, draw);
                result.Store(chain, draw, values, ParameterTransform.Identity);
            }
        }

        return result.WithEstimation(source.Importance?.Normalized, source.Order);
    }

    private static void CheckFinite(string name, ReadOnlySpan<double> values, int chain, int draw)
    {
        if (Numerics.VectorKernels.AllFinite(values))
        {
            return;
        }

        var element = 0;
        while (double.IsFinite(values[element]))
        {
            element++;
        }

        var position = values.Length == 1 ? "" : $", element {element}";
        throw new ArithmeticException($"The value of '{name}' is not finite at chain {chain}, draw {draw}{position}.");
    }
}
