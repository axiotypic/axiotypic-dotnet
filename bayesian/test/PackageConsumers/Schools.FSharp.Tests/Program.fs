// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Checks the school model of docs/bayesian-fsharp-api.md, and passes models and components between F# and C#.

open System
open System.Collections.Generic
open System.Globalization
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp
open Axiotypic.Modeling
open Axiotypic.Numerics
open SchoolMethods
open SchoolModel

// Rounding only. The largest value is a log density near 22, where doubles are 4e-15 apart, and it is a sum of about 30
// terms.
let tolerance = 1e-11

// A central difference with this step has an error near 2e-10 from the step and 1e-9 from rounding.
let step = 1e-5
let gradientTolerance = 1e-7

let text (value: float) = value.ToString("R", CultureInfo.InvariantCulture)

let passed (name: string) = Console.WriteLine("passed: " + name)

// The comparison is false for NaN, so NaN fails too.
let near name limit expected actual =
    if not (abs (actual - expected) <= limit) then
        failwith (name + ": expected " + text expected + ", found " + text actual + ".")

let nearAll name limit (expected: float array) (actual: float array) =
    if expected.Length <> actual.Length then
        failwith (name + ": expected " + string expected.Length + " values, found " + string actual.Length + ".")

    Array.iteri2 (fun i left right -> near (name + " " + string i) limit left right) expected actual

let same name (expected: 'T) (actual: 'T) =
    if expected <> actual then
        failwith (name + ": expected " + string (box expected) + ", found " + string (box actual) + ".")

let sameList name (expected: 'T list) (actual: 'T seq) =
    let show (values: 'T seq) = String.Join(", ", values |> Seq.map (fun value -> string (box value)))

    if expected <> List.ofSeq actual then
        failwith (name + ": expected " + show expected + ", found " + show actual + ".")

/// The call must refuse one named argument. Another error says nothing about the check.
let rejects name argument (attempt: unit -> 'T) =
    let error =
        try
            attempt () |> ignore
            None
        with :? ArgumentException as error ->
            Some error

    match error with
    | Some error -> same (name + ", the argument that the error names") argument error.ParamName
    | None -> failwith (name + ": expected an ArgumentException.")

    passed name

let evaluate (model: Model) (position: float array) =
    let target = model.Compile()
    same "coordinates" position.Length target.CoordinateCount
    let gradient = Array.zeroCreate<float> position.Length
    let density = target.Evaluate(ReadOnlySpan<float> position, Span<float> gradient)
    density, gradient

let ages = [| -1.; -1.; 0.; 1.; 1.; 0. |]
let hits = [| 3; 4; 5; 7; 8; 5 |]

/// The log odds of each row, from coordinates in the documented order.
let logOdds (groups: int) (codes: int array) (q: float array) =
    let intercept group = exp q[2] * q[3 + group]
    let slope group = exp q[3 + groups] * q[4 + groups + group]

    Array.map2 (fun code age -> q[0] + intercept code + age * (q[1] + slope code)) codes ages

/// The log density of the school model one number at a time, without the library.
let independent (groups: int) (codes: int array) (q: float array) =
    let normal value = -0.5 * value * value - 0.5 * log (2. * Math.PI)

    // A half-normal density of exp t with the log Jacobian t.
    let halfNormal scale t = log 2. + normal (exp t / scale) - log scale + t

    // The binomial coefficient of 10 trials.
    let choose count = Seq.fold (fun product i -> product * float (10 - i) / float (i + 1)) 1. (seq { 0 .. count - 1 })

    let deviations = [| q[0]; q[1]; yield! q[3 .. 2 + groups]; yield! q[4 + groups ..] |]

    let rows =
        Array.map2
            (fun count odds -> log (choose count) + float count * odds - 10. * log (1. + exp odds))
            hits
            (logOdds groups codes q)

    Array.sumBy normal deviations + halfNormal 1. q[2] + halfNormal 0.5 q[3 + groups] + Array.sum rows

let differences (density: float array -> float) (q: float array) =
    let shifted i change = density (Array.updateAt i (q[i] + change) q)

    Array.init q.Length (fun i -> (shifted i step - shifted i -step) / (2. * step))

/// The school model with other groups.
let schoolModel (groups: GroupIndex) =
    bayes {
        let! beta = coefficients "beta" spec.Design.Schema (Normal(0., 1.))
        let! delta = scope "school" (schoolEffects groups x)
        do! observeWithEffects "successes" spec beta delta
    }
    |> build

let checkDensity name (groups: GroupIndex) (model: Model) q =
    let expected = independent groups.Count (groups.Codes.ToArray())
    let density, gradient = evaluate model q
    near (name + ", log density") tolerance (expected q) density
    nearAll (name + ", gradient") gradientTolerance (differences expected q) gradient
    passed name

let named (keys: string array) = Series.Create(keys, name = "school")

// The documented position: the two coefficients, then for each term the log of its scale and the standard normal
// deviations of A, B and C.
let documented = [| 0.25; 0.5; log 0.5; 1.; -1.; 0.; log 0.25; -1.; 0.; 1. |]
let other = [| -0.4; 0.9; 0.2; 0.3; 0.8; -1.1; -0.6; 0.5; -0.2; 0.7 |]

// The groups, and the parameters in declaration order.
sameList "keys" [ "A"; "B"; "C" ] schools.Keys
sameList "codes" [ 1; 0; 2; 1; 2; 0 ] (schools.Codes.ToArray())

let blocks =
    [ "beta", 2; "school.intercept.scale", 1; "school.intercept.z", 3; "school.slope.scale", 1; "school.slope.z", 3 ]

sameList "parameters" blocks (model.Compile().Parameters |> Seq.map (fun block -> block.Name, block.Length))

passed "groups and parameters"

// The documented values. C# evaluates the log odds of an F# component.
let predictor =
    bayes {
        let! beta = coefficients "beta" spec.Design.Schema (Normal(0., 1.))
        let! delta = scope "school" (schoolEffects schools x)
        return Functions.Dot(spec.Design, beta) + delta
    }

nearAll
    "log odds"
    tolerance
    [| -0.75; 0.5; 0.25; 0.25; 1.; 0.75 |]
    (Methods.Evaluate(Step.toFunc predictor, documented))

near "documented log density" tolerance -21.937618887830 (fst (evaluate model documented))
passed "documented values"

// Rows 0 and 3 share a school, and so do two other pairs. Their derivatives must add up.
for q in [ documented; other ] do
    checkDensity "school model" schools model q

// Another build, a C# method with an F# component, and an F# model with a C# component must all give the same bits.
let fromCSharp =
    bayes {
        let! beta = coefficients "beta" spec.Design.Schema (Normal(0., 1.))
        let componentFn = Func<ModelScope, Expr>(fun s -> Effects.School(s, schools, x))
        let! delta = scope "school" (Step.ofFunc componentFn)
        do! observeWithEffects "successes" spec beta delta
    }

let forCSharp = schoolEffects schools x |> Step.toFunc

for name, candidate in
    [
        "a second build", build hierarchical
        "a C# method with an F# component", Methods.Build(spec, forCSharp)
        "an F# model with a C# component", build fromCSharp
    ] do
    for q in [ documented; other ] do
        let density, gradient = evaluate model q
        let candidateDensity, candidateGradient = evaluate candidate q
        same (name + ", log density") density candidateDensity
        sameList (name + ", gradient") (List.ofArray gradient) candidateGradient

    passed name

// C# fits the model that F# built, and F# reads the result.
let options = NutsOptions(1UL, Chains = 2, Warmup = 500, Draws = 200)
let posterior = Methods.Fit(model, options)

sameList
    "fitted parameters"
    blocks
    (posterior.Variables
     |> Seq.filter (fun variable -> not variable.IsDeterministic)
     |> Seq.map (fun variable -> variable.Name, variable.Length))

sameList
    "recorded effects"
    [ "school.intercept.effect", 3; "school.slope.effect", 3 ]
    (posterior.Variables |> Seq.filter _.IsDeterministic |> Seq.map (fun variable -> variable.Name, variable.Length))

for term in [ "intercept"; "slope" ] do
    let effect = posterior["school." + term + ".effect"]

    match effect.Dimension with
    | null -> failwith (effect.Name + ": the dimension is missing.")
    | dimension ->
        match dimension.Groups with
        | :? GroupIndex<string> as groups -> sameList (effect.Name + ", keys") [ "A"; "B"; "C" ] groups.Keys
        | _ -> failwith (effect.Name + ": the school keys are missing.")

    let names = [ for key in [ "A"; "B"; "C" ] -> effect.Name + "[" + key + "]" ]
    sameList (effect.Name + ", labels") names (effect.Summaries() |> Seq.map _.Name)

    for group in 0..2 do
        let scale = posterior["school." + term + ".scale"].Draws()
        let deviation = posterior["school." + term + ".z"].Draws group
        nearAll (names[group] + ", draw") tolerance (Array.map2 (*) scale deviation) (effect.Draws group)

passed "labels of a fit from C#"

// The likelihood has the name successes. Its mean must use the effects of the school of each row, draw by draw.
let means = model.Predict(posterior)["successes"]
same "rows" 6 means.Length

// Draws copies every draw, so get each array once.
let commonIntercept = posterior["beta"].Draws 0
let commonSlope = posterior["beta"].Draws 1

for row in 0..5 do
    let code = schools.Codes[row]
    let interceptEffect = posterior["school.intercept.effect"].Draws code
    let slopeEffect = posterior["school.slope.effect"].Draws code

    let expected =
        Array.init (posterior.Chains * posterior.Draws) (fun draw ->
            let intercept = commonIntercept[draw] + interceptEffect[draw]
            let slope = commonSlope[draw] + slopeEffect[draw]
            10. / (1. + exp (-intercept - ages[row] * slope)))

    nearAll ("mean of row " + string row + ", draw") tolerance expected (means.Draws row)

passed "means of the likelihood"

let repeated = Methods.Fit(build hierarchical, options)

for variable in posterior.Variables do
    for element in 0 .. variable.Length - 1 do
        sameList
            (variable.Name + ", second fit")
            (List.ofArray (variable.Draws element))
            (repeated[variable.Name].Draws element)

passed "a second fit with the same seed"

// Other groups. The independent calculation takes the codes and the number of groups, and nothing else changes.
let ignoringCase =
    let keys = SortedSet<string>([| "A"; "B"; "C" |], StringComparer.OrdinalIgnoreCase)

    Series.Create([| "b"; "A"; "c"; "B"; "C"; "a" |], name = "school", categories = CategorySet.Create keys)
    |> GroupIndex.Create

sameList "codes without case" [ 1; 0; 2; 1; 2; 0 ] (ignoringCase.Codes.ToArray())
sameList "mapped codes without case" [ 2; 1 ] (ignoringCase.Map(ReadOnlySpan<string> [| "c"; "b" |]).Codes.ToArray())
checkDensity "keys that ignore case" ignoringCase (schoolModel ignoringCase) other

let rowKeys = [| "B"; "A"; "C"; "B"; "C"; "A" |]
let withUnused = GroupIndex.Create(named rowKeys, [| "A"; "B"; "C"; "D" |])
same "declared keys" 4 withUnused.Count
let unused = [| -0.4; 0.9; 0.2; 0.3; 0.8; -1.1; 0.6; -0.6; 0.5; -0.2; 0.7; -1.3 |]
checkDensity "a declared key without rows" withUnused (schoolModel withUnused) unused
let _, gradient = evaluate (schoolModel withUnused) unused
near "intercept of the school without rows, derivative of its prior" tolerance -0.6 gradient[6]
near "slope of the school without rows, derivative of its prior" tolerance 1.3 gradient[11]

let single = GroupIndex.Create(named (Array.create 6 "A"), [| "A" |])
same "one key" 1 single.Count
checkDensity "a single school" single (schoolModel single) [| -0.4; 0.9; 0.2; 0.3; -0.6; 0.5 |]

// The same schools in the order C, A, B. The model gives the same density when the deviations move with their keys.
let reordered = GroupIndex.Create(named rowKeys, [| "C"; "A"; "B" |])
sameList "reordered codes" [ 2; 1; 0; 2; 0; 1 ] (reordered.Codes.ToArray())
let positions = [| 0; 1; 2; 5; 3; 4; 6; 9; 7; 8 |]
let moved = positions |> Array.map (fun i -> other[i])
checkDensity "reordered schools" reordered (schoolModel reordered) moved
let density, derivatives = evaluate model other
let movedDensity, movedDerivatives = evaluate (schoolModel reordered) moved
near "reordered schools, same density" tolerance density movedDensity

nearAll
    "reordered schools, same derivatives"
    tolerance
    (positions |> Array.map (fun i -> derivatives[i]))
    movedDerivatives

// New rows can name some of the schools in any order.
sameList "mapped codes" [ 2; 0 ] (schools.Map(ReadOnlySpan<string> [| "C"; "A" |]).Codes.ToArray())
let missing = Unchecked.defaultof<string>
rejects "an unknown key in new rows" "values" (fun () -> schools.Map(ReadOnlySpan<string> [| "D" |]))
rejects "a missing key in new rows" "values" (fun () -> schools.Map(ReadOnlySpan<string> [| "A"; missing |]))
rejects "an unknown key in the data" "series" (fun () -> GroupIndex.Create(named rowKeys, [| "A"; "B" |]))
rejects "a missing key in the data" "series" (fun () -> GroupIndex.Create(named [| "A"; missing |], [| "A" |]))

// A dimension of the right size is not enough. It must hold the fitted schools.
let gatherFrom (dimension: Dimension) () =
    let effect = Model().Parameter("effect", Normal(0., 1.), dimension)
    byRow schools effect

rejects "effects of other schools" "effect" (gatherFrom (Dimension.ForGroups reordered))
rejects "effects of an unnamed group" "effect" (gatherFrom (Dimension("school", 3)))

// The other examples of the guide. The number of coordinates shows what each one shares.
let coordinates (step: Step<'T>) =
    let model = Model()
    (Step.toFunc step).Invoke model.Root |> ignore
    model.Compile().CoordinateCount

same "readings" 2 (simple.Compile().CoordinateCount)
same "paired effects share a scale" 7 (coordinates (pairedEffects schools))
same "two factors" 8 (coordinates (twoFactors schools reordered))
same "centered effects" 4 (coordinates (centered schools 1.))

for enabled in [ true; false ] do
    let recorded =
        bayes {
            let! mu = parameter "mu" (Normal(0., 1.))
            let! _ = recordIf enabled "twice" (mu + mu)
            return ()
        }

    let draws = (build recorded).SamplePrior(4, 1UL)
    same "recorded variables" (if enabled then 2 else 1) draws.Variables.Count

passed "examples of the guide"
