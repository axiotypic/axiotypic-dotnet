// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module ReferencePopulation

open System
open Axiotypic.Statistics.Bayesian

// The unit is one trial. Each cell of the population names a group and says how many of the trials belong to it.
// The result is a probability per trial. Multiply it by the total to get the expected number of successes.
//
// The draws hold no rate for a group that the model did not fit. Such a cell is refused unless newGroupRate says
// which rate to use for every group of that kind.
let ratePerTrial (fittedRates: Expr) (newGroupRate: Expr option) (population: (int * int) array) =
    // Every unfitted cell points to the same appended entry. A vector would silently lose all but its first rate.
    if newGroupRate |> Option.exists (fun rate -> rate.Length <> 1) then
        invalidArg (nameof newGroupRate) "Supply one rate per draw for the unfitted cells."

    for group, trials in population do
        if group < 0 || trials < 0 then
            let message = $"Group {group} has {trials} trials. Neither number can be negative."
            raise (ArgumentOutOfRangeException(nameof population, message))

        if group >= fittedRates.Length && newGroupRate.IsNone then
            let message = $"The model did not fit group {group}. Pass newGroupRate to say which rate to use."
            raise (ArgumentException(message, nameof population))

    let total = population |> Array.sumBy (fun (_, trials) -> int64 trials)

    if total = 0L then raise (ArgumentException("The population has no trials.", nameof population))

    // These weights add up to one over the cells. They are the same in every draw, and are not the draw weights.
    let share = population |> Array.map (fun (_, trials) -> float trials / float total)
    let index = population |> Array.map (fun (group, _) -> min group fittedRates.Length)

    let rates =
        match newGroupRate with
        | Some rate -> Functions.Concat(fittedRates, rate)
        | None -> fittedRates

    Functions.Sum(Expr.Constant(ReadOnlySpan<float> share) * Functions.Gather(rates, ReadOnlySpan<int> index))

// An example to check by hand. Two groups have rates (0.2, 0.8) in the first draw and (0.8, 0.2) in the second.
// The first draw has three times the weight of the second.
let twoDraws population =
    let model = Model()
    model.Parameter("x", Normal(0., 1.)) |> ignore
    let prior = model.SamplePrior(2, seed = 1UL)
    let x = prior["x"].Draws()
    let next = prior.Reweight(fun draw -> log (if draw.Draw = 0 then 3. else 1.)).BeginUpdate()

    // This is 0 in the first draw and 1 in the second, whatever the two values of x are.
    let second = (next.Fitted "x" - x[0]) / (x[1] - x[0])

    // The log odds of 0.8 are log 4, and those of 0.2 are -log 4. Average the rates, not the log odds.
    let logOdds = (1. - 2. * second) * Expr.Constant(ReadOnlySpan<float> [| -log 4.; log 4. |])
    next.Deterministic("average", ratePerTrial (Functions.Logistic logOdds) None population) |> ignore
    next.Update()
