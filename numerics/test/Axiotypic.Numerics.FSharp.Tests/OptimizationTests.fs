// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.OptimizationTests

open System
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
    let options = LbfgsOptions(HistorySize = 3, GradientTolerance = 1e-8)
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
