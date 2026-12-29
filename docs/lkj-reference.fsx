// Numerical reference for docs/multiple-varying-slopes.md. Run after a Release build of the Numerics filter.
// Lewandowski, Kurowicka and Joe (2009), https://doi.org/10.1016/j.jmva.2009.04.008
// The coordinates are logits of symmetric beta variates, twice the Fisher transform.
// This script favors readable calculations and independent checks over allocation efficiency.

// The test output includes the transitive dependencies needed to resolve the tensor overloads.
#I "../numerics/test/Axiotypic.Statistics.Tests/bin/Release/net11.0"
#r "System.Numerics.Tensors.dll"
#r "Axiotypic.Numerics.dll"
#r "Axiotypic.DataFrames.dll"
#r "Axiotypic.Statistics.dll"

open System
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.Distributions

let index i j = int (int64 i * int64 (i - 1) / 2L) + j

// c = tanh(t/2), s = sech(t/2). Subtracting c*c from 1 loses the residual in the tails.
let coordinate t =
    let h = 0.5 * abs t
    let logS =
        if h < 0.5 then
            let y = sinh h
            -0.5 * Double.LogP1(y * y)
        else
            log 2. - h - Double.LogP1(exp (-2. * h))
    tanh (0.5 * t), exp logS, logS

type Lkj(order: int, eta: float) =
    do
        if order < 2 || int64 order * int64 order > int64 Array.MaxLength then
            invalidArg "order" "Expected a matrix of order at least two that fits in an array."
        if not (Double.IsFinite eta && eta > 0.) then invalidArg "eta" "Expected a finite positive shape."

    let count = index order 0
    let alpha j = eta + 0.5 * float (order - 2 - j)
    // Density at zero is 1 / (sqrt(nu) B(1/2, nu/2)). This reference inherits
    // StudentTDistribution's supported degrees of freedom, 0.01 through 1e15.
    let student = Array.init (order - 1) (fun j -> StudentTDistribution(2. * alpha j))
    let constants = student |> Array.map (fun d -> log (d.Density(0.)) + 0.5 * log d.DegreesOfFreedom - log 2.)

    member _.Count = count

    member _.SampleCoordinates(rng: IRandomSource) =
        let t = Array.zeroCreate count
        for i in 1 .. order - 1 do
            for j in 0 .. i - 1 do
                let d = student[j]
                t[index i j] <- 2. * Math.Asinh(d.Sample(rng) / sqrt d.DegreesOfFreedom)
        t

    // Returns L and the normalized log density with respect to the input coordinates.
    member _.Forward(t: float[]) =
        if t.Length <> count || not (Array.forall Double.IsFinite t) then
            invalidArg "t" "Expected one finite coordinate per strict lower entry."
        let l = Array2D.zeroCreate<float> order order
        let mutable lp = 0.
        for i in 0 .. order - 1 do
            let mutable r = 1.
            for j in 0 .. i - 1 do
                let c, s, logS = coordinate t[index i j]
                l[i, j] <- r * c
                r <- r * s
                lp <- lp + constants[j] + 2. * alpha j * logS
            if r = 0. then failwith "The diagonal underflowed."
            l[i, i] <- r
        l, lp

    // Recover the suffix norms from the right, avoiding cancellation near a unit partial.
    member _.Inverse(l: float[,]) =
        if l.GetLength(0) <> order || l.GetLength(1) <> order then invalidArg "l" "Wrong shape."
        let t = Array.zeroCreate count
        for i in 0 .. order - 1 do
            let mutable tail = l[i, i]
            if not (tail > 0.) then invalidArg "l" "The diagonal must be positive."
            for j in i + 1 .. order - 1 do
                if l[i, j] <> 0. then invalidArg "l" "Expected a lower triangular factor."
            for j in i - 1 .. -1 .. 0 do
                let x = l[i, j]
                let norm = Double.Hypot(x, tail)
                let half =
                    if abs x <= tail then Math.Asinh(x / tail) else Math.CopySign(log (norm + abs x) - log tail, x)
                t[index i j] <- 2. * half
                tail <- norm
            if not (Double.IsFinite tail && abs (tail - 1.) <= 1e-12) then invalidArg "l" "Expected unit length rows."
        t

    // Derivative of log p(t) + sum(dL .* L(t)). Start with the diagonal's upstream adjoint.
    member _.Pullback(t: float[], dL: float[,]) =
        if t.Length <> count || not (Array.forall Double.IsFinite t) then
            invalidArg "t" "Expected one finite coordinate per strict lower entry."
        if dL.GetLength(0) <> order || dL.GetLength(1) <> order then invalidArg "dL" "Inconsistent dimensions."
        let dt = Array.zeroCreate count
        let after = Array.zeroCreate order
        for i in 1 .. order - 1 do
            let mutable r = 1.
            for j in 0 .. i - 1 do
                let _, s, _ = coordinate t[index i j]
                r <- r * s
                after[j] <- r
            let mutable dr = dL[i, i]
            for j in i - 1 .. -1 .. 0 do
                let k = index i j
                let c, s, _ = coordinate t[k]
                dt[k] <- 0.5 * after[j] * (s * dL[i, j] - c * dr) - alpha j * c
                dr <- c * dL[i, j] + s * dr
        dt

let check label tolerance expected actual =
    if not (Double.IsFinite actual && abs (expected - actual) <= tolerance) then
        failwithf "%s expected %.16g, got %.16g" label expected actual

let correlation (l: float[,]) i j = Seq.sumBy (fun k -> l[i, k] * l[j, k]) (seq { 0 .. min i j })

let checkTransform q eta =
    let prior = Lkj(q, eta)
    let t = Array.init prior.Count (fun i -> 1.5 * sin (float i + 0.4))
    let l, lp = prior.Forward(t)
    Array.iter2 (check "inverse" 1e-12) t (prior.Inverse(l))
    for i in 0 .. q - 1 do
        check "unit diagonal" 1e-12 1. (correlation l i i)

    // Independent factor density times the triangular Jacobian, using moderate coordinates.
    let mutable fromFactor = 0.
    for i in 1 .. q - 1 do
        fromFactor <- fromFactor + (float (q - 1 - i) + 2. * eta - 2.) * log l[i, i]
        let mutable remaining = 1.
        for j in 0 .. i - 1 do
            let nu = 2. * eta + float (q - 2 - j)
            let normalizer = sqrt nu * StudentTDistribution(nu).Density(0.)
            let jacobian = (remaining - l[i, j] ** 2.) / (2. * sqrt remaining)
            fromFactor <- fromFactor + log normalizer + log jacobian
            remaining <- remaining - l[i, j] ** 2.
    check "normalized density" 1e-10 fromFactor lp

    let dL = Array2D.init q q (fun i j -> cos (float (i * q + j)))
    let score v =
        let f, logDensity = prior.Forward(v)
        let mutable value = logDensity
        for i in 0 .. q - 1 do
            for j in 0..i do
                value <- value + dL[i, j] * f[i, j]
        value
    prior.Pullback(t, dL)
    |> Array.iteri (fun k analytic ->
        let at h = score (Array.mapi (fun j x -> if j = k then x + h else x) t)
        check "gradient" 1e-7 ((at 1e-5 - at -1e-5) / 2e-5) analytic)

for order in [ 2; 3; 4; 8 ] do
    for shape in [ 0.5; 1.; 2.; 4. ] do
        checkTransform order shape

let rejects label operation =
    try
        operation ()
        failwithf "%s should have failed" label
    with :? ArgumentException ->
        ()

let pair = Lkj(2, 2.)
rejects "order" (fun () -> Lkj(1, 2.) |> ignore)
rejects "shape" (fun () -> Lkj(2, Double.NaN) |> ignore)
rejects "count" (fun () -> pair.Forward([| 0.; 0. |]) |> ignore)
rejects "coordinate" (fun () -> pair.Forward([| Double.PositiveInfinity |]) |> ignore)
rejects "upper entry" (fun () -> pair.Inverse(array2D [ [ 1.; 0.2 ]; [ 0.; 1. ] ]) |> ignore)
rejects "row norm" (fun () -> pair.Inverse(array2D [ [ 1.; 0. ]; [ 0.5; 1. ] ]) |> ignore)
rejects "diagonal" (fun () -> pair.Inverse(array2D [ [ 1.; 0. ]; [ 1.; 0. ] ]) |> ignore)

for v in [ -80.; -1.; 0.; 1.; 80. ] do
    let factor, lp = pair.Forward([| v |])
    let logProduct = -abs v - 2. * log (1. + exp (-abs v))
    check "beta(2,2)" 1e-12 (log 6. + 2. * logProduct) lp
    check "pair inverse" 1e-12 v (pair.Inverse(factor).[0])

let triple = Lkj(3, 2.)
let factor, priorLogDensity = triple.Forward([| log 4.; -log 9.; log 4. |])
let expectedFactor = array2D [ [ 1.; 0.; 0. ]; [ 0.6; 0.8; 0. ]; [ -0.8; 0.36; 0.48 ] ]
for i in 0..2 do
    for j in 0..2 do
        check "three-coefficient factor" 1e-14 expectedFactor[i, j] factor[i, j]
check "slope correlation" 1e-14 -0.192 (correlation factor 2 1)
printfn "Orders 2, 3, 4 and 8 passed. Three-coefficient log prior = %.12f" priorLogDensity

check "log prior" 1e-12 -7.257344960464805 priorLogDensity

// The full school model has three population coefficients, three log scales,
// three partial-correlation logits and three standard normals for each coefficient.
let schools = [| 1; 0; 2; 1; 2; 0 |]
let age = [| -1.; -1.; 0.; 1.; 1.; 0. |]
let study = [| -1.; 1.; 1.; 1.; -1.; -1. |]
let successes = [| 3.; 4.; 5.; 7.; 8.; 5. |]
let ways = [| 120.; 210.; 252.; 120.; 45.; 252. |] // 10 choose successes
let priorScale = [| 1.; 0.5; 0.5 |]
let zIndex g j = 9 + 3 * j + g
let normal x = -0.5 * (log (2. * Math.PI) + x * x)

let schoolTarget (q: float[]) =
    let t = q[6..8]
    let l, lp = triple.Forward(t)
    let scales = q[3..5] |> Array.map exp
    let effects =
        Array2D.init 3 3 (fun g i ->
            let mutable sum = 0.
            for j in 0..i do
                sum <- sum + l[i, j] * q[zIndex g j]
            scales[i] * sum)
    let mutable value = lp
    let gradient = Array.zeroCreate<float> 18
    for i in 0..2 do
        let ratio = scales[i] / priorScale[i]
        value <- value + normal q[i] + normal ratio + log (2. / priorScale[i]) + q[3 + i]
        gradient[i] <- -q[i]
        gradient[3 + i] <- 1. - ratio * ratio
    for i in 9..17 do
        value <- value + normal q[i]
        gradient[i] <- -q[i]

    // Accumulate the effects for repeated school codes before differentiating the factor.
    let dEffects = Array2D.zeroCreate<float> 3 3
    let logits = Array.zeroCreate<float> 6
    for row in 0..5 do
        let g = schools[row]
        let w = [| 1.; age[row]; study[row] |]
        let mutable x = 0.
        for i in 0..2 do
            x <- x + w[i] * (q[i] + effects[g, i])
        logits[row] <- x
        let logDenominator = max 0. x + Double.LogP1(exp (-abs x))
        value <- value + log ways[row] + successes[row] * x - 10. * logDenominator
        let residual = successes[row] - 10. * exp (x - logDenominator)
        for i in 0..2 do
            gradient[i] <- gradient[i] + residual * w[i]
            dEffects[g, i] <- dEffects[g, i] + residual * w[i]

    let dL = Array2D.zeroCreate<float> 3 3
    for g in 0..2 do
        for i in 0..2 do
            gradient[3 + i] <- gradient[3 + i] + dEffects[g, i] * effects[g, i]
            let upstream = dEffects[g, i] * scales[i]
            for j in 0..i do
                let k = zIndex g j
                dL[i, j] <- dL[i, j] + upstream * q[k]
                gradient[k] <- gradient[k] + upstream * l[i, j]
    Array.blit (triple.Pullback(t, dL)) 0 gradient 6 3
    value, gradient, logits

let position =
    [| 0.25; 0.5; -0.25; log 0.5; log 0.25; log 0.4; log 4.; -log 9.; log 4.; 1.; -1.; 0.; -1.; 0.; 1.; 0.5; -1.; 1. |]
let joint, _, logits = schoolTarget position
check "joint log density" 1e-11 -36.06529188216334 joint
Array.iter2 (check "logit" 1e-12) [| -0.478; -0.318; 0.336; -0.022; 0.864; 1.368 |] logits
for q in [ position; Array.zeroCreate 18; Array.init 18 (fun i -> 0.6 * cos (float i)) ] do
    let _, gradient, _ = schoolTarget q
    for k in 0..17 do
        let at h =
            let p = Array.copy q
            p[k] <- p[k] + h
            let value, _, _ = schoolTarget p
            value
        check "school gradient" 1e-7 ((at 1e-5 - at -1e-5) / 2e-5) gradient[k]
printfn "Six logits %A, joint log density %.12f, 54 gradient checks passed" logits joint

// Each off-diagonal entry of an LKJ(q, eta) draw has variance 1 / (2*eta + q - 1).
// Under LKJ(2) in order three, E[rho] = 0, E[rho²] = 1/6 and E[rho⁴] = 1/16.
// Check each pair separately so a column-independent beta shape cannot hide in a pooled average.
let rng = Philox(12345)
let draws = 10000
let sums = Array.zeroCreate<float> 3
let squares = Array.zeroCreate<float> 3
for _ in 1..draws do
    let l, _ = triple.Forward(triple.SampleCoordinates(rng))
    for i in 1..2 do
        for j in 0 .. i - 1 do
            let k = index i j
            let rho = correlation l i j
            sums[k] <- sums[k] + rho
            squares[k] <- squares[k] + rho * rho
let n = float draws
let meanLimit = 4. * sqrt ((1. / 6.) / n)
let secondLimit = 4. * sqrt ((1. / 16. - 1. / 36.) / n)
for k in 0..2 do
    check $"mean correlation {k}" meanLimit 0. (sums[k] / n)
    check $"second moment {k}" secondLimit (1. / 6.) (squares[k] / n)
printfn "Mean correlations (target 0) %A" (sums |> Array.map (fun s -> s / float draws))
printfn "Second moments (target 1/6) %A" (squares |> Array.map (fun s -> s / float draws))
