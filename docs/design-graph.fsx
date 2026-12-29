// Run from the repository root after a Release build of bayesian/bayesian.slnf.
#I "../bayesian/test/Axiotypic.Statistics.Bayesian.Tests/bin/Release/net11.0"
#r "System.Numerics.Tensors.dll"
#r "Axiotypic.Collections.dll"
#r "Axiotypic.Content.dll"
#r "Axiotypic.Numerics.dll"
#r "Axiotypic.DataFrames.dll"
#r "Axiotypic.Statistics.dll"
#r "Axiotypic.Statistics.GaussianProcesses.dll"
#r "Axiotypic.Statistics.Modeling.dll"
#r "Axiotypic.Statistics.Bayesian.dll"

open System
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Numerics.RandomNumbers
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Bayesian
open Axiotypic.Statistics.Bayesian.Sampling

let check label expected actual =
    if not (Double.IsFinite actual) || abs (actual - expected) > 1e-12 then
        failwithf "%s expected %.15g, got %.15g" label expected actual

let age = Series.Create([| 8.; 10.; 12.; 8.; 10.; 12.; 8.; 10.; 12. |], name = "age")
let levels = CategorySet<string>([| "C"; "A"; "B" |])
let group = Series.Create([| "A"; "A"; "A"; "B"; "B"; "B"; "C"; "C"; "C" |], name = "group", categories = levels)

let groups =
    DesignMatrixBuilder()
        .Intercept()
        .Continuous(age, center = Center.Mean)
        .Categorical(group)
        .Interaction(age, group)
        .Build()

let expected = [| 1.; 2.; 1.; 0.; 2.; 0. |]
Array.iter2 (check "B at 12") expected (groups.RowSpan(5).ToArray())

let x = Series.Create([| -1.; 0.; 1. |], name = "x")
let design = DesignMatrixBuilder().Intercept().Continuous(x).Build()
let model = Model()
let beta = model.Coefficients("beta", design.Schema, Normal(0., 1.))
// Subtracting the known offsets gives the shared regression observations [1; 4; 4].
let y = Series.Create([| 2.; 3.; 6. |], name = "score")
let shifts = Series.Create([| 1.; -1.; 2. |], name = "baseline")
let spec = RegressionSpec(design, Response.Gaussian(y), Link.Identity, Offset.Fixed(shifts))
let fixedBeta = design.Schema.BindCoefficients(ReadOnlySpan<float>([| 1.; 2. |]))
Array.iter2 (check "training prediction") [| 0.; 0.; 5. |] (spec.PredictMean(fixedBeta))
let change = Contrast.Difference(design, first = 2, second = 0)
check "change excluding offsets" 4. (change.Evaluate(fixedBeta)[0])
let joint = Contrast.Stack(change, Contrast.ForColumn(design.Schema.Columns[0]))
let hypothesis = joint.EqualTo(ReadOnlySpan<float>([| 4.; 1. |]))
Array.iter2 (check "contrast") (hypothesis.Target.ToArray()) (joint.Evaluate(fixedBeta))
let symbolic = joint.Evaluate(beta)
if symbolic.Length <> 2 then failwith "Unexpected number of symbolic contrasts"
model.Observe("y", spec, beta, Expr.FromDouble 1.)
let target = model.Compile()
let gradient = Array.zeroCreate<float> target.CoordinateCount
let value = target.Evaluate(ReadOnlySpan<float>([| 1.; 2. |]), Span<float>(gradient))
check "log density" (-2.5 * log (2. * Math.PI) - 9.5) value
Array.iter2 (check "gradient") [| 5.; -3. |] gradient

let leapfrog = LeapfrogIntegrator(target, ReadOnlySpan<float>([| 0.25; 1. / 3. |]))
let start = leapfrog.CreateState(fixedBeta.AsReadOnlySpan(), ReadOnlySpan<float>([| 0.5; -1. |]))
let endpoint = start.Copy()
for step in [ 0.05; -0.05 ] do
    if not (leapfrog.TryStep(endpoint, step)) then failwith "Rejected leapfrog step"
Array.iter2 (check "position") (start.Position.ToArray()) (endpoint.Position.ToArray())
Array.iter2 (check "momentum") (start.Momentum.ToArray()) (endpoint.Momentum.ToArray())
check "energy" start.Hamiltonian endpoint.Hamiltonian
let refreshed = endpoint.Copy(ReadOnlySpan<float>([| 2.; 3. |]))
check "refreshed kinetic energy" 2. refreshed.KineticEnergy
check "cached density" endpoint.LogDensity refreshed.LogDensity

// A formula over series produces the same specification as the explicit builder.
module GaussianFormulas =
    open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

    let scores = Series.Create([| 1.; 2.; 3.; 4.; 5.; 6.; 7.; 8.; 9. |], name = "scores")
    let centered = Continuous(age, center = Center.Mean)
    let g = Effect group
    let direct = Gaussian(scores).On(Intercept + centered * g, Link.Identity)
    let uncentered = Gaussian(scores).On(Intercept + Cross(age, group), Link.Identity)
    Array.iter2 (check "series crossing") [| 1.; 12.; 1.; 0.; 12.; 0. |] (uncentered.Design.RowSpan(5).ToArray())

    let frame = DataFrame()
    frame.Add age
    frame.Add group
    frame.Add scores
    let a = Formula.Continuous<float>("age", center = Center.Mean)
    let factor = Formula.Categorical<string>("group")
    let recipe = Formula.Gaussian("scores").On(Formula.Intercept + a * factor, Link.Identity)
    let named = recipe.Bind(frame)
    for i in 0 .. groups.RowCount - 1 do
        for bound in [ direct; named ] do
            Array.iter2 (check "formula") (groups.RowSpan(i).ToArray()) (bound.Design.RowSpan(i).ToArray())

    // The graph consumes the same schema, including the fitted response and training offsets.
    let regression = Gaussian(y).On(Intercept + Effect x, Link.Identity, Offset.Fixed(shifts))
    let graph = Model()
    let coefficients = graph.Coefficients("beta", regression.Design.Schema, Normal(0., 1.))
    graph.Observe("y", regression, coefficients, Expr.FromDouble 1.)
    let derivatives = Array.zeroCreate<float> 2
    let density = graph.Compile().Evaluate(fixedBeta.AsReadOnlySpan(), Span<float>(derivatives))
    check "formula density" value density
    Array.iter2 (check "formula gradient") gradient derivatives

// A parameter shared by two terms receives both derivatives.
let custom = Model()
let theta = custom.FreeParameter("theta")
custom.AddLogDensity(-(theta * theta) + theta)
let score = Array.zeroCreate<float> 1
let result = custom.Compile().Evaluate(ReadOnlySpan<float>([| 2. |]), Span<float>(score))
check "shared parameter value" -2. result
check "shared parameter derivative" -3. score[0]
let trajectory = NutsTrajectory(leapfrog, stepSize = 0.4, maxDepth = 8)
let draw = trajectory.Transition(start, Philox(17))
if draw.Termination = NutsTermination.Divergence || draw.LeapfrogSteps < 1 then failwith "Invalid NUTS transition"
let selectedGradient = Array.zeroCreate<float> target.CoordinateCount
let selectedDensity = target.Evaluate(draw.State.Position, Span<float>(selectedGradient))
check "selected density" selectedDensity draw.State.LogDensity
Array.iter2 (check "selected gradient") selectedGradient (draw.State.Gradient.ToArray())
printfn "NUTS stopped at depth %d after %d steps (%A)." draw.Depth draw.LeapfrogSteps draw.Termination

let stream = Philox(412)
let warm = NutsWarmup.Run(start, stream, iterations = 500)
let step = warm.Trajectory.StepSize
if not (Double.IsFinite step && step > 0.) then failwith "Invalid adapted step size"
let first = warm.Trajectory.Transition(warm.State, stream)
let second = warm.Trajectory.Transition(first.State, stream)
check "frozen step" step warm.Trajectory.StepSize
let sampledGradient = Array.zeroCreate<float> target.CoordinateCount
check "sampled density" (target.Evaluate(second.State.Position, Span<float>(sampledGradient))) second.State.LogDensity
Array.iter2 (check "sampled gradient") sampledGradient (second.State.Gradient.ToArray())
printfn
    "NUTS warm-up used %d transitions. Frozen step %.6g, mean acceptance %.4f."
    warm.Iterations
    step
    warm.MeanAcceptance

printfn
    "F# design, regression, graph and leapfrog checks passed. Gaussian log density %.12f, gradient %A"
    value
    gradient

let settings = NutsOptions(412UL, Chains = 2, Warmup = 250, Draws = 100, MaxDegreeOfParallelism = 2)
let run = NutsSampler.Sample(target, settings)
let serial =
    NutsSampler.Sample(target, NutsOptions(412UL, Chains = 2, Warmup = 250, Draws = 100, MaxDegreeOfParallelism = 1))
let positions = Array.zeroCreate<float>(settings.Chains * settings.Draws * target.CoordinateCount)
run.CopyDrawsTo(System.Numerics.Tensors.TensorSpan<float>(positions, ReadOnlySpan<nativeint>([| 2n; 100n; 2n |])))
for chain in run.Chains do
    if chain.MassUpdates < 1 then failwith "No mass updates"
    let draws = chain.Positions
    let other = serial.Chains[chain.Index].Positions
    for i in 0 .. settings.Draws - 1 do
        for j in 0 .. target.CoordinateCount - 1 do
            let index = ReadOnlySpan<nativeint>([| nativeint i; nativeint j |])
            let offset = (chain.Index * settings.Draws + i) * target.CoordinateCount + j
            check "export" draws[index] positions[offset]
            if draws[index] <> other[index] then failwith "Parallel replay failed"
printfn "F# adaptive NUTS replayed %d parallel chains." run.Chains.Count

model.Deterministic("mu", spec.PredictMean(beta)) |> ignore
let posterior = model.Sample(settings)
let slopes = posterior["beta"]
let slopeSummary = slopes.Summary(1)
let diagnosticBuffer = Array.zeroCreate<float>(posterior.Chains * posterior.Draws)
let diagnoseSlope () =
    let shape = ReadOnlySpan<nativeint>([| nativeint posterior.Chains; nativeint posterior.Draws |])
    let chains = System.Numerics.Tensors.TensorSpan<float>(diagnosticBuffer, shape)
    slopes.CopyDrawsTo(1, chains)
    ChainDiagnostics.Evaluate(System.Numerics.Tensors.ReadOnlyTensorSpan<float>(diagnosticBuffer, shape))
let struct (rHat, ess) = diagnoseSlope ()
check "slope R-hat" slopeSummary.RHat rHat
check "slope ESS" slopeSummary.EffectiveSampleSize ess
let paired = posterior.GetDraw(0, 0)
check "paired mean" (paired["beta", 0] - paired["beta", 1] + 1.) paired["mu", 0]
printfn "F# named posterior passed. Slope R-hat %.4f, ESS %.2f." rHat ess

let prior = model.SamplePrior(draws = 100, seed = 412UL)
let before = model.Simulate(prior, seed = 16UL)
let futureFrame = DataFrame()
futureFrame.Add(Series.Create([| 2. |], name = "x"))
let futureRows = design.Schema.Transform(futureFrame)
model.Outcome(
    "future",
    spec,
    futureRows,
    beta,
    offset = Offset.Fixed(ReadOnlySpan<float>([| 0. |])),
    standardDeviation = Expr.FromDouble 1.
)
let conditional = model.PredictExpectedResponse(posterior)
check "new row" (paired["beta", 0] + 2. * paired["beta", 1]) (conditional["future"].Draws()[0])
let after = model.Simulate(posterior, seed = 17UL)
if before.Chains <> 1 || after.Chains <> posterior.Chains || after["y"].Length <> 3 then
    failwith "Predictive draw shape changed"
Array.iter2 (check "predicted response") (posterior["mu"].Draws(1)) (conditional["y"].Draws(1))
if after["y"].Draws(1) = conditional["y"].Draws(1) then failwith "Observation noise missing"
printfn "F# prior and posterior predictive simulation passed."

let likelihood = model.LogLikelihood(posterior, "y")
let loo = likelihood.Loo()
let waic = likelihood.Waic()
check "WAIC" (-2. * waic.Elpd) waic.InformationCriterion
check "pointwise LOO" loo.Elpd (loo.Pointwise |> Seq.sumBy (fun unit -> unit.Elpd))
let other = Model()
let otherBeta = other.Coefficients("beta", design.Schema, Normal(0., 2.))
other.Observe("y", spec, otherBeta, Expr.FromDouble 1.)
let candidate = other.LogLikelihood(other.Sample(settings), "y").Loo()
let comparison = ModelComparison.Compare(loo, candidate)
check "paired difference" (candidate.Elpd - loo.Elpd) comparison.ElpdDifference
printfn
    "F# LOO difference %.4f, paired SE %.4f, warnings %b."
    comparison.ElpdDifference
    comparison.StandardError
    comparison.HasWarnings

let update = posterior.BeginUpdate()
update.RetainAll()
let extra =
    RegressionSpec(
        futureRows,
        Response.Gaussian(ReadOnlySpan<float>([| 5. |])),
        Link.Identity,
        Offset.Fixed(ReadOnlySpan<float>([| 0. |]))
    )
update.Observe("extra", extra, update.FittedCoefficients("beta"), Expr.FromDouble 1.)
let updated = update.Update()
let directWeights =
    posterior.Reweight(fun (draw: JointDraw) ->
        let error = 5. - (draw["beta", 0] + 2. * draw["beta", 1])
        -0.5 * error * error)
Array.iter2 (check "importance weight") (updated.Weights()) (directWeights.Weights())
let updatedPrediction = model.PredictExpectedResponse(updated)
check
    "updated prediction"
    (updated["beta"].Summary(0).Mean + 2. * updated["beta"].Summary(1).Mean)
    (updatedPrediction["future"].Summary().Mean)
let later = updated.BeginUpdate()
let saved = later.Retain("beta")
let shift = later.Parameter("shift", Normal(0., 1.))
let laterMean = Functions.Sum(saved) + shift
later.Observe("new", Normal(laterMean, 1.), ReadOnlySpan<float>([| 3. |]))
let expanded = later.Update(drawsEach = 3, seed = 81UL)
if expanded.UpdateCount <> 2u || expanded.Draws <> 3 * posterior.Draws then failwith "Update indices"
check "total weight" 1. (expanded.Weights() |> Array.sum)
printfn "F# posterior update passed. Pareto k %.4f." updated.UpdateDiagnostics.WeightCheck.ParetoK

later.Outcome("next", Normal(laterMean, 1.), 1)
let selected = expanded.Resample(seed = 82UL)
let moved = later.ResampleAndMove(expanded, moves = 4, stepSize = 0.3, seed = 82UL)
let replayed = expanded.Resample(seed = 82UL)
if selected.Ancestors |> Seq.toArray <> (replayed.Ancestors |> Seq.toArray) then failwith "Resampling replay"
// Resample selects across all chains, and each chain of the moves selects its own draws.
if moved.Ancestors |> Seq.indexed |> Seq.exists (fun (i, ancestor) -> i / moved.Draws <> ancestor / expanded.Draws) then
    failwith "Draws from another chain"
if not moved.HasSeparateChains || isNull selected.RHatUnavailableReason then failwith "Separate chains"
if moved.Draws <> posterior.Draws || moved.MoveCount <> 4 then failwith "Move counts"
let expectedNext = later.PredictExpectedResponse(moved)
let simulatedNext = later.Simulate(moved, 83UL)
let future = expectedNext["next"].Draws()
for i in 0 .. future.Length - 1 do
    let row = moved.GetDraw(i / moved.Draws, i % moved.Draws)
    check "new group mean" (row["beta", 0] + row["beta", 1] + row["shift"]) future[i]
if simulatedNext["next"].Draws() = future then failwith "Missing new-group noise"
printfn "F# resampling, conditional moves and new-group simulation passed."

module SchoolLines =
    open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula

    let age10 = Series.Create([| -1.; -1.; 0.; 1.; 1.; 0. |], name = "age10")
    let school =
        Series.Create(
            [| "B"; "A"; "C"; "B"; "C"; "A" |],
            name = "school",
            categories = CategorySet<string>([| "C"; "A"; "B" |])
        )
    let hits = Series.Create([| 3; 4; 5; 7; 8; 5 |], name = "successes")
    let trials = Series.Create(Array.create 6 10, name = "trials")
    let line = Intercept + Effect age10
    let counts = Binomial(hits, trials)
    let independent = counts.On(line + Varying(line, school, Covariance.Diagonal))
    let correlated = counts.On(line + Varying(line, school))
    let frame = DataFrame()
    frame.Add age10
    frame.Add school
    frame.Add hits
    frame.Add trials
    let population = Formula.Intercept + Formula.Continuous<float>("age10")
    let grouped = Formula.Varying(population, Formula.Group<string>("school"), Covariance.Diagonal)
    let named = Formula.Binomial("successes", "trials").On(population + grouped).Bind(frame)
    let design = DesignMatrixBuilder().Intercept().Continuous(age10).Build()
    let built =
        RegressionSpec(design, Response.Binomial(hits, trials), Link.Logit)
            .WithVarying(GroupIndex.Create(school), design, Covariance.Diagonal)

    for bound in [ independent; named; built ] do
        let block = bound.Varying[0]
        if block.Covariance <> Covariance.Diagonal || block.Groups.Codes.ToArray() <> [| 1; 0; 2; 1; 2; 0 |] then
            failwith "Unexpected school block"
        for i in 0 .. design.RowCount - 1 do
            Array.iter2 (check "school line") (design.RowSpan(i).ToArray()) (block.Design.RowSpan(i).ToArray())
    printfn "F# varying intercept and slope bindings passed."

    // The formula and a component built on the group dimension use the same coordinates.
    let buildSchool (bound: RegressionSpec) (prior: GaussianGroupPrior) =
        let graph = Model()
        let beta = graph.Coefficients("beta", bound.Design.Schema, Normal(0., 1.))
        let u = graph.GroupEffects("school", bound.Varying[0], prior)
        graph.Observe("successes", bound, beta, varying = [| u |])
        graph.Compile()

    let scales: RealDistribution array = [| HalfNormal(1.); HalfNormal(0.5) |]
    let diagonal = buildSchool independent (GaussianGroupPrior.Diagonal(scales))
    let pairPrior = GaussianGroupPrior.Correlated(scales, CorrelationPrior.Lkj(2.))
    let pair = buildSchool correlated pairPrior
    let evaluate (target: CompiledModel) (q: float[]) =
        let derivatives = Array.zeroCreate<float> target.CoordinateCount
        let density = target.Evaluate(ReadOnlySpan<float>(q), Span<float>(derivatives))
        density, derivatives

    let q = [| 0.25; 0.5; log 0.5; 1.; -1.; 0.; log 0.25; -1.; 0.; 1. |]
    let independentValue, independentGradient = evaluate diagonal q
    let explicitModel = Model()
    let baseline = counts.On(line)
    let beta = explicitModel.Coefficients("beta", baseline.Design.Schema, Normal(0., 1.))
    let keys = GroupIndex.Create(school)
    let deviation (scope: ModelScope) (scale: float) =
        let sd = scope.Parameter("scale", HalfNormal(scale))
        let z = scope.Parameter("z", Normal(0., 1.), Dimension.ForGroups(keys))
        let effect = scope.Deterministic("effect", sd * z)
        Functions.ByRow(keys, effect)

    let schoolScope = explicitModel.Scope("school")
    let intercept = deviation (schoolScope.Scope("intercept")) 1.
    let slope = deviation (schoolScope.Scope("slope")) 0.5
    let localAge = Functions.DesignColumn(design, design.Schema.Columns[1])
    explicitModel.Observe("successes", baseline, beta, additionalPredictor = intercept + slope * localAge)
    let explicitValue, explicitGradient = evaluate (explicitModel.Compile()) q
    check "school components" independentValue explicitValue
    Array.iter2 (check "school derivatives") independentGradient explicitGradient
    let pairQ = [| 0.25; 0.5; log 0.5; log 0.25; log 4.; 1.; -1.; 0.; -1.; 0.; 1. |]
    let pairValue, pairGradient = evaluate pair pairQ
    check "partial logit derivative" -1.18660297468617 pairGradient[4]

    let study = Series.Create([| -1.; 1.; 1.; 1.; -1.; -1. |], name = "study")
    let terms = line + Effect study
    let multiple = counts.On(terms + Varying(terms, school))
    let triplePrior =
        GaussianGroupPrior.Correlated([| HalfNormal(1.); HalfNormal(0.5); HalfNormal(0.5) |], CorrelationPrior.Lkj(2.))
    let full = buildSchool multiple triplePrior
    let position =
        [|
            0.25
            0.5
            -0.25
            log 0.5
            log 0.25
            log 0.4
            log 4.
            -log 9.
            log 4.
            1.
            -1.
            0.
            -1.
            0.
            1.
            0.5
            -1.
            1.
        |]
    let joint, _ = evaluate full position
    check "two slopes" -36.06529188216334 joint
    printfn "F# school densities %.12f, %.12f and %.12f." independentValue pairValue joint

module ExactGaussianProcesses =
    let inputs = [| 0.; 1. |]
    let response = [| 1.; -1. |]
    let length = 1. / sqrt (2. * log 2.)

    let fit = GaussianProcess.Condition(ReadOnlySpan<float>(inputs), ReadOnlySpan<float>(response), length, 1., 0.5)

    let joint = fit.PredictJointLatent(ReadOnlySpan<float>(inputs))
    check "latent mean" 0.5 joint.Mean[0]
    check "latent variance" (5. / 16.) joint.Variance[0]

    let model = Model()
    let noise = model.FreeParameter("noiseVariance")

    model.ObserveGaussianProcess(
        "y",
        ReadOnlySpan<float>(inputs),
        ReadOnlySpan<float>(response),
        Expr.Constant(length),
        Expr.Constant(1.),
        noise
    )

    let gradient = Array.zeroCreate<float> 1
    let density = model.Compile().Evaluate(ReadOnlySpan<float>([| 0.5 |]), Span<float>(gradient))
    check "joint log likelihood" fit.LogMarginalLikelihood density
    check "noise variance score" 0.25 gradient[0]
    printfn "F# exact Gaussian process conditioning and marginal score passed."
