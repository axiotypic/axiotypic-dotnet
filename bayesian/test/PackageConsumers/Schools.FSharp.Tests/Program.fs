// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Checks the school model of docs/bayesian-fsharp-api.md, passes models and components between F# and C#, saves and loads
// a fit, and loads one that an earlier build saved.

open System
open System.Collections.Generic
open System.Globalization
open System.IO
open System.Reflection
open Axiotypic.Bayesian
open Axiotypic.Bayesian.FSharp
open Axiotypic.Modeling
open Axiotypic.Modeling.Formulas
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

/// Both must have the same variables and the same draws, bit for bit.
let sameDraws name (expected: DrawSet) (actual: DrawSet) =
    sameList (name + ", variables") [ for v in expected.Variables -> v.Name ] [ for v in actual.Variables -> v.Name ]
    let bits (values: float array) = Array.map BitConverter.DoubleToInt64Bits values

    for variable in expected.Variables do
        let other = actual[variable.Name]
        same (name + ", length of " + variable.Name) variable.Length other.Length

        for element in 0 .. variable.Length - 1 do
            if bits (variable.Draws element) <> bits (other.Draws element) then
                failwith (name + ": element " + string element + " of " + variable.Name + " has other draws.")

/// The schools that the draws keep with an effect.
let schoolsOf (effect: VariableDraws) =
    match effect.Dimension with
    | null -> failwith (effect.Name + ": the dimension is missing.")
    | dimension ->
        match dimension.Groups with
        | :? GroupIndex<string> as groups -> groups
        | _ -> failwith (effect.Name + ": the school keys are missing.")

let checkLabels name keys (effect: VariableDraws) =
    sameList (name + ", keys of " + effect.Name) keys (schoolsOf effect).Keys
    let labels = [ for key in keys -> effect.Name + "[" + key + "]" ]
    sameList (name + ", labels of " + effect.Name) labels (effect.Summaries() |> Seq.map _.Name)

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
    checkLabels "a fit from C#" [ "A"; "B"; "C" ] effect

    for group in 0..2 do
        let scale = posterior["school." + term + ".scale"].Draws()
        let deviation = posterior["school." + term + ".z"].Draws group
        nearAll
            (effect.Name + " " + string group + ", draw")
            tolerance
            (Array.map2 (*) scale deviation)
            (effect.Draws group)

passed "labels of a fit from C#"

// The likelihood has the name successes. Its mean must use the effects of the school of each row, draw by draw.
let likelihood = model.LogLikelihood(posterior, "successes")
same "distribution" "Binomial" likelihood.Distribution
same "likelihood terms" LikelihoodKind.Probability likelihood.Kind
let means = model.PredictExpectedResponse(posterior)["successes"]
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

sameDraws "a second fit" posterior (Methods.Fit(build hierarchical, options))
passed "a second fit with the same seed"

// Other groups. The independent calculation takes the codes and the number of groups, and nothing else changes.
let mixedCase =
    let keys = SortedSet<string>([| "A"; "B"; "C" |], StringComparer.OrdinalIgnoreCase)
    Series.Create([| "b"; "A"; "c"; "B"; "C"; "a" |], name = "school", categories = CategorySet.Create keys)

let ignoringCase = GroupIndex.Create mixedCase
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

// A saved fit keeps the draws and the ordered school keys. F# saves this one and C# loads it.
let save (draws: ParameterDraws) =
    use file = new MemoryStream()
    draws.Save file
    file.ToArray()

let loaded =
    use file = new MemoryStream(save posterior)
    Methods.Load file

sameDraws "a reloaded fit" posterior loaded

for term in [ "intercept"; "slope" ] do
    checkLabels "a reloaded fit" [ "A"; "B"; "C" ] loaded["school." + term + ".effect"]

let savedSchools = schoolsOf loaded["school.intercept.effect"]
rejects "an unknown key after a reload" "values" (fun () -> savedSchools.Map(ReadOnlySpan<string> [| "D" |]))
rejects "a missing key after a reload" "values" (fun () -> savedSchools.Map(ReadOnlySpan<string> [| "A"; missing |]))
passed "draws and labels after a reload"

// New rows without the model, as the guide describes. Each row must use the saved effects of its own school.
let newKeys = [| "C"; "A"; "C" |]
let newAges = [| 2.; -1.; 0.5 |]
let newRows = DataFrame()
newRows.Add(Series.Create(newAges, name = "age10"))
let newDesign = (nonNull loaded["beta"].Schema).Transform newRows
let rowSchools = savedSchools.Map(ReadOnlySpan<string> newKeys)
let next = loaded.BeginUpdate()

let eta =
    Functions.Dot(newDesign, next.FittedCoefficients "beta")
    + byRow rowSchools (next.Fitted "school.intercept.effect")
    + designColumn newDesign newDesign.Schema.Columns[1] * byRow rowSchools (next.Fitted "school.slope.effect")

next.Deterministic("eta", eta) |> ignore
let predicted = (next.PredictExpectedResponse loaded)["eta"]
same "new rows" newKeys.Length predicted.Length

for row in 0 .. newKeys.Length - 1 do
    // The expected values come from the draws before the save, by the position of the school in the guide.
    let code = Array.IndexOf([| "A"; "B"; "C" |], newKeys[row])
    let interceptEffect = posterior["school.intercept.effect"].Draws code
    let slopeEffect = posterior["school.slope.effect"].Draws code

    let expected =
        Array.init commonIntercept.Length (fun draw ->
            commonIntercept[draw] + interceptEffect[draw] + newAges[row] * (commonSlope[draw] + slopeEffect[draw]))

    nearAll ("log odds of new row " + string row + ", draw") tolerance expected (predicted.Draws row)

passed "new rows after a reload"

// Another program declares the model again, so this one shares no data, design or groups with the fitted model. The file
// accepts it only with the same schools in the same order.
let declareAgain (keys: string array) =
    let counts = Series.Create(Array.copy hits, name = "successes")
    let trials = Series.Create(Array.create 6 10, name = "trials")
    let age = Series.Create(Array.copy ages, name = "age10")
    let terms = SeriesFormula.Intercept + SeriesFormula.Effect age
    let spec = SeriesFormula.Binomial(counts, trials).On(terms, Link.Logit)
    let groups = GroupIndex.Create(named (Array.copy rowKeys), keys)

    bayes {
        let! beta = coefficients "beta" spec.Design.Schema (Normal(0., 1.))
        let! delta = scope "school" (schoolEffects groups (designColumn spec.Design spec.Design.Schema.Columns[1]))
        do! observeWithEffects "successes" spec beta delta
    }
    |> build

let again = declareAgain [| "A"; "B"; "C" |]
sameDraws "means after a reload" (model.PredictExpectedResponse posterior) (again.PredictExpectedResponse loaded)
sameDraws "simulated counts after a reload" (model.Simulate(posterior, 5UL)) (again.Simulate(loaded, 5UL))
passed "the model declared again"

for name, keys in
    [
        "reordered schools after a reload", [| "C"; "A"; "B" |]
        "another school after a reload", [| "A"; "B"; "C"; "D" |]
    ] do
    let error =
        try
            (declareAgain keys).PredictExpectedResponse loaded |> ignore
            "no error"
        with :? ArgumentException as error ->
            error.Message

    // The deviations of the first term are the first parameter with a value for each school.
    if not (error.Contains("'school.intercept.z'", StringComparison.Ordinal)) then
        failwith (name + ": expected an error about the schools, found " + error)

    passed name

// A file also keeps the comparer of the keys, and an order that is not alphabetical. F# saves and loads this one.
let reloadedMixedCase =
    let groups = GroupIndex.Create(mixedCase, [| "C"; "A"; "B" |])
    let options = NutsOptions(1UL, Chains = 2, Warmup = 30, Draws = 20)
    use file = new MemoryStream(save (Methods.Fit(schoolModel groups, options)))
    ParameterDraws.Load<Posterior> file

let mixedCaseSchools = schoolsOf reloadedMixedCase["school.slope.effect"]
sameList "keys in their own order after a reload" [ "C"; "A"; "B" ] mixedCaseSchools.Keys

sameList
    "mapped codes without case after a reload"
    [ 0; 2 ]
    (mixedCaseSchools.Map(ReadOnlySpan<string> [| "c"; "b" |]).Codes.ToArray())

passed "key order and keys that ignore case after a reload"

// An earlier build saved this file. The checks above load only what this build has just saved, so they still pass if a
// change to the format breaks older files. A reader that uses no library code took these values from the file.
let earlier =
    match Assembly.GetExecutingAssembly().GetManifestResourceStream "posterior-v1.axiotypic" with
    | null -> failwith "The program does not hold the earlier file."
    | resource ->
        use file = resource
        Methods.Load file

sameList "an earlier file, chains and draws" [ 4; 200 ] [ earlier.Chains; earlier.Draws ]
same "an earlier file, seed" 123UL earlier.Seed

for term, column in [ "intercept", "Intercept"; "slope1", "age"; "slope2", "income" ] do
    let effect = earlier["school." + term + ".effect"]
    checkLabels "an earlier file" [ "C"; "A"; "B"; "D" ] effect
    same ("an earlier file, column of " + effect.Name) column (nonNull effect.EffectColumn).DisplayName

// One draw, not the first of its chain and not in the first chain, so that swapped axes give other values.
let draw = earlier.GetDraw(2, 57)

let values =
    [
        "beta", [ -0.21805608223575762; 0.5065768898368134; -0.5322490037557623 ]
        "school.intercept.scale", [ 1.198573982261744 ]
        "school.correlation", [ -0.5360382395879273; 0.032308016611997316; -0.5549598154414621 ]
        "school.intercept.effect", [ 0.8124596422122338; -0.46988756197706244; -0.36229230354049907; 1.606677644854199 ]
        "school.slope1.effect",
        [ -0.21964515887478975; -0.021743871143555575; -0.002176619461650871; -0.1123037424541974 ]
        "school.slope2.effect", [ 0.04725204857716236; 0.006162589719685613; 0.030351066564541666; 0.04915318129128907 ]
    ]

sameList "an earlier file, variables" (List.map fst values) (earlier.Variables |> Seq.map _.Name)

for name, expected in values do
    sameList ("an earlier file, draw of " + name) expected [ for i in 0 .. earlier[name].Length - 1 -> draw[name, i] ]

let transition = earlier.Statistics(2)[57]
sameList
    "an earlier file, log density and energy"
    [ -43.585837993459705; 56.70427259633647 ]
    [ transition.LogDensity; transition.Energy ]
same "an earlier file, leapfrog steps" 15 transition.LeapfrogSteps
passed "a file from an earlier build"

// Version 2 of the format added bounds, and a block whose columns have different transforms. The same reader took these
// values. The unit tests fail if this checkout has no such file.
match Assembly.GetExecutingAssembly().GetManifestResourceStream "posterior-v2.axiotypic" with
| null -> Console.WriteLine "skipped: a file of version 2, because these fixtures have none"
| resource ->
    use file = resource
    let bounded = Methods.Load file
    sameList "a file of version 2, chains and draws" [ 2; 30 ] [ bounded.Chains; bounded.Draws ]
    sameList "a file of version 2, variables" [ "beta"; "noise" ] (bounded.Variables |> Seq.map _.Name)

    sameList
        "a file of version 2, columns"
        [ "Intercept"; "dose"; "age"; "weight" ]
        ((nonNull bounded["beta"].Schema).Columns |> Seq.map _.DisplayName)

    let draw = bounded.GetDraw(1, 17)

    sameList
        "a file of version 2, draw of beta"
        [ -0.03463572395218702; 1.2760318844143104; 0.35046089238688805; 0.25489553901651385 ]
        [ for i in 0..3 -> draw["beta", i] ]

    same "a file of version 2, draw of noise" 0.38690144875888777 draw["noise"]
    passed "a file of version 2"

// The same reader took these values from a file with an approximate curve. It also calculated the curve from the
// coefficients and the interval in the file, and its largest difference from the values in "grid" was 2e-15.
match Assembly.GetExecutingAssembly().GetManifestResourceStream "posterior-v2-curve.axiotypic" with
| null -> Console.WriteLine "skipped: a curve in a file of version 2, because these fixtures have none"
| resource ->
    use file = resource
    let saved = Methods.Load file
    let dimension = nonNull saved["trend.coefficients"].Dimension
    let basis = nonNull dimension.Basis
    sameList "a saved curve, interval" [ 3.25; 7.5 ] [ basis.Center; basis.HalfWidth ]
    same "a saved curve, functions" 10 basis.Count
    let draw = saved.GetDraw(1, 17)

    sameList
        "a saved curve, one draw of the grid"
        [ 0.02364980919814243; 0.6215154129958337; -1.4227521676233799 ]
        [ for i in 0..2 -> draw["grid", i] ]

    let curve = saved.PredictCurve("trend", [| 0.5; 4.; 8. |])["trend"]

    for i in 0..2 do
        nearAll ("a saved curve, value " + string i + ", draw") 1e-12 (saved["grid"].Draws i) (curve.Draws i)

    passed "a curve in a file of version 2"
