// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Networks

open System
open Axiotypic.Causal
open Axiotypic.Numerics.Conditioning
open Axiotypic.Numerics.LinearAlgebra
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.Distributions

/// A linear regression on earlier variables, with an independent Gaussian error of mean zero.
type Equation = { Name: string; Intercept: float; Variance: float; Terms: (string * float) list }

let equation name intercept terms = { Name = name; Intercept = intercept; Variance = 1.; Terms = terms }

/// The joint Gaussian distribution of the named variables.
type Joint = { Names: string array; Mean: float array; Covariance: float[,] }

let private indexOf (names: string array) name = Array.IndexOf(names, name)

let private parentIndex (names: string array) child parent =
    let index = Array.IndexOf(names, parent, 0, child)
    if index < 0 then invalidArg "equations" "Each equation must follow those of its parents."
    index

let private factor (matrix: float[,]) =
    let view = NumericMatrix(matrix).AsReadOnlyTensorSpan()
    CholeskyFactorization.Create &view

let private lower (factor: CholeskyFactorization) (values: float array) =
    let result: float array = Array.zeroCreate values.Length
    factor.SolveLower(values, result)
    result

let meanOf name joint = joint.Mean[indexOf joint.Names name]
let covarianceOf first second joint = joint.Covariance[indexOf joint.Names first, indexOf joint.Names second]

// Each equation follows those of its parents.
let chain = [ equation "X" 1. []; equation "M" -1. [ ("X", 2.) ]; equation "Y" 2. [ ("M", 3.) ] ]
let fork = [ equation "M" 1. []; equation "X" -1. [ ("M", 2.) ]; equation "Y" 2. [ ("M", 3.) ] ]
let collider = [ equation "X" 1. []; equation "Y" 2. []; equation "M" -1. [ ("X", 2.); ("Y", 3.) ] ]

// X raises Y by 2 × 3 through M and lowers it by 6 directly.
let cancellation = [ equation "X" 1. []; equation "M" -1. [ ("X", 2.) ]; equation "Y" 2. [ ("M", 3.); ("X", -6.) ] ]

/// Declares the arrows of the equations. The result also finds a variable by its name.
let graph equations =
    let builder = DagBuilder()

    let variables =
        (Map.empty, equations)
        ||> List.fold (fun known equation ->
            let variable = builder.AddObservedVariable equation.Name
            for parent, _ in equation.Terms do
                builder.AddArrow(Map.find parent known, variable)
            Map.add equation.Name variable known)

    builder.Build(), variables

/// Whether the graph blocks every path between two variables, given the others in the list.
let separates first second given equations =
    let dag, variables = graph equations
    dag.IsDSeparated(variables[first], variables[second], given |> List.map (fun name -> variables[name]))

/// Writes each variable as a sum of the errors. Its row holds the total effect of each error on it.
let joint equations =
    let equations = List.toArray equations
    let names = equations |> Array.map _.Name
    let effects = Array2D.zeroCreate names.Length names.Length

    for i in 0 .. names.Length - 1 do
        effects[i, i] <- 1.
        for parent, slope in equations[i].Terms do
            let k = parentIndex names i parent
            for source in 0 .. i - 1 do
                effects[i, source] <- effects[i, source] + slope * effects[k, source]

    let sources = equations |> Array.indexed

    {
        Names = names
        Mean =
            Array.init names.Length (fun i ->
                sources |> Array.sumBy (fun (k, source) -> effects[i, k] * source.Intercept))
        Covariance =
            Array2D.init names.Length names.Length (fun i j ->
                sources |> Array.sumBy (fun (k, source) -> effects[i, k] * effects[j, k] * source.Variance))
    }

/// Sets a variable by intervention. Its arrows from parents and its error no longer apply.
let set name value equations =
    if not (equations |> List.exists (fun other -> other.Name = name)) then
        invalidArg (nameof name) "The network has no such variable."

    equations
    |> List.map (fun other -> if other.Name = name then { equation name value [] with Variance = 0. } else other)

// The precision matrix is the inverse of the covariance. Its block for the other variables is the inverse of
// their conditional covariance.
let private givenByPrecision name value joint =
    let observed = indexOf joint.Names name
    let precision = (factor joint.Covariance).GetInverse()
    let rest = [| 0 .. joint.Names.Length - 1 |] |> Array.filter ((<>) observed)
    let block = factor (Array2D.init rest.Length rest.Length (fun i j -> precision[rest[i], rest[j]]))
    let surprise = value - joint.Mean[observed]
    let pull = rest |> Array.map (fun i -> precision[i, observed] * surprise)
    let shift = block.Solve(ReadOnlySpan pull)

    {
        Names = rest |> Array.map (fun i -> joint.Names[i])
        Mean = Array.map2 (fun i change -> joint.Mean[i] - change) rest shift
        Covariance = block.GetInverse().ToArray()
    }

/// The distribution of the other variables after observing several at once. The library does the work.
let observe (observations: (string * float) list) joint =
    let observed = observations |> List.map fst |> List.toArray
    let rest = joint.Names |> Array.except observed
    let means names = names |> Array.map (fun name -> meanOf name joint)

    let block rows columns =
        Array2D.init (Array.length rows) (Array.length columns) (fun i j -> covarianceOf rows[i] columns[j] joint)
        |> NumericMatrix

    let covariance = (block rest rest).AsReadOnlyTensorSpan()
    let cross = (block rest observed).AsReadOnlyTensorSpan()
    let variance = (block observed observed).AsReadOnlyTensorSpan()
    let values = observations |> List.map snd |> List.toArray

    let result = GaussianConditioning.Joint(means rest, &covariance, &cross, means observed, &variance, values)

    { Names = rest; Mean = result.Mean.ToArray(); Covariance = Matrix.Create(result.Covariance).ToArray() }

/// The distribution of the other variables after observing one without error.
let given name value joint =
    // An intervention makes the full covariance singular. Only the observed block needs an inverse in observe.
    if seq { 0 .. joint.Names.Length - 1 } |> Seq.exists (fun i -> joint.Covariance[i, i] = 0.) then
        observe [ name, value ] joint
    else
        givenByPrecision name value joint

/// Regresses each variable on all that precede it in the order, whether or not an arrow joins them. A single factor of
/// the covariance holds every regression. Row i of its inverse, times its diagonal entry i, leaves the error of i.
let regressions order joint =
    let order = List.toArray order
    let factor = factor (Array2D.init order.Length order.Length (fun i j -> covarianceOf order[i] order[j] joint))
    let means = lower factor (order |> Array.map (fun name -> meanOf name joint))
    let unit k = Array.init order.Length (fun i -> if i = k then 1. else 0.)
    let inverse = Array.init order.Length (fun k -> lower factor (unit k))

    [
        for i in 0 .. order.Length - 1 do
            let scale = factor.GetLDiagonal i

            {
                Name = order[i]
                Intercept = scale * means[i]
                Variance = scale * scale
                Terms = [ for k in 0 .. i - 1 -> order[k], -scale * inverse[k][i] ]
            }
    ]

/// Draws every variable after its parents. The result has one array per variable.
let draw count (seed: int) equations =
    let random = Philox seed
    let names = equations |> List.map _.Name |> List.toArray
    let draws = Array.init names.Length (fun _ -> Array.zeroCreate<float> count)

    let steps =
        equations
        |> List.toArray
        |> Array.mapi (fun i equation ->
            let terms = [| for parent, slope in equation.Terms -> draws[parentIndex names i parent], slope |]
            struct (equation.Intercept, sqrt equation.Variance, terms))

    for i in 0 .. count - 1 do
        for j in 0 .. steps.Length - 1 do
            let struct (intercept, scale, terms) = steps[j]
            let mutable value = intercept + scale * NormalDistribution.Standard.Sample random
            for parent, slope in terms do
                value <- value + slope * parent[i]
            draws[j][i] <- value

    draws

/// The largest absolute error of the sample means, in standard deviations, and of the sample covariances, in products
/// of two standard deviations.
let largestErrors (draws: float array array) joint =
    let invalid (values: float array) = values.Length < 2 || values.Length <> draws[0].Length
    if draws.Length <> joint.Names.Length || Array.exists invalid draws then
        invalidArg (nameof draws) "Supply the same number of draws for every variable, at least two."

    let scales = Array.init draws.Length (fun i -> sqrt joint.Covariance[i, i])
    if Array.contains 0. scales then invalidOp "A fixed variable has no standardized error."
    let means = draws |> Array.map Array.average

    let covariance i j =
        let sum = (draws[i], draws[j]) ||> Array.fold2 (fun sum x y -> sum + (x - means[i]) * (y - means[j])) 0.
        sum / float (draws[i].Length - 1)

    let meanErrors = [ for i in 0 .. draws.Length - 1 -> abs (means[i] - joint.Mean[i]) / scales[i] ]

    let covarianceErrors =
        [
            for i in 0 .. draws.Length - 1 do
                for j in 0..i -> abs (covariance i j - joint.Covariance[i, j]) / (scales[i] * scales[j])
        ]

    struct (List.max meanErrors, List.max covarianceErrors)
