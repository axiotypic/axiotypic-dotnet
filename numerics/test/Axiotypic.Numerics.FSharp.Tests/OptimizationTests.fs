// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.OptimizationTests

open System
open System.Numerics
open System.Numerics.Tensors
open System.Threading
open Axiotypic.Numerics.Optimization
open Xunit

[<Fact>]
let ``a span callback can return the objective and write the gradient together`` () =
    let objective =
        ObjectiveGradient(fun point gradient ->
            let x = point[0] - 2.0
            let y = point[1] + 1.0
            gradient[0] <- 2.0 * x
            gradient[1] <- 4.0 * y
            x * x + 2.0 * y * y)
    let initial = [| 0.0; 0.0 |]
    let options = LbfgsOptions(HistorySize = 3, GradientTolerance = 1e-8, InitialStep = Nullable 0.5)
    let fit = Lbfgs.Minimize(objective, ReadOnlySpan<float>(initial), options)
    Assert.Equal(SolverStatus.Converged, fit.Status)
    Assert.Equal(2.0, fit.Point.Span[0], 1e-8)
    Assert.Equal(-1.0, fit.Point.Span[1], 1e-8)
    Assert.Equal(0.0, initial[0])

[<Fact>]
let ``scalar searches accept functions and share position tolerances`` () =
    let options = ScalarSolverOptions(AbsoluteTolerance = 1e-10, RelativeTolerance = 0.0)
    let residual x = x * x - 2.0
    let square x = residual x ** 2.0
    let minimum = ScalarMinimization.Brent(square, 0.0, 2.0, options)
    let root = RootFinding.Brent(residual, 0.0, 2.0, options)
    let bisected = RootFinding.Bisection(residual, 0.0, 2.0, options)
    for result in [ minimum; root; bisected ] do
        Assert.True(result.Converged)
        Assert.Equal(sqrt 2.0, result.X, 1e-10)
    Assert.Equal(SolverStatus.InvalidBracket, RootFinding.Brent(residual, 2.0, 3.0).Status)

[<Fact>]
let ``a bound can stop one coordinate while another remains free`` () =
    let loss =
        ObjectiveGradient(fun point gradient ->
            let x = point[0] - 2.0
            let y = point[1] + 1.0
            gradient[0] <- x
            gradient[1] <- y
            0.5 * (x * x + y * y))
    let initial = ReadOnlySpan<float>([| 3.0; 2.0 |])
    let lower = ReadOnlySpan<float>([| 0.0; -infinity |])
    let upper = ReadOnlySpan<float>([| 1.0; infinity |])
    let fit = LbfgsB.Minimize(loss, initial, lower, upper)
    Assert.True(fit.Converged)
    Assert.Equal(1.0, fit.Point.Span[0])
    Assert.Equal(-1.0, fit.Point.Span[1], 1e-6)
    Assert.InRange(fit.ProjectedGradientNorm, 0.0, 1e-6)

[<Fact>]
let ``nonlinear least squares accepts analytic and numerical derivatives`` () =
    let model =
        ResidualFunction(fun point residuals ->
            let a, b = point[0], point[1]
            residuals[0] <- a - 2.0
            residuals[1] <- a * b - 1.0
            residuals[2] <- a * b * b - 0.5)
    let analytic =
        ResidualJacobian(fun point residuals jacobian ->
            model.Invoke(point, residuals)
            let a, b = point[0], point[1]
            jacobian[0] <- 1.0
            jacobian[1] <- 0.0
            jacobian[2] <- b
            jacobian[3] <- a
            jacobian[4] <- b * b
            jacobian[5] <- 2.0 * a * b)
    let start = ReadOnlySpan<float>([| 1.0; 0.3 |])
    let first = LevenbergMarquardt.Minimize(analytic, start, 3)
    let second = LevenbergMarquardt.Minimize(model, start, 3)
    for fit in [ first; second ] do
        Assert.True(fit.Converged)
        Assert.Equal(2.0, fit.Point.Span[0], 1e-8)
        Assert.Equal(0.5, fit.Point.Span[1], 1e-8)
        Assert.InRange(fit.ResidualNorm, 0.0, 1e-8)

[<Fact>]
let ``nonlinear least squares accepts a token without changing existing calls`` () =
    let model = ResidualFunction(fun point residuals -> residuals[0] <- point[0] * point[0] - 4.0)
    let analytic =
        ResidualJacobian(fun point residuals jacobian ->
            model.Invoke(point, residuals)
            jacobian[0] <- 2.0 * point[0])
    let start = ReadOnlySpan<float>([| 4.0 |])
    let options = LevenbergMarquardtOptions()
    use source = new CancellationTokenSource()
    let analyticFits =
        [
            LevenbergMarquardt.Minimize(analytic, start, 1)
            LevenbergMarquardt.Minimize(analytic, start, 1, options)
            LevenbergMarquardt.Minimize(analytic, start, 1, options = options)
            LevenbergMarquardt.Minimize(analytic, start, 1, null, source.Token)
            LevenbergMarquardt.Minimize(analytic, start, 1, options = options, cancellationToken = source.Token)
        ]
    let numericalFits =
        [
            LevenbergMarquardt.Minimize(model, start, 1)
            LevenbergMarquardt.Minimize(model, start, 1, options)
            LevenbergMarquardt.Minimize(model, start, 1, options = options)
            LevenbergMarquardt.Minimize(model, start, 1, null, source.Token)
            LevenbergMarquardt.Minimize(model, start, 1, options = options, cancellationToken = source.Token)
        ]
    for fits in [ analyticFits; numericalFits ] do
        let first = List.head fits
        Assert.True(first.Converged)
        Assert.Equal(2.0, first.Point.Span[0], 1e-8)
        for fit in List.tail fits do
            Assert.Equal<double>(first.Point.ToArray(), fit.Point.ToArray())
            Assert.Equal<double>(first.Residuals.ToArray(), fit.Residuals.ToArray())
            Assert.Equal(first.Iterations, fit.Iterations)
            Assert.Equal(first.Evaluations, fit.Evaluations)

[<Fact>]
let ``a callback can cancel a nonlinear least squares fit`` () =
    use source = new CancellationTokenSource()
    let model =
        ResidualFunction(fun point residuals ->
            residuals[0] <- point[0] * point[0] - 4.0
            source.Cancel())
    let error =
        Assert.Throws<OperationCanceledException>(fun () ->
            LevenbergMarquardt.Minimize(model, ReadOnlySpan<float>([| 4.0 |]), 1, null, source.Token) |> ignore)
    Assert.Equal(source.Token, error.CancellationToken)

[<Fact>]
let ``bounded least squares reaches a limit with either derivative callback`` () =
    let model = ResidualFunction(fun point residuals -> residuals[0] <- point[0] - 3.0)
    let analytic =
        ResidualJacobian(fun point residuals jacobian ->
            model.Invoke(point, residuals)
            jacobian[0] <- 1.0)
    let start = ReadOnlySpan<float>([| 0.0 |])
    let lower = ReadOnlySpan<float>([| 0.0 |])
    let upper = ReadOnlySpan<float>([| 2.0 |])
    let first = LevenbergMarquardt.MinimizeBounded(analytic, start, 1, lower, upper)
    let second = LevenbergMarquardt.MinimizeBounded(model, start, 1, lower, upper)
    for fit in [ first; second ] do
        Assert.True(fit.Converged)
        Assert.Equal(2.0, fit.Point.Span[0])
        Assert.Equal(ActiveBound.Upper, fit.ActiveBounds.Span[0])
        Assert.Equal(0.5, fit.Cost)

[<Fact>]
let ``Adam can resume with a frozen intercept and a per-step rate`` () =
    let rule = Optimizers.Adam(0.01)
    let blocks = [| ParameterBlock(1, true); ParameterBlock(2, false) |]
    let initial = [| 2.f; 0.f; 0.f |]
    let state = rule.Start(ReadOnlySpan<single>(initial), ReadOnlySpan<ParameterBlock>(blocks))
    let gradient = [| 99.f; 3.f; -4.f |]
    let norm = state.Step(ReadOnlySpan<single>(gradient), Nullable 0.25, Nullable 1.0)
    Assert.Equal(5.0, norm)
    Assert.Equal<single>([| 2.f; -0.25f; 0.25f |], state.Parameters.ToArray())
    let saved = state.Copy()
    state.Step(ReadOnlySpan<single>(gradient)) |> ignore
    Assert.Equal(1L, saved.StepCount)
    saved.Step(ReadOnlySpan<single>(gradient)) |> ignore
    Assert.Equal<single>(state.Parameters.ToArray(), saved.Parameters.ToArray())

[<Fact>]
let ``SGD accepts one implicit trainable block`` () =
    let state = Optimizers.Sgd(0.5).Start(ReadOnlySpan<double>([| 1.0; 3.0 |]))
    state.Step(ReadOnlySpan<double>([| -1.0; 2.0 |])) |> ignore
    Assert.Equal<double>([| 1.5; 2.0 |], state.Parameters.ToArray())

[<Fact>]
let ``binary loss replaces scores with a gradient for SGD`` () =
    let state = Optimizers.Sgd(1.0).Start(ReadOnlySpan<double>([| 0.0; 0.0 |]))
    let scores = state.Parameters.ToArray()
    let labels = ReadOnlySpan<int>([| 1; 0 |])
    let loss = Losses.BinaryCrossEntropyFromLogits(ReadOnlySpan<double>(scores), labels, scores.AsSpan())
    Assert.Equal(log 2.0, loss)
    state.Step(ReadOnlySpan<double>(scores)) |> ignore
    Assert.Equal<double>([| 0.25; -0.25 |], state.Parameters.ToArray())
    let targets = ReadOnlySpan<double>([| 1.0; -1.0 |])
    let error = Losses.HalfSquaredError(state.Parameters, targets, scores.AsSpan(), LossReduction.Sum)
    Assert.Equal(0.5625, error)
    Assert.Equal<double>([| -0.75; 0.75 |], scores)

[<Fact>]
let ``cross entropy reduces over rows of single precision logits`` () =
    let shape = [| 2n; 2n |]
    let logits = ReadOnlyTensorSpan<single>(Array.zeroCreate<single> 4, ReadOnlySpan<nativeint>(shape))
    let output = Array.zeroCreate<single> 4
    let gradient = TensorSpan<single>(output, ReadOnlySpan<nativeint>(shape))
    let loss = Losses.CrossEntropyFromLogits(&logits, ReadOnlySpan<int>([| 0; 1 |]), &gradient)
    Assert.Equal(log 2.0, loss)
    Assert.Equal<single>([| -0.25f; 0.25f; 0.25f; -0.25f |], output)

// The guide to optimization has this function. If it changes here, change it there too.
let rec private step<'T
    when 'T: struct and 'T: (new: unit -> 'T) and 'T :> ValueType and 'T :> IFloatingPointIeee754<'T>>
    (targets: double array)
    : double array =
    if not (Losses.IsSupported<'T>() && StochasticOptimizer.IsSupported<'T>()) then
        step<double> targets
    else
        let values = targets |> Array.map (fun target -> 'T.CreateChecked target)
        let gradient = Array.zeroCreate<'T> values.Length
        let state = Optimizers.Sgd(0.5).Start(ReadOnlySpan<'T>(Array.zeroCreate<'T> values.Length))
        Losses.HalfSquaredError(state.Parameters, ReadOnlySpan<'T>(values), gradient.AsSpan(), LossReduction.Sum)
        |> ignore
        state.Step(ReadOnlySpan<'T>(gradient)) |> ignore
        state.Parameters.ToArray() |> Array.map (fun value -> Double.CreateChecked value)

[<Fact>]
let ``generic code chooses a supported precision before it allocates a gradient`` () =
    Assert.Equal<double>([| 0.5; -1.5 |], step<Half> [| 1.0; -3.0 |])
    Assert.Equal<double>([| 0.05 |], step<double> [| 0.1 |])
    Assert.Equal<double>([| double 0.05f |], step<single> [| 0.1 |])
    Assert.Equal<double>([| 0.05 |], step<Half> [| 0.1 |])
