# Reverse-mode differentiation

This development project builds fixed-shape matrix expressions for `float` and `double`. It references Numerics and is
excluded from packaging. The Bayesian sampler continues to use its own evaluator.

Compile a graph once, evaluate it with different data, then propagate a loss gradient from
the output back to all input and parameter slots. The plan interprets an array of operations
and uses caller-owned storage. It does not generate code at runtime.

## Train a binary classifier

The example predicts a logit for each of two observations. The first parameter is the slope,
the second is the intercept. At zero, the mean loss is log(2) and the parameter gradient is
[−0.5, 0]. One SGD step raises the slope to 0.05.

```csharp
using Axiotypic.Numerics.AutomaticDifferentiation;
using Axiotypic.Numerics.Optimization;

var graph = new DifferentiationGraph();
var x = graph.Input(2, 1);
var w = graph.Parameter(1, 1);
var b = graph.Parameter(1, 1);
var plan = graph.Compile<double>(graph.Add(graph.MatMul(x, w), b));
var state = Optimizers.Sgd(0.1).Start<double>([0, 0]);
var workspace = new double[plan.WorkspaceLength];
var seed = new double[plan.Output.Length];

var pass = plan.Forward([-1, 1], state.Parameters, workspace);
double loss = Losses.BinaryCrossEntropyFromLogits(pass.Output, [0, 1], seed);
var gradients = pass.Backward(seed);
state.Step(gradients.Parameters);
```

The [batch loss](../../Optimization.md#batch-losses) includes the reduction in its score gradient. Pass it to `Backward`
without dividing by the batch size again. Apply an [optimizer update](../../Optimization.md#stochastic-gradient-updates)
after collecting the full parameter gradient.

## Share a parameter in F#

For a scalar output, `Backward()` supplies a seed of one. The two uses of `p` contribute
to the same two gradient entries. The result is [4, −6].

```fsharp
open System
open Axiotypic.Numerics.AutomaticDifferentiation

let derivative () =
    let graph = DifferentiationGraph()
    let p = graph.Parameter(1, 2)
    let plan = graph.Compile<single>(graph.Sum(graph.Multiply(p, p)))
    let workspace = Array.zeroCreate<single> plan.WorkspaceLength
    let pass = plan.Forward(ReadOnlySpan<single>.Empty, ReadOnlySpan<single>([| 2.f; -3.f |]), workspace.AsSpan())
    pass.Backward().Parameters.ToArray()
```

## Choose a precision in generic code

`Compile` accepts `float` and `double`, and throws `NotSupportedException` for another type such as `Half`. Call
`DifferentiationGraph.IsSupported<T>()` to find out first. It needs no graph. The answer covers only `Compile`, so a
training loop also asks `Losses` and `StochasticOptimizer`, as in the
[optimization guide](../../Optimization.md#choose-a-precision-in-generic-code).

Both examples return the derivative of x², which is 6 at 3. They calculate with `double` because `Half` is not
supported.

```csharp
using System.Numerics;
using Axiotypic.Numerics.AutomaticDifferentiation;

double slope = Slope<Half>(3); // 6

static double Slope<T>(double at) where T : struct, IFloatingPointIeee754<T>
{
    if (!DifferentiationGraph.IsSupported<T>())
    {
        return Slope<double>(at);
    }

    var graph = new DifferentiationGraph();
    var x = graph.Input(1, 1);
    var plan = graph.Compile<T>(graph.Multiply(x, x));
    var pass = plan.Forward([T.CreateChecked(at)], [], new T[plan.WorkspaceLength]);
    return double.CreateChecked(pass.Backward().Inputs[0]);
}
```

```fsharp
open System
open System.Numerics
open Axiotypic.Numerics.AutomaticDifferentiation

let rec slope<'T when 'T: struct and 'T: (new: unit -> 'T) and 'T :> ValueType and 'T :> IFloatingPointIeee754<'T>>
    (at: double)
    : double =
    if not (DifferentiationGraph.IsSupported<'T>()) then
        slope<double> at
    else
        let graph = DifferentiationGraph()
        let x = graph.Input(1, 1)
        let plan = graph.Compile<'T>(graph.Multiply(x, x))
        let workspace = Array.zeroCreate<'T> plan.WorkspaceLength
        let input = [| 'T.CreateChecked at |]
        let pass = plan.Forward(ReadOnlySpan<'T>(input), ReadOnlySpan<'T>.Empty, workspace.AsSpan())
        Double.CreateChecked(pass.Backward().Inputs[0])

let atThree = slope<Half> 3.0 // 6.0
```

## Shapes and derivatives

All shapes have two positive dimensions. A scalar is 1 × 1. Inputs and parameters each have their own flat buffer. Slots
occupy consecutive blocks in declaration order within that buffer. `Offset` and `Length` are element counts. Each matrix
is row-major. Declare a parameter once and reuse that slot wherever the model shares a weight.

| Operation | Forward | Reverse for upstream derivative D |
| --- | --- | --- |
| `MatMul(X, W)` | XW with matching inner dimensions | Add DWᵀ to the gradient of X and XᵀD to that of W |
| `Add(A, B)` | Elementwise sum | Add D to both gradients |
| `Multiply(A, B)` | Elementwise product | Multiply D by the other operand for each gradient |
| `Relu(X)` | Positive part of X | Pass D through only where X is positive, including zero derivative at X = 0 |
| `Sum(X)` | Sum of all elements | Broadcast the scalar derivative to every element |
| `GatherRows(X, indices)` | Copy the selected rows in order | Sum contributions at repeated indices |

For addition and elementwise multiplication, each dimension must agree or one operand must have length one along that
dimension. Reverse evaluation sums across each expanded dimension. Gather indices are fixed at construction. Compiling
snapshots the declared slots, skips unreachable operations and gives unused slots zero gradients. Compile a separate
plan for a different batch shape, including a short last batch.

## Buffer lifetime and errors

- Allocate at least `WorkspaceLength` elements, separate from the exact-length input and
  parameter buffers. Compilation assigns offsets and reuses equal-sized temporary blocks
  after their last consumer. Values required in reverse stay separate from the derivatives.
- The evaluation borrows all three buffers. Keep them unchanged while using it. A new
  `Forward` with the same workspace invalidates all earlier views. For concurrent calls,
  use one workspace per evaluation. Graph construction is single-threaded.
- For an output Y and a fixed seed D of the same flattened length, `Backward(D)` computes
  the derivative of the sum of elementwise products of D and Y. It never constructs a
  full Jacobian. The output itself is a valid seed. A seed cannot overlap derivative storage.
- Each reverse pass starts fresh. Gradient views expire on the next reverse pass or reuse of
  the workspace. Copy them first if needed later. Updating the optimizer can invalidate its
  parameter view, so finish every reverse pass before stepping.
- Invalid shapes, mismatched graphs, nonfinite inputs or seeds and insufficient workspace raise argument exceptions. An
  arithmetic overflow in either pass raises `OverflowException`, and so does a matrix, buffer or workspace of more than
  2,147,483,647 elements. `Backward()` raises `InvalidOperationException` if the output is not a scalar.
- The default value of `Evaluation<T>`, `Evaluation<double>()` in F#, holds no forward pass. Its output is empty, and
  both `Backward` methods raise `InvalidOperationException` whatever the seed. Call `Forward` first.
- Discard affected views after an error. The next forward pass can reuse the same workspace.
- Matrix products, sums and gradient accumulation use the selected precision. The order of their sums depends on the
  processor's vector width, so rounding can differ between machines. This normally affects only the last digits. If
  large positive and negative terms nearly cancel, it can affect the whole result, and a small gradient can become zero.
  Terms near the largest finite number can overflow in one order and cancel in another.

[Reference cases](../../test/Axiotypic.Numerics.Tests/ReferenceValues/reverse_mode.py)
check a tied two-layer network against NumPy and SciPy.
[Random graphs](../../test/Axiotypic.Numerics.AutomaticDifferentiation.Tests/RandomGraphTests.cs)
check every operation and broadcast shape against a direct evaluation. See the
[performance measurements](../../benchmarks/Differentiation-performance.md) for a comparison
with hand-written forward and reverse operations.
