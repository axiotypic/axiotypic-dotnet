// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    // Each operation runs as one kernel over its whole slice. Elementwise arithmetic gives the same bits as
    // the scalar operators. The sums that it takes for a broadcast operand run in element order. A node that stands for
    // several operations says in its kernel how it adds.
    // A late step is a factor in blocks or an addition that needs one. Its value is known only after the reverse pass,
    // which does not read it.
    // The active inputs are those of a function from the caller that depend on a parameter.
    // The log-sum inputs are the elements that reach a result through a log-sum, or null if none does.
    private readonly record struct Step(Expr Node, int Start, int Left, int Right, bool LeftActive, bool RightActive,
        bool[]? ActiveInputs, RowBlocks? Blocks, RowSum? Sum, bool Late, bool AllowsLogOfZero, bool[]? LogSumInputs)
    {
        // Whether ForwardWhole runs the operation, because it cannot run for a range of its rows. ForwardRows runs the others.
        private bool IsWhole { get; } = Node.Operation is Operation.Parameter or Operation.Fitted
            or Operation.GaussianProcess or Operation.MultivariateNormal or Operation.SpectralWeights
            or Operation.LogProportions or Operation.ZeroSum or Operation.Multinomial or Operation.MultinomialOfLog
            or Operation.Custom or Operation.Concat or Operation.CumulativeSum or Operation.Sum or Operation.LogSumExp
            or Operation.Categorical or Operation.Thresholds;

        internal void Forward(ReadOnlySpan<double> position, Span<double> values, Span<double> output)
        {
            if (Sum is not null)
            {
                Sum.Forward(0, values, default, output);
                return;
            }

            var x = values.Slice(Left, Node.Left?.Length ?? 0);
            var y = Node.Right is { } right ? values.Slice(Right, right.Length) : default;
            if (!IsWhole)
            {
                ForwardRows(Node, 0, x, y, output);
            }
            else if (!ForwardWhole(position, values, x, y, output))
            {
                return;
            }

            RefuseOverflow(x, y, output, 0, output.Length);
        }

        // Returns whether the result needs the check for an overflow. Keep these operations out of Forward and Reverse, which
        // run for every step. There, the code of one operation makes the steps of all the others slower, and a model with few
        // rows spends much of its time between the steps.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool ForwardWhole(ReadOnlySpan<double> position, Span<double> values, ReadOnlySpan<double> x,
            ReadOnlySpan<double> y, Span<double> output)
        {
            switch (Node.Operation)
            {
                case Operation.Parameter:
                case Operation.Fitted:
                    position.Slice(Node.Offset, Node.Length).CopyTo(output);
                    return false;
                case Operation.GaussianProcess:
                    var process = Node.Process!;
                    process.Forward(x, y, values[(Start - process.WorkspaceLength)..Start], output);
                    break;
                case Operation.MultivariateNormal:
                    var normal = Node.Multivariate!;
                    normal.Forward(x, y, values[(Start - normal.WorkspaceLength)..Start], output);
                    break;
                case Operation.SpectralWeights:
                    Node.Weights!.Forward(x, output);
                    break;
                case Operation.LogProportions:
                    StickBreaking.LogProportions(x, output);
                    break;
                case Operation.ZeroSum:
                    ZeroSumKernels.Effects(x, output);
                    break;
                case Operation.Multinomial or Operation.MultinomialOfLog:
                    Multinomial.LogTerms(Node, x, output);
                    break;
                case Operation.Custom:
                    var function = Node.Function!;
                    function.Forward(x, values[(Start - function.WorkspaceLength)..Start], output);
                    break;
                case Operation.Concat:
                    x.CopyTo(output);
                    y.CopyTo(output[x.Length..]);
                    return false;
                case Operation.CumulativeSum:
                    var total = new CompensatedSum();
                    for (var i = 0; i < x.Length; i++)
                    {
                        total.Add(x[i]);
                        output[i] = total.Value;
                    }

                    break;
                case Operation.Sum:
                    output[0] = InterleavedSums.Sum(x);
                    break;
                case Operation.LogSumExp:
                    output[0] = LogSumKernels.LogSumExp(x);
                    return false;
                case Operation.Categorical:
                    Node.Categorical!.Forward(x, Node.Indices, Node.Data, output);
                    break;
                case Operation.Thresholds:
                    OrderedLogisticKernels.Thresholds(x, y, output);
                    return false;
                default:
                    throw new InvalidOperationException("Unknown graph operation.");
            }

            return true;
        }

        /// <summary>Checks consecutive rows of this step. Every span holds all rows.</summary>
        internal void RefuseOverflow(ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> output, int first, int count)
        {
            // Only log-sums use a step that allows a log of zero, so check all of it. Anything can use the others. There an
            // element that reaches no log-sum must keep its value.
            if (AllowsLogOfZero || LogSumInputs is not null)
            {
                RefuseOverflow(Node, x, y, output, AllowsLogOfZero ? default : LogSumInputs, first, count);
            }
        }

        // Replaces each infinity that no log of zero caused with NaN. A finite calculation that overflows or divides by
        // zero has no value to pass on, and a log-sum must not take what follows from it for a probability of zero. The
        // steps before this one had the same check, so an infinite operand comes from a log of zero. That includes plus
        // infinity, as in −(−ln(0)). NaN goes through every later step that reads it.
        // Checks the elements in the range that the fifth argument marks, or all of the range if it is empty.
        internal static void RefuseOverflow(Expr node, ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> output,
            ReadOnlySpan<bool> elements, int first, int count)
        {
            var isLogBinomial = node.Operation == Operation.BinomialOfLog;
            // A lookup and the check of a log probability only copy their operand.
            if ((GivesLogOfZero(node) && !isLogBinomial) || node.Operation is Operation.Gather or Operation.LogProbability
                || Numerics.VectorKernels.AllFinite(output.Slice(first, count)))
            {
                return;
            }

            for (var i = first; i < first + count; i++)
            {
                if (!double.IsInfinity(output[i]) || (!elements.IsEmpty && !elements[i]))
                {
                    continue;
                }

                // The operand is the log of a probability. Below 0 the log probability of every count is finite.
                var isLogOfZero = isLogBinomial
                    ? x[x.Length == 1 ? 0 : i] is not (< 0 and > double.NegativeInfinity)
                    // A quotient by zero has no value, even if a log of zero is the dividend.
                    : ReadsInfinity(node, x, y, i, output.Length)
                        && (node.Operation != Operation.Divide || y[y.Length == 1 ? 0 : i] != 0);
                if (!isLogOfZero)
                {
                    output[i] = double.NaN;
                }
            }
        }

        // Whether a value that the row depends on is infinite. A density with an impossible term asks this at every
        // position, so answer for plain arithmetic without a list of the operands. The operands can be one block of the
        // rows, but only for a sum, a difference or a log-sum.
        private static bool ReadsInfinity(Expr node, ReadOnlySpan<double> x, ReadOnlySpan<double> y, int row, int rows)
        {
            return node.Operation is Operation.Add or Operation.Subtract or Operation.Multiply or Operation.Divide
                or Operation.Negate or Operation.Sum or Operation.LogAddExp
                ? IsInfinite(x) || IsInfinite(y)
                : ElementDependencies.ReadsInfinity(node, row, x, y);

            bool IsInfinite(ReadOnlySpan<double> operand) => operand.Length == rows
                ? double.IsInfinity(operand[row])
                : operand.ContainsAny(double.NegativeInfinity, double.PositiveInfinity);
        }

        // Writes consecutive rows of a node, starting at the given row. An operand with one value per row holds the
        // same rows. Any other operand is whole.
        internal static void ForwardRows(Expr node, int first, ReadOnlySpan<double> x, ReadOnlySpan<double> y,
            Span<double> output)
        {
            switch (node.Operation)
            {
                case Operation.Constant:
                    Rows(node, 0, first, output.Length).CopyTo(output);
                    return;
                case Operation.Dot:
                    VectorKernels.MultiplyByColumns(node.Data.AsSpan(first), node.Length, x, output);
                    return;
                case Operation.Gather:
                    var indices = node.Indices.AsSpan(first, output.Length);
                    for (var i = 0; i < output.Length; i++)
                    {
                        output[i] = x[indices[i]];
                    }

                    return;
                case Operation.LogProbability:
                    x.CopyTo(output);
                    node.Check!.Verify(output, first);
                    return;
                case Operation.Add:
                    VectorKernels.Add(x, y, output);
                    return;
                case Operation.Subtract:
                    VectorKernels.Subtract(x, y, output);
                    return;
                case Operation.Multiply:
                    VectorKernels.Multiply(x, y, output);
                    return;
                case Operation.Divide:
                    VectorKernels.Divide(x, y, output);
                    return;
                case Operation.Max:
                case Operation.Min:
                    VectorKernels.Extremum(x, y, output, node.Operation == Operation.Max);
                    return;
                case Operation.LogAddExp:
                    LogSumKernels.LogAddExp(x, y, output);
                    return;
                case Operation.Negate:
                    VectorKernels.Negate(x, output);
                    return;
                case Operation.Exp:
                    ExponentialKernels.Exp(x, output);
                    return;
                case Operation.Sqrt:
                    PinnedPrimitives.Sqrt(x, output);
                    return;
                case Operation.Expm1:
                    for (var i = 0; i < output.Length; i++)
                    {
                        output[i] = BinomialKernels.ExpMinusOne(x[i]);
                    }

                    return;
                case Operation.Log1mExp:
                    for (var i = 0; i < output.Length; i++)
                    {
                        output[i] = BinomialKernels.LogOneMinusExp(x[i]);
                    }

                    return;
                case Operation.Log:
                    PinnedPrimitives.Log(x, output);
                    return;
                case Operation.PartialCorrelation:
                    for (var i = 0; i < output.Length; i++)
                    {
                        output[i] = Math.Tanh(0.5 * x[i]);
                    }

                    return;
                case Operation.LogSechSquaredHalf:
                    for (var i = 0; i < output.Length; i++)
                    {
                        output[i] = 2 * PartialCorrelation.LogSechHalf(x[i]);
                    }

                    return;
                case Operation.Logistic:
                    VectorFunctions.Logistic(x, output);
                    return;
                case Operation.BetaShapeFromLogit:
                    BetaShapes.FromLogit(x, y, output);
                    return;
                case Operation.BetaShapeFromCloglog:
                case Operation.BetaShapeFromCloglogSurvival:
                    CloglogKernels.BetaShape(node.Operation, x, y, output);
                    return;
                case Operation.ScaledLogistic:
                    var interval = new Interval(node.Data![0], node.Data[1]);
                    for (var i = 0; i < output.Length; i++)
                    {
                        output[i] = interval.FromCoordinate(x[i]);
                    }

                    return;
                case Operation.LogLogistic:
                    VectorFunctions.LogLogistic(x, output);
                    return;
                case Operation.Phi:
                    NormalKernels.Probability(x, output);
                    return;
                case Operation.LogPhi:
                    NormalKernels.LogProbability(x, output);
                    return;
                case Operation.InverseCloglog:
                case Operation.LogInverseCloglog:
                case Operation.CloglogSurvival:
                case Operation.LogCloglogSurvival:
                    CloglogKernels.Evaluate(node.Operation, x, output);
                    return;
                case Operation.LogGamma:
                    BetaKernels.LogGamma(x, output);
                    return;
                case Operation.GammaLog:
                case Operation.GammaData:
                case Operation.InverseGammaData:
                case Operation.GammaScaleLog:
                case Operation.GammaScaleData:
                    GammaKernels.Evaluate(node, x, y, output);
                    return;
                case Operation.StudentT:
                case Operation.HalfStudentTLog:
                    StudentTKernels.Evaluate(node, x, y, output);
                    return;
                case Operation.StudentTMean:
                case Operation.HalfStudentTMean:
                    StudentTKernels.Mean(node.Operation == Operation.HalfStudentTMean, x, y, output);
                    return;
                case Operation.ValueRange:
                    node.Ranges!.Evaluate(x, y, output);
                    return;
                case Operation.NormalPrior:
                    NormalDensityKernels.LogDensity(x, node.Data, output);
                    return;
                case Operation.NormalData:
                    NormalDensityKernels.LogDataDensity(Rows(node, 0, first, output.Length), x, y[0], output);
                    return;
                case Operation.NegativeBinomialLog when node.Repeated is { } repeated
                    && NegativeBinomialKernels.TryLogProbability(repeated, first, Rows(node, 0, first, output.Length), x, y[0],
                        output):
                    return;
                case Operation.NegativeBinomial:
                case Operation.NegativeBinomialLog:
                    NegativeBinomialKernels.Evaluate(node.Operation == Operation.NegativeBinomialLog,
                        Rows(node, 0, first, output.Length), Rows(node, 1, first, output.Length),
                        node.Indices is null ? default : node.Indices.AsSpan(first, output.Length), x, y, output);
                    return;
                case Operation.BetaLogit:
                    // The right operand joins the first shape to the second.
                    var split = node.Right!.Left!.Length;
                    BetaKernels.LogDensity(x, y[..split], y[split..], output);
                    return;
                case Operation.BetaProbit:
                case Operation.BetaCloglog:
                    BetaPredictorKernels.LogDensity(node.Operation, x, y[..x.Length], y[x.Length..], output);
                    return;
                case Operation.BetaData:
                    BetaKernels.LogDataDensity(Rows(node, 0, first, output.Length), Rows(node, 1, first, output.Length),
                        x, y, output);
                    return;
                case Operation.BetaBinomial:
                    BetaKernels.LogProbability(Rows(node, 0, first, output.Length), Rows(node, 1, first, output.Length),
                        Rows(node, 2, first, output.Length), x, y, output);
                    return;
                case Operation.Binomial:
                    BinomialKernels.LogProbability(node.Data, x, isLog: false, output);
                    return;
                case Operation.BinomialOfLog:
                    BinomialKernels.LogProbability(node.Data, x, isLog: true, output);
                    return;
                case Operation.BinomialOfLogit:
                    BinomialKernels.LogitTerms(x, Rows(node, 0, first, output.Length), Rows(node, 1, first, output.Length),
                        Rows(node, 2, first, output.Length), output);
                    return;
                case Operation.BinomialOfProbit:
                    NormalKernels.LogCounts(x, Rows(node, 0, first, output.Length), Rows(node, 1, first, output.Length),
                        Rows(node, 2, first, output.Length), output);
                    return;
                case Operation.BinomialOfCloglog:
                    CloglogKernels.LogCounts(x, Rows(node, 0, first, output.Length), Rows(node, 1, first, output.Length),
                        Rows(node, 2, first, output.Length), output);
                    return;
                case Operation.PoissonRange:
                    PoissonRangeKernels.LogProbability(Rows(node, 0, first, output.Length), Rows(node, 1, first, output.Length),
                        Rows(node, 2, first, output.Length), x, y, output);
                    return;
                case Operation.OrderedLogistic:
                    OrderedLogisticKernels.LogProbability(x, y, node.Indices.AsSpan(first, output.Length),
                        node.Indices.AsSpan(node.Length + first, output.Length),
                        node.Indices.AsSpan((2 * node.Length) + first, output.Length), output);
                    return;
                case Operation.Poisson when node.Right is not null:
                    PoissonKernels.LogProbabilityOfLog(Rows(node, 0, first, output.Length),
                        Rows(node, 1, first, output.Length), x, y, output);
                    return;
                case Operation.Poisson:
                    PoissonKernels.LogProbability(Rows(node, 0, first, output.Length), Rows(node, 1, first, output.Length),
                        x, output);
                    return;
                default:
                    throw new InvalidOperationException("Unknown graph operation.");
            }
        }

        // Returns whether a function from the caller gave finite derivatives. Read this after the reverse step. An expression
        // such as a maximum can drop a derivative, and the gradient then does not show it.
        internal bool SuppliedFiniteDerivatives(ReadOnlySpan<double> derivatives) => ActiveInputs is not { } active ||
            Node.Function!.HasFiniteDerivatives(derivatives[(Start - Node.Function.WorkspaceLength)..Start], active);

        // Only a function from the caller writes to the values, and only to its own scratch.
        internal void Reverse(Span<double> values, Span<double> derivatives, Span<double> gradient)
        {
            var width = Node.Left?.Length ?? 0;
            ReadOnlySpan<double> upstream = derivatives.Slice(Start, Node.Length);
            switch (Node.Operation)
            {
                case Operation.Parameter:
                    upstream.CopyTo(gradient[Node.Offset..]);
                    return;
                // A fitted row is fixed throughout a trajectory. Its derivatives are
                // outside the Hamiltonian state and need not be representable.
                case Operation.Fitted:
                case Operation.Constant:
                    return;
            }

            // Derivatives of an operand without parameters never reach the gradient.
            if (!LeftActive && !RightActive)
            {
                return;
            }

            if (Sum is not null)
            {
                Sum.Reverse(0, upstream, values, default, derivatives, default, derivatives);
                return;
            }

            var dx = derivatives.Slice(Left, width);
            var dy = RightActive ? derivatives.Slice(Right, Node.Right!.Length) : default;
            ReadOnlySpan<double> x = values.Slice(Left, width);
            ReadOnlySpan<double> y = Node.Right is { } right ? values.Slice(Right, right.Length) : default;
            if (IsWhole)
            {
                ReverseWhole(values, derivatives, upstream, x, y, dx, dy);
                return;
            }

            ReverseRows(Node, 0, upstream, values.Slice(Start, Node.Length), x, y, LeftActive ? dx : default, dy);
        }

        // The reverse of ForwardWhole.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void ReverseWhole(Span<double> values, Span<double> derivatives, ReadOnlySpan<double> upstream,
            ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> dx, Span<double> dy)
        {
            switch (Node.Operation)
            {
                case Operation.GaussianProcess:
                    var process = Node.Process!;
                    var scratch = (Start - process.WorkspaceLength)..Start;
                    process.Reverse(x, y, values[scratch], upstream, derivatives[scratch], dx, dy);
                    return;
                case Operation.MultivariateNormal:
                    var normal = Node.Multivariate!;
                    var range = (Start - normal.WorkspaceLength)..Start;
                    normal.Reverse(x, y, values[range], upstream, derivatives[range], LeftActive ? dx : default, dy);
                    return;
                case Operation.SpectralWeights:
                    var weights = Node.Weights!;
                    weights.Reverse(x, upstream, derivatives[(Start - weights.WorkspaceLength)..Start], dx);
                    return;
                case Operation.LogProportions:
                    StickBreaking.AccumulateDerivatives(x, upstream, dx);
                    return;
                case Operation.ZeroSum:
                    ZeroSumKernels.AccumulateDerivatives(upstream, dx);
                    return;
                case Operation.Multinomial or Operation.MultinomialOfLog:
                    Multinomial.AccumulateDerivatives(Node, x, upstream, dx);
                    return;
                case Operation.Custom:
                    var function = Node.Function!;
                    var space = (Start - function.WorkspaceLength)..Start;
                    function.Reverse(x, values[space], values.Slice(Start, Node.Length), upstream, derivatives[space], dx);
                    return;
                case Operation.Concat:
                    if (LeftActive)
                    {
                        VectorKernels.Accumulate(dx, upstream[..x.Length]);
                    }

                    if (RightActive)
                    {
                        VectorKernels.Accumulate(dy, upstream[x.Length..]);
                    }

                    return;
                case Operation.Sum:
                    VectorKernels.Add(dx, upstream, dx);
                    return;
                case Operation.CumulativeSum:
                    // Input i appears once in each total from i to the end.
                    var total = new CompensatedSum();
                    for (var i = upstream.Length - 1; i >= 0; i--)
                    {
                        total.Add(upstream[i]);
                        dx[i] += total.Value;
                    }

                    return;
                case Operation.LogSumExp:
                    LogSumKernels.AccumulateLogSumExpDerivative(dx, upstream[0], x);
                    return;
                case Operation.Categorical:
                    Node.Categorical!.Reverse(x, Node.Indices, upstream, dx);
                    return;
                case Operation.Thresholds:
                    OrderedLogisticKernels.AccumulateThresholdDerivatives(upstream, x.Length, LeftActive ? dx : default, dy);
                    return;
                default:
                    throw new InvalidOperationException("Unknown graph operation.");
            }
        }

        // Adds the derivatives of the rows that ForwardRows wrote. An operand without parameters has an empty target.
        internal static void ReverseRows(Expr node, int first, ReadOnlySpan<double> upstream, ReadOnlySpan<double> output,
            ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> dx, Span<double> dy)
        {
            var leftActive = !dx.IsEmpty;
            var rightActive = !dy.IsEmpty;
            switch (node.Operation)
            {
                case Operation.Dot:
                    // The derivative with respect to the vector is the transposed matrix times the adjoint.
                    for (var j = 0; j < dx.Length; j++)
                    {
                        var column = Rows(node, j, first, upstream.Length);
                        var sum = dx[j] + PinnedPrimitives.Dot(column, upstream);
                        if (!double.IsFinite(sum))
                        {
                            // The products can overflow on their own and still cancel against the adjoint that
                            // other terms have left. Add them to it one at a time, in row order.
                            sum = dx[j];
                            for (var i = 0; i < column.Length; i++)
                            {
                                sum += column[i] * upstream[i];
                            }
                        }

                        dx[j] = sum;
                    }

                    return;
                case Operation.Gather when node.Runs is { } runs:
                    runs.Accumulate(dx, 1, node.Indices, upstream, default, first);
                    return;
                case Operation.Gather:
                    var indices = node.Indices.AsSpan(first, upstream.Length);
                    for (var i = 0; i < upstream.Length; i++)
                    {
                        dx[indices[i]] += upstream[i];
                    }

                    return;
                case Operation.Add:
                    if (leftActive)
                    {
                        VectorKernels.Accumulate(dx, upstream);
                    }

                    if (rightActive)
                    {
                        VectorKernels.Accumulate(dy, upstream);
                    }

                    return;
                case Operation.Subtract or Operation.Divide when ReferenceEquals(node.Left, node.Right):
                    // x − x and x / x are constant wherever the forward pass accepts them. Accumulating
                    // opposite contributions separately can erase earlier derivatives or overflow on 1 / x.
                    return;
                case Operation.Subtract:
                    if (leftActive)
                    {
                        VectorKernels.Accumulate(dx, upstream);
                    }

                    if (rightActive)
                    {
                        VectorKernels.AccumulateNegated(dy, upstream);
                    }

                    return;
                case Operation.Multiply:
                    if (leftActive)
                    {
                        VectorKernels.AccumulateProduct(dx, upstream, y);
                    }

                    if (rightActive)
                    {
                        VectorKernels.AccumulateProduct(dy, upstream, x);
                    }

                    return;
                case Operation.LogAddExp:
                    LogSumKernels.AccumulateLogAddExpDerivatives(upstream, x, y, dx, dy);
                    return;
                case Operation.BetaShapeFromLogit:
                    BetaShapes.AccumulateDerivatives(upstream, x, output, dx, dy);
                    return;
                case Operation.BetaShapeFromCloglog:
                case Operation.BetaShapeFromCloglogSurvival:
                    CloglogKernels.AccumulateShapeDerivatives(node.Operation, x, y, upstream, dx, dy);
                    return;
                case Operation.Max:
                case Operation.Min:
                    VectorKernels.AccumulateExtremumDerivatives(upstream, x, y, output, dx, dy);
                    return;
                case Operation.GammaLog:
                case Operation.GammaData:
                case Operation.InverseGammaData:
                case Operation.GammaScaleLog:
                case Operation.GammaScaleData:
                    GammaKernels.Evaluate(node, x, y, default, upstream, dx, dy);
                    return;
                case Operation.StudentT:
                case Operation.HalfStudentTLog:
                    StudentTKernels.Evaluate(node, x, y, default, upstream, dx, dy);
                    return;
                case Operation.ValueRange:
                    node.Ranges!.Evaluate(x, y, default, upstream, dx, dy);
                    return;
                case Operation.NormalPrior:
                    NormalDensityKernels.AccumulateDerivatives(upstream, x, node.Data, dx);
                    return;
                case Operation.NormalData:
                    NormalDensityKernels.AccumulateDataDerivatives(upstream, Rows(node, 0, first, upstream.Length), x, y[0], dx, dy);
                    return;
                case Operation.NegativeBinomialLog when node.Repeated is { } repeated
                    && NegativeBinomialKernels.TryAccumulateDerivatives(upstream, repeated, first,
                        Rows(node, 0, first, upstream.Length), x, y[0], dx, dy):
                    return;
                case Operation.NegativeBinomial:
                case Operation.NegativeBinomialLog:
                    NegativeBinomialKernels.Evaluate(node.Operation == Operation.NegativeBinomialLog,
                        Rows(node, 0, first, upstream.Length), default,
                        node.Indices is null ? default : node.Indices.AsSpan(first, upstream.Length),
                        x, y, default, upstream, dx, dy);
                    return;
                case Operation.BetaLogit:
                    var split = node.Right!.Left!.Length;
                    BetaKernels.AccumulateDensityDerivatives(upstream, x, y[..split], y[split..], dx,
                        rightActive ? dy[..split] : default, rightActive ? dy[split..] : default);
                    return;
                case Operation.BetaProbit:
                case Operation.BetaCloglog:
                    // The shapes are constants.
                    BetaPredictorKernels.AccumulateDerivatives(node.Operation, upstream, x, y[..x.Length], y[x.Length..], dx);
                    return;
                case Operation.BetaData:
                    BetaKernels.AccumulateDataDerivatives(upstream, Rows(node, 0, first, upstream.Length), x, y, dx, dy);
                    return;
                case Operation.BetaBinomial:
                    BetaKernels.AccumulateProbabilityDerivatives(upstream, Rows(node, 0, first, upstream.Length),
                        Rows(node, 1, first, upstream.Length), x, y, dx, dy);
                    return;
                case Operation.PoissonRange:
                    PoissonRangeKernels.AccumulateDerivatives(upstream, Rows(node, 0, first, upstream.Length),
                        Rows(node, 2, first, upstream.Length), x, output, node.Right is not null, node.Right is null ? dx : dy);
                    return;
                case Operation.OrderedLogistic:
                    OrderedLogisticKernels.AccumulateDerivatives(upstream, x, y, node.Indices.AsSpan(first, upstream.Length),
                        node.Indices.AsSpan(node.Length + first, upstream.Length),
                        node.Indices.AsSpan((2 * node.Length) + first, upstream.Length), dx, dy);
                    return;
                case Operation.Poisson when node.Right is not null:
                    // The rate is the exponential of the right operand, so both depend on the same parameters.
                    VectorKernels.AccumulateNegated(dx, upstream);
                    VectorKernels.AccumulateProduct(dy, upstream, Rows(node, 0, first, upstream.Length));
                    return;
                case Operation.Divide:
                    DivideReverse(upstream, output, dx, dy, x, y);
                    return;
            }

            // The remaining operations are unary, so only the left operand is active.
            switch (node.Operation)
            {
                case Operation.LogProbability:
                    VectorKernels.Accumulate(dx, upstream);
                    return;
                case Operation.Negate:
                    VectorKernels.AccumulateNegated(dx, upstream);
                    return;
                case Operation.Exp:
                    VectorFunctions.AccumulateExponentialSlopes(dx, upstream, x, output);
                    return;
                case Operation.Sqrt:
                    for (var i = 0; i < dx.Length; i++)
                    {
                        dx[i] += output[i] == 0 ? 0 : upstream[i] / (2 * output[i]);
                    }

                    return;
                case Operation.Expm1:
                    for (var i = 0; i < dx.Length; i++)
                    {
                        // Adding one back to the result would lose the negative tail.
                        dx[i] += x[i] < BinomialKernels.SmallLogProbability
                            ? GammaFunctions.ScaledExp(x[i], upstream[i], 1) : upstream[i] * Math.Exp(x[i]);
                    }

                    return;
                case Operation.Log1mExp:
                    for (var i = 0; i < dx.Length; i++)
                    {
                        // Divide the weight directly. The reciprocal alone can overflow near zero. Far below zero,
                        // 1 - exp(x) rounds to one and the denominator exp(-x) - 1 can overflow.
                        if (upstream[i] != 0)
                        {
                            dx[i] -= x[i] < BinomialKernels.SmallLogProbability
                                ? GammaFunctions.ScaledExp(x[i], upstream[i], 1) : upstream[i] / BinomialKernels.ExpMinusOne(-x[i]);
                        }
                    }

                    return;
                case Operation.Log:
                    for (var i = 0; i < dx.Length; i++)
                    {
                        // The log of zero reaches this pass only where a log-sum gave it no weight. A slope that
                        // overflowed further up makes the upstream value NaN, which must still reject the position.
                        dx[i] += x[i] == 0 && upstream[i] == 0 ? 0 : upstream[i] / x[i];
                    }

                    return;
                case Operation.LogGamma:
                    BetaKernels.AccumulateLogGammaDerivative(dx, upstream, x);
                    return;
                case Operation.Binomial:
                    BinomialKernels.AccumulateDerivatives(upstream, node.Data, x, isLog: false, dx);
                    return;
                case Operation.BinomialOfLog:
                    BinomialKernels.AccumulateDerivatives(upstream, node.Data, x, isLog: true, dx);
                    return;
                case Operation.BinomialOfLogit:
                    BinomialKernels.AccumulateLogitDerivatives(x, Rows(node, 0, first, upstream.Length),
                        Rows(node, 1, first, upstream.Length), upstream, dx);
                    return;
                case Operation.BinomialOfProbit:
                    NormalKernels.AccumulateCountDerivatives(x, Rows(node, 0, first, upstream.Length),
                        Rows(node, 1, first, upstream.Length), upstream, dx);
                    return;
                case Operation.BinomialOfCloglog:
                    CloglogKernels.AccumulateCountDerivatives(x, Rows(node, 0, first, upstream.Length),
                        Rows(node, 1, first, upstream.Length), upstream, dx);
                    return;
                case Operation.Poisson:
                    PoissonKernels.AccumulateDerivatives(upstream, Rows(node, 0, first, upstream.Length), x, dx);
                    return;
                case Operation.PartialCorrelation:
                    for (var i = 0; i < dx.Length; i++)
                    {
                        var e = Math.Exp(-Math.Abs(x[i]));
                        dx[i] += upstream[i] * (2 * e / ((1 + e) * (1 + e)));
                    }

                    return;
                case Operation.LogSechSquaredHalf:
                    for (var i = 0; i < dx.Length; i++)
                    {
                        dx[i] -= upstream[i] * Math.Tanh(0.5 * x[i]);
                    }

                    return;
                case Operation.LogLogistic:
                    VectorFunctions.AccumulateLogLogisticDerivative(dx, upstream, x);
                    return;
                case Operation.Phi:
                    NormalKernels.AccumulateProbabilityDerivative(dx, upstream, x);
                    return;
                case Operation.LogPhi:
                    NormalKernels.AccumulateLogProbabilityDerivative(dx, upstream, x);
                    return;
                case Operation.InverseCloglog:
                case Operation.LogInverseCloglog:
                case Operation.CloglogSurvival:
                case Operation.LogCloglogSurvival:
                    CloglogKernels.AccumulateDerivatives(node.Operation, x, upstream, dx);
                    return;
                case Operation.Logistic:
                    // Preserve small derivatives even when the positive-tail probability rounds to one.
                    VectorFunctions.AccumulateLogisticDerivative(dx, upstream, x);
                    return;
                case Operation.ScaledLogistic:
                    var interval = new Interval(node.Data![0], node.Data[1]);
                    for (var i = 0; i < dx.Length; i++)
                    {
                        dx[i] += upstream[i] * interval.Derivative(x[i]);
                    }

                    return;
                default:
                    throw new InvalidOperationException("Unknown graph operation.");
            }
        }

        // The data of a node are one or more columns with a value for each of its rows.
        private static ReadOnlySpan<double> Rows(Expr node, int column, int first, int count) =>
            node.Data.AsSpan(checked((column * node.Length) + first), count);

        private static void DivideReverse(ReadOnlySpan<double> upstream, ReadOnlySpan<double> quotients, Span<double> dx,
            Span<double> dy, ReadOnlySpan<double> x, ReadOnlySpan<double> y)
        {
            var leftActive = !dx.IsEmpty;
            var rightActive = !dy.IsEmpty;
            var sx = x.Length == 1 ? 0 : 1;
            if (rightActive && y.Length == 1)
            {
                // Hold the derivative of a common denominator in a register.
                var denominator = y[0];
                var sum = dy[0];
                for (var i = 0; i < upstream.Length; i++)
                {
                    var scaled = upstream[i] / denominator;
                    if (leftActive)
                    {
                        dx[i * sx] += scaled;
                    }

                    sum -= DivisionContribution(upstream[i], scaled, quotients[i], x[i * sx], denominator);
                }

                dy[0] = sum;
                return;
            }

            var sy = y.Length == 1 ? 0 : 1;
            for (var i = 0; i < upstream.Length; i++)
            {
                var scaled = upstream[i] / y[i * sy];
                if (leftActive)
                {
                    dx[i * sx] += scaled;
                }

                if (rightActive)
                {
                    dy[i * sy] -= DivisionContribution(upstream[i], scaled, quotients[i], x[i * sx], y[i * sy]);
                }
            }
        }

        private static double DivisionContribution(double upstream, double scaled, double quotient, double x, double y)
            => double.IsNormal(scaled) && double.IsNormal(quotient) ? scaled * quotient : DivisionContribution(upstream, x, y);

        // For d(x/y)/dy, either upstream/y or x/y may leave the normal range even
        // though upstream*x/y² fits. Combine the exponents only after the mantissas.
        private static double DivisionContribution(double upstream, double x, double y)
        {
            if (x == 0 || upstream == 0 || !double.IsFinite(upstream))
            {
                return upstream * x;
            }

            var u = Math.ILogB(upstream);
            var a = Math.ILogB(x);
            var b = Math.ILogB(y);
            var denominator = Math.ScaleB(y, -b);
            // Divide twice to avoid rounding the squared denominator before division.
            var ratio = Math.ScaleB(x, -a) / denominator;
            return Math.ScaleB((Math.ScaleB(upstream, -u) * ratio) / denominator, u + a - (2 * b));
        }
    }
}
