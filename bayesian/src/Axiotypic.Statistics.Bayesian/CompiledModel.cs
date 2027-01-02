// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A model that is ready to sample. It evaluates the log density of a position and its gradient.</summary>
/// <remarks>
/// A position lists parameter values on the scales the sampler uses, such as ln(x) for a positive parameter x.
/// The log density includes the adjustment for this change of scale. The gradient gives the slope of that log
/// density along each coordinate while the other coordinates stay fixed.
/// <para>
/// The forward pass retains each intermediate value. The backward pass adds all downstream contributions
/// before visiting a shared operand. See Baydin et al., Automatic Differentiation in Machine Learning
/// (2018), section 3.2, https://jmlr.org/papers/v18/17-468.html.
/// A sum over many rows runs a block of rows at a time. The blocks depend only on the model.
/// </para>
/// </remarks>
public sealed partial class CompiledModel : ISharedLogDensity
{
    private readonly Step[] _steps;
    private readonly List<ModelParameter>? _freeVectors;
    private readonly int _firstLate;
    private readonly int _size;

    private readonly Step[] _outputSteps;
    private readonly int[] _outputOffsets;

    // Fitted inputs occupy fixed slots interleaved with new coordinates. Some inputs
    // are needed only for prediction, and a prediction-only batch may have no density.
    internal CompiledModel(UpdatePlan plan)
        : this(plan.Target ?? Expr.Constant(0), plan.CoordinateCount, plan.Parameters, plan.Outputs, null,
            plan.Outcomes, [], plan.DensityId)
    { }

    internal CompiledModel(Expr root, int coordinateCount, ModelParameter[] parameters, NamedOutput[] outputs,
        ParameterPrior[]? priors, OutcomeSpec[] outcomes, ObservedFactor[] observations, object densityId,
        List<ModelParameter>? freeVectors = null)
    {
        _freeVectors = freeVectors;
        _observations = observations;
        DensityId = densityId;
        _priors = priors;
        _outcomes = outcomes;
        CoordinateCount = coordinateCount;
        Parameters = Array.AsReadOnly(parameters);

        _steps = CompileSteps([root], out _size, out var connected, out _, useBlocks: true);
        if (connected != parameters.Sum(block => block.Length))
        {
            throw UnusedParameter();
        }

        // Keep derived quantities off the gradient path and out of every leapfrog step.
        Outputs = Array.AsReadOnly(outputs);
        _outputSteps = CompileSteps(outputs.Select(o => o.Expression).ToArray(),
            out var length, out _, out _outputOffsets);
        OutputWorkspaceLength = length;
        var late = Array.FindIndex(_steps, step => step.Late);
        _firstLate = late < 0 ? _steps.Length : late;
        var factors = _steps.Select(step => step.Blocks).OfType<RowBlocks>().ToArray();
        WorkspaceLength = checked((2 * _size) + factors.Select(blocks => blocks.WorkspaceLength).DefaultIfEmpty().Max());
        RepaysWorkers = Array.Exists(factors, blocks => blocks.RepaysWorkers);
    }

    internal IReadOnlyList<NamedOutput> Outputs { get; }
    internal int OutputWorkspaceLength { get; }

    internal void EvaluateOutputs(ReadOnlySpan<double> position, Span<double> workspace, VariableDraws[] variables,
        int chain, int draw, int start)
    {
        RunOutputs(_outputSteps, position, workspace, chain, draw);
        for (var i = 0; i < Outputs.Count; i++)
        {
            var values = workspace.Slice(_outputOffsets[i], Outputs[i].Expression.Length);
            variables[start + i].Store(chain, draw, values, ParameterTransform.Identity);
        }
    }

    // Runs the forward plan of calculations that a user named. The caller checks that the results are finite.
    private static void RunOutputs(Step[] plan, ReadOnlySpan<double> position, Span<double> workspace, int chain, int draw)
    {
        foreach (var step in plan)
        {
            var result = workspace.Slice(step.Start, step.Node.Length);
            step.Forward(position, workspace, result);
            if (step.Node.Process is { } process && !Numerics.VectorKernels.AllFinite(result))
            {
                throw new ArithmeticException($"{process.FailureMessage} Failed at chain {chain}, draw {draw}.");
            }
        }
    }

    /// <summary>Draws parameters and named calculations from this snapshot of the model.</summary>
    /// <remarks>
    /// Uses the settings, starting coordinates and cancellation behavior of
    /// <see cref="Model.Sample(NutsOptions, IReadOnlyList{double[]}, CancellationToken)"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Direct gathers in the density omit an element of a free vector
    /// with no other use in the density.</exception>
    public Posterior Sample(NutsOptions options, IReadOnlyList<double[]>? initialPositions = null,
        CancellationToken cancellationToken = default)
        => NutsSampler.Sample(this, options, initialPositions, cancellationToken).ToPosterior(cancellationToken);

    /// <inheritdoc/>
    public int CoordinateCount { get; }

    /// <summary>Gets the parameters in the order of their coordinates in an unconstrained position.</summary>
    public IReadOnlyList<ModelParameter> Parameters { get; }

    /// <summary>Gets the number of doubles needed for the values and their derivatives.</summary>
    public int WorkspaceLength { get; }

    // Whether more than one worker can make an evaluation faster.
    internal bool RepaysWorkers { get; }

    /// <summary>Returns the log density and writes its gradient using a private pooled workspace.</summary>
    /// <remarks>
    /// Supply one value per coordinate in <see cref="Parameters"/> order. Concurrent calls can share the model.
    /// A rejected position gives negative infinity and fills the gradient with NaN.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The spans overlap or either length differs from <see cref="CoordinateCount"/>.
    /// </exception>
    /// <exception cref="ArithmeticException">
    /// A custom log probability is above zero. See <see cref="Model.ObserveLogLikelihoods"/>.
    /// </exception>
    /// <example>
    /// For a standard normal prior the log density is a constant minus x² / 2. Its slope at x = 2 is −2.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// var model = new Model();
    /// model.Parameter("x", new Normal(0, 1));
    /// var target = model.Compile();
    /// var gradient = new double[target.CoordinateCount];
    /// double logDensity = target.Evaluate([2.0], gradient);
    /// System.Console.WriteLine(gradient[0]); // -2
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    ///
    /// let model = Model()
    /// model.Parameter("x", Normal(0., 1.)) |&gt; ignore
    /// let target = model.Compile()
    /// let gradient = Array.zeroCreate&lt;float&gt; target.CoordinateCount
    /// let logDensity = target.Evaluate(ReadOnlySpan [| 2. |], Span gradient)
    /// printfn "%g" gradient[0]  // -2
    /// </code>
    /// </example>
    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        => Evaluate(position, gradient, workers: 1, out _);

    double IDiagnosedLogDensity.Evaluate(ReadOnlySpan<double> position, Span<double> gradient, out Rejection rejection)
        => Evaluate(position, gradient, workers: 1, out rejection);

    bool ISharedLogDensity.RepaysWorkers => RepaysWorkers;

    double ISharedLogDensity.Evaluate(ReadOnlySpan<double> position, Span<double> gradient, int workers, out Rejection rejection)
        => Evaluate(position, gradient, workers, out rejection);

    // The number of workers does not change the result.
    internal double Evaluate(ReadOnlySpan<double> position, Span<double> gradient, int workers, out Rejection rejection)
    {
        var buffer = ArrayPool<double>.Shared.Rent(WorkspaceLength);
        try
        {
            return EvaluateCore(position, gradient, buffer.AsSpan(0, WorkspaceLength), workers > 1 ? buffer : null,
                workers, out rejection);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }
    }

    /// <summary>Returns the log density and writes its gradient using scratch space supplied by the caller.</summary>
    /// <param name="position">Unconstrained coordinates in <see cref="Parameters"/> order.</param>
    /// <param name="gradient">Receives one partial derivative per coordinate, in the same order.</param>
    /// <param name="workspace">Scratch space of at least <see cref="WorkspaceLength"/> doubles.</param>
    /// <exception cref="ArgumentException">
    /// Spans overlap, the workspace is too short, or the position or gradient length differs from
    /// <see cref="CoordinateCount"/>.
    /// </exception>
    /// <exception cref="ArithmeticException">
    /// A custom log probability is above zero. See <see cref="Model.ObserveLogLikelihoods"/>.
    /// </exception>
    /// <remarks>
    /// The three regions must be disjoint. A non-finite graph value or final gradient rejects the
    /// position, returning negative infinity and filling the gradient with NaN. The value and the gradient of
    /// some of the rows count as graph values. So does a derivative from a <see cref="Functions.Custom"/> function, for an
    /// input that depends on a parameter. <see cref="Functions.LogAddExp"/> says where negative infinity is allowed.
    /// </remarks>
    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient, Span<double> workspace)
        => EvaluateCore(position, gradient, workspace, null, 1, out _);

    // Other threads can use the workspace only as an array. Null keeps the evaluation on this thread.
    private double EvaluateCore(ReadOnlySpan<double> position, Span<double> gradient, Span<double> workspace,
        double[]? sharedWorkspace, int workers, out Rejection rejection)
    {
        if (position.Length != CoordinateCount)
        {
            throw new ArgumentException("Incorrect position length.", nameof(position));
        }

        if (gradient.Length != CoordinateCount || position.Overlaps(gradient))
        {
            throw new ArgumentException("Supply separate storage for the full gradient.", nameof(gradient));
        }

        if (workspace.Length < WorkspaceLength || workspace.Overlaps(position) || workspace.Overlaps(gradient))
        {
            throw new ArgumentException("Supply separate storage for the full workspace.", nameof(workspace));
        }

        var values = workspace[.._size];
        var derivatives = workspace.Slice(_size, _size);
        foreach (ref readonly var step in _steps.AsSpan())
        {
            if (!step.Late && !TryForward(step, position, values))
            {
                rejection = new Rejection(FiniteDensity: false, step.Node.Process);
                return Reject(gradient);
            }
        }

        derivatives.Clear();
        derivatives[^1] = 1;
        for (var i = _steps.Length - 1; i >= 0; i--)
        {
            ref readonly var step = ref _steps[i];
            if (step.Blocks is not { } blocks)
            {
                step.Reverse(values, derivatives, gradient);
                if (!step.SuppliedFiniteDerivatives(derivatives))
                {
                    rejection = new Rejection(FiniteDensity: true, Process: null);
                    return Reject(gradient);
                }

                continue;
            }

            var factor = sharedWorkspace is not null && blocks.RepaysWorkers
                ? blocks.Evaluate(sharedWorkspace, _size, workers)
                : blocks.Evaluate(values, derivatives, workspace[(2 * _size)..]);
            if (!double.IsFinite(factor))
            {
                rejection = new Rejection(FiniteDensity: false, Process: null);
                return Reject(gradient);
            }

            values[step.Start] = factor;
        }

        for (var i = _firstLate; i < _steps.Length; i++)
        {
            ref readonly var step = ref _steps[i];
            if (step.Late && step.Blocks is null && !TryForward(step, position, values))
            {
                rejection = new Rejection(FiniteDensity: false, Process: null);
                return Reject(gradient);
            }
        }

        rejection = default;
        if (!Numerics.VectorKernels.AllFinite(gradient))
        {
            rejection = new Rejection(FiniteDensity: true, Process: null);
            return Reject(gradient);
        }

        return values[^1];
    }

    // Check the same forward values as EvaluateCore. A later step can turn an infinity back into a finite
    // total. Only factors in blocks run their rows backward, so the workspace holds no usable gradient.
    private double EvaluateDensity(ReadOnlySpan<double> position, Span<double> workspace)
    {
        var values = workspace[.._size];
        foreach (ref readonly var step in _steps.AsSpan())
        {
            if (step.Blocks is { } blocks)
            {
                values[step.Start] = blocks.Evaluate(values, workspace.Slice(_size, _size), workspace[(2 * _size)..]);
                if (!double.IsFinite(values[step.Start]))
                {
                    return double.NegativeInfinity;
                }
            }
            else if (!TryForward(step, position, values))
            {
                return double.NegativeInfinity;
            }
        }

        return values[^1];
    }

    // Evaluates one step and returns whether every value is finite, or a log of zero where the step allows one.
    private static bool TryForward(in Step step, ReadOnlySpan<double> position, Span<double> values)
    {
        var output = values.Slice(step.Start, step.Node.Length);
        step.Forward(position, values, output);
        return IsAccepted(output, step.AllowsLogOfZero);
    }

    private static bool IsAccepted(ReadOnlySpan<double> values, bool allowsLogOfZero)
    {
        if (Numerics.VectorKernels.AllFinite(values))
        {
            return true;
        }

        if (!allowsLogOfZero)
        {
            return false;
        }

        foreach (var value in values)
        {
            // This is false for NaN too.
            if (!(value < double.PositiveInfinity))
            {
                return false;
            }
        }

        return true;
    }

    private static double Reject(Span<double> gradient)
    {
        gradient.Fill(double.NaN);
        return double.NegativeInfinity;
    }
}
