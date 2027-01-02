// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.FSharp

open System
open System.Numerics
open Axiotypic.Statistics.Modeling
open Axiotypic.Statistics.Bayesian

/// <summary>
/// A reusable part of a Bayesian model that produces a value of type <c>'T</c> when run in a model scope.
/// </summary>
/// <remarks>
/// <para>
/// For example, <c>parameter "mu" (Normal(0., 1.))</c> produces a step. Inside <c>bayes</c>, bind it with <c>let!</c>
/// to get an <c>Expr</c> representing the unknown mean. The expression is a calculation that the model evaluates at
/// each choice of parameter values. A draw is one set of sampled values. Read the draws from the fit by name.
/// </para>
/// <para>
/// Running a step repeats its declarations. To share a parameter, bind its step once and reuse the expression. To
/// repeat a component with distinct names, use <c>scope</c>.
/// </para>
/// </remarks>
[<Sealed>]
type Step<'T>

/// <summary>Converts between F# model steps and .NET delegates that run in a supplied model scope.</summary>
[<RequireQualifiedAccess>]
module Step =
    /// <summary>Wraps a .NET component as a step, deferring the call until the step runs.</summary>
    /// <remarks>
    /// The component receives the current scope on every run. Its return value becomes the result of the step.
    /// Exceptions from the component propagate to the caller.
    /// </remarks>
    /// <example>
    /// Use a delegate to declare a parameter, then record a calculation in the same scope.
    /// <code lang="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    ///
    /// let declare = Func&lt;ModelScope, Expr>(fun s -> s.Parameter("x", Normal(0., 1.)))
    /// let part =
    ///     bayes {
    ///         let! x = Step.ofFunc declare
    ///         return! deterministic "twice" (x + x)
    ///     }
    ///
    /// let model = Model()
    /// let twice = (Step.toFunc part).Invoke(model.Scope("sensor"))
    /// let draws = model.SamplePrior(100, 42UL)
    /// let values = draws["sensor.twice"].Draws()
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentNullException">The delegate is null.</exception>
    val ofFunc: componentFn: Func<ModelScope, 'T> -> Step<'T>
    /// <summary>Returns a delegate that runs the step in the scope supplied by its caller.</summary>
    /// <remarks>
    /// Each invocation adds the declarations to the caller's model and returns the step's result. Use different scopes
    /// for repeated invocations that declare the same names.
    /// </remarks>
    val toFunc: step: Step<'T> -> Func<ModelScope, 'T>
    /// <summary>Runs a component for each item, in order, and returns an array of the results in that order.</summary>
    /// <remarks>
    /// Creating this step enumerates <c>items</c> once and copies the results into an array. The copy is shallow.
    /// For example, if each item contains a mutable array, the step still refers to that array. Each time the step
    /// runs, it calls <c>declare</c> for each saved item and runs the resulting steps in order. Inside a delayed
    /// <c>bayes</c> body the call to <c>Step.traverse</c> itself happens at each build.
    /// <para>
    /// Use a <c>for</c> loop when each component returns <c>unit</c>. The loop enumerates its input as it runs.
    /// </para>
    /// </remarks>
    /// <example>
    /// Give each predictor its own slope, then add the contributions to the mean of four readings.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    ///
    /// let predictors = [ "heat", [| -1.; 0.; 0.; 1. |]; "rain", [| 1.; -1.; 1.; -1. |] ]
    /// let effect (name, x: float array) =
    ///     bayes {
    ///         let! slope = parameter name (normal 0. 1.)
    ///         return slope * x
    ///     }
    ///
    /// let model =
    ///     bayes {
    ///         let! level = parameter "level" (normal 0. 1.)
    ///         let! effects = Step.traverse effect predictors
    ///         do! observeValues "y" (normal (level + Array.sum effects) 1.) [| 0.4; -0.2; 1.1; 0.7 |]
    ///     }
    ///     |> build
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentNullException">The sequence of items is null.</exception>
    val traverse: declare: ('T -> Step<'U>) -> items: 'T seq -> Step<'U array>

/// <summary>Implements the F# computation expression <c>bayes { ... }</c>.</summary>
/// <remarks>
/// Use <c>bayes</c> to compose declarations. F# translates the expressions inside the braces into calls to these
/// members. The resulting step runs in declaration order when you build the model.
/// <para>
/// For example, <c>let! mu = parameter "mu" (normal 0. 1.)</c> binds a symbolic expression.
/// A later <c>let shifted = mu + 2.</c> builds another expression. Both get numerical values when the
/// model is evaluated. Use ordinary F# control flow for decisions you can make when building the model.
/// </para>
/// </remarks>
[<Sealed>]
type BayesBuilder =
    /// <summary>
    /// Runs the first step once, then passes its result to the next step in the same scope. Implements <c>let!</c> and
    /// <c>do!</c>.
    /// </summary>
    member Bind: Step<'T> * ('T -> Step<'U>) -> Step<'U>
    /// <summary>Wraps the value after <c>return</c> in a step that adds no declarations.</summary>
    member Return: 'T -> Step<'T>
    /// <summary>Uses the step after <c>return!</c> as the rest of the program, preserving its result.</summary>
    member ReturnFrom: Step<'T> -> Step<'T>
    /// <summary>
    /// Supplies a step that does nothing and returns <c>unit</c>, for example when an optional declaration is skipped.
    /// </summary>
    member Zero: unit -> Step<unit>
    /// <summary>Defers the body of <c>bayes</c> until the step runs. Each build evaluates the body again.</summary>
    member Delay: (unit -> Step<'T>) -> Step<'T>
    /// <summary>
    /// Runs two steps in order in the same scope. The first returns <c>unit</c> and the second supplies the result.
    /// </summary>
    member Combine: Step<unit> * Step<'T> -> Step<'T>
    /// <summary>
    /// Runs the body once for each item, in order in the same scope. Implements <c>for</c>. End the body with
    /// <c>do!</c> or <c>return ()</c>. Use <c>Step.traverse</c> to keep a result for each item.
    /// </summary>
    /// <exception cref="T:System.ArgumentNullException">The sequence of items is null.</exception>
    member For: items: 'T seq * body: ('T -> Step<unit>) -> Step<unit>

/// <summary>Settings for a regression likelihood with optional group effects and an extra predictor.</summary>
/// <remarks>
/// Start with <c>ObservationOptions.Default</c> and set the fields that the specification requires. The record holds
/// the supplied array. The <c>observeWith</c> function copies it when it creates the step.
/// <para>
/// The linear predictor adds the contributions from the design, the offset, the group effects and
/// <c>AdditionalPredictor</c>. For a Gaussian response this gives the mean. For binomial and Poisson
/// responses it gives the log odds and log mean, respectively. Supply <c>StandardDeviation</c> only for
/// a Gaussian response.
/// </para>
/// </remarks>
[<NoEquality; NoComparison>]
type ObservationOptions =
    {
        /// <summary>
        /// Positive Gaussian residual standard deviation, shared or one per row. Use <c>None</c> for counts.
        /// </summary>
        StandardDeviation: Expr option
        /// <summary>
        /// An optional term added to the linear predictor before converting it to a mean or probability. Use one value
        /// for all rows or one per row.
        /// </summary>
        AdditionalPredictor: Expr option
        /// <summary>
        /// One result of <c>groupEffects</c> per varying block, in specification order. Use an empty array if there are
        /// no blocks.
        /// </summary>
        Varying: GroupEffect array
    }

    /// <summary>A starting record with no group effects and <c>None</c> for the other fields.</summary>
    static member Default: ObservationOptions

/// <summary>Inputs for predicting a regression response on a set of rows.</summary>
/// <remarks>
/// Start with <c>OutcomeOptions.Default</c> and set the fields required by the training specification. The record holds
/// the supplied arrays. The <c>outcome</c> function copies both arrays when it creates the step. For example, a
/// subsequent change to <c>Trials</c> will not affect that step.
/// <para>
/// For binomial data, use <c>Trials</c> to specify the number of trials for each prediction.
/// For example, with probability 0.3 and 20 trials, the expected response is 6 successes. For
/// Gaussian data the residual scale affects the simulated readings while leaving the mean unchanged.
/// </para>
/// </remarks>
[<NoEquality; NoComparison>]
type OutcomeOptions =
    {
        /// <summary>
        /// Known shifts for the prediction rows, of the same kind used in training. Use <c>None</c> if training had no
        /// offset.
        /// </summary>
        Offset: Offset option
        /// <summary>
        /// One nonnegative trial count per binomial row. Use an empty array for Gaussian and Poisson responses.
        /// </summary>
        Trials: int array
        /// <summary>
        /// Positive Gaussian measurement standard deviation, shared or one per row. Use <c>None</c> for counts.
        /// </summary>
        StandardDeviation: Expr option
        /// <summary>
        /// An optional term added to the linear predictor before converting it to a mean or probability. Use one value
        /// for all rows or one per row.
        /// </summary>
        AdditionalPredictor: Expr option
        /// <summary>
        /// One fitted group effect per varying block, in specification order. Use <c>GroupEffect.ForRows</c> to map the
        /// effects to the prediction rows.
        /// </summary>
        Varying: GroupEffect array
    }

    /// <summary>
    /// A starting record with empty arrays for trials and group effects and <c>None</c> for the other fields.
    /// </summary>
    static member Default: OutcomeOptions

/// <summary>F# steps for declaring parameters, observations and predictions in a Bayesian model.</summary>
/// <remarks>
/// <para>
/// Opening <c>Axiotypic.Statistics.Bayesian.FSharp</c> brings these functions into scope. A prior describes plausible
/// values of an unknown quantity before seeing the data. A likelihood measures how well each choice of parameters
/// explains the observations, using their probability or density. Multiplying the prior density by the
/// likelihood and scaling the result to have total probability one gives the posterior density.
/// </para>
/// <para>
/// Use <c>parameter</c> for an unknown quantity, an observation step for data you have, and an outcome step
/// for data you want to predict. A draw holds one value for each scalar unknown. Keep values from the same
/// draw together when calculating a difference, ratio or prediction.
/// </para>
/// <para>
/// Each declaration name must be nonblank and contain no dots or control characters. The fully qualified names must be
/// unique within the model. A step rejects a null data array with <c>ArgumentNullException</c> when created. It checks
/// names and model inputs when it runs. Invalid names or expressions from a different model raise
/// <c>ArgumentException</c>.
/// </para>
/// </remarks>
[<AutoOpen>]
module ModelProgram =
    /// <summary>Combines model declarations into a step that can be built more than once.</summary>
    /// <remarks>
    /// Use <c>let!</c> to run a step and bind its result, <c>let</c> for an ordinary F# calculation, and <c>do!</c> for
    /// a step that returns <c>unit</c>. Use <c>build</c> for a program returning <c>unit</c>, or <c>buildWith</c>
    /// to keep a result. Call <c>Sample</c> to fit the resulting model. Inspect the report from
    /// <c>CheckSampling()</c> before interpreting summaries or predictions.
    /// </remarks>
    /// <example>
    /// Estimate a success probability p from 6 successes in 9 independent trials. Starting with a uniform Beta(1, 1)
    /// prior, add 6 successes and 3 failures to the two shapes. The posterior is Beta(7, 4), with mean 7/11. In 10 new
    /// trials the expected count at each draw is 10p. A simulation also includes the variation in the trials
    /// themselves.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let model =
    ///     bayes {
    ///         let! p = parameter "p" (Beta(1., 1.))
    ///         let hits = Binomial p
    ///         do! observeSuccesses "hits" hits (Response.Binomial([| 6 |], 9))
    ///         do! outcomeSuccesses "next" hits [| 10 |]
    ///     }
    ///     |> build
    ///
    /// let fit = model.Sample(NutsOptions(42UL))
    /// printfn "%O" (fit.CheckSampling())
    /// printfn "Mean probability %.3f" (fit["p"].Summary().Mean)
    /// let expected = model.PredictExpectedResponse(fit).["next"]
    /// let simulated = model.Simulate(fit, 43UL).["next"]
    /// </code>
    /// </example>
    val bayes: BayesBuilder
    /// <summary>
    /// Runs a program returning <c>unit</c> in the root scope of a fresh model and returns that model.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each call repeats the declarations. No sampling takes place. Use <c>SamplePrior</c> to draw before conditioning
    /// on observations, or <c>Sample</c> for posterior draws. Errors from declarations propagate to the caller.
    /// </para>
    /// <para>
    /// A declaration that takes a data array copies it when it creates the step. Inside a delayed <c>bayes</c> body
    /// that happens at each build. To keep a snapshot across builds, create the step outside the body or copy the array
    /// first.
    /// </para>
    /// </remarks>
    /// <example>
    /// The first observation uses 2.0 and the second uses 5.0. Both are measurements of the same unknown mean.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    ///
    /// let readings = [| 2. |]
    /// let snapshot = Array.copy readings
    /// let program =
    ///     bayes {
    ///         let! mu = parameter "mu" (Normal(0., 1.))
    ///         let sensor = Normal(mu, 1.)
    ///         do! observeValues "first" sensor snapshot
    ///         do! observeValues "second" sensor readings
    ///     }
    ///
    /// readings[0] &lt;- 5.
    /// let model = build program
    /// </code>
    /// </example>
    val build: program: Step<unit> -> Model
    /// <summary>
    /// Runs a program in the root scope of a fresh model and returns that model with the result of the program.
    /// </summary>
    /// <remarks>
    /// Return the expressions that you need after the fit, for example to add an outcome. Use them only with the model
    /// from the same call. Each call repeats the declarations, as <c>build</c> does.
    /// </remarks>
    /// <example>
    /// Fit the mean of three readings, then add a prediction of one more. The expected response at each draw is mu.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    ///
    /// let struct (model, (mu, sd)) =
    ///     bayes {
    ///         let! mu = parameter "mu" (normal 0. 1.)
    ///         let! sd = parameter "sd" (halfNormal 1.)
    ///         do! observeValues "y" (normal mu sd) [| 0.1; -0.2; 0.4 |]
    ///         return mu, sd
    ///     }
    ///     |> buildWith
    ///
    /// let fit = model.Sample(NutsOptions(42UL))
    /// model.Outcome("next", normal mu sd, 1)
    /// let expected = model.PredictExpectedResponse(fit).["next"].Draws()
    /// </code>
    /// </example>
    val buildWith: program: Step<'T> -> struct (Model * 'T)
    /// <summary>Runs a component under a name prefix and returns its result to the surrounding program.</summary>
    /// <remarks>
    /// Nested scopes join name segments with dots. All scopes share one model, so a component can use a parameter from
    /// its parent. Separate names alone do not imply statistical independence.
    /// </remarks>
    /// <example>
    /// Declare a bias for each sensor and keep the difference at each draw. The names are <c>left.bias</c>,
    /// <c>right.bias</c> and <c>difference</c>.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    ///
    /// let bias = parameter "bias" (Normal(0., 1.))
    /// let sensors =
    ///     bayes {
    ///         let! a = scope "left" bias
    ///         let! b = scope "right" bias
    ///         let! _ = deterministic "difference" (a - b)
    ///         return ()
    ///     }
    ///     |> build
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentException">
    /// The scope name is blank or contains a dot or a control character.
    /// </exception>
    val scope: name: string -> program: Step<'T> -> Step<'T>

    /// <summary>Declares one real parameter with constant prior density over the whole real line.</summary>
    /// <remarks>
    /// This flat prior cannot be normalized. Make sure the likelihood and any extra factors give a posterior with
    /// finite, positive integral. The model cannot use <c>SamplePrior</c>, even if you supply a prior density through
    /// <c>addLogDensity</c>. Use <c>parameter</c> for a distribution with a draw function.
    /// </remarks>
    val freeParameter: name: string -> Step<Expr>
    /// <summary>Declares one real parameter with a flat prior for each element of a dimension.</summary>
    /// <remarks>
    /// A constant density on the whole real line cannot be normalized. The model cannot use <c>SamplePrior</c>. Each
    /// element needs to contribute to the density. Saving it as an output does not constrain it. If the density reads
    /// this vector only through <c>Functions.Gather</c>, <c>Sample</c> throws <c>InvalidOperationException</c> if the
    /// indices omit an element. Building and compiling alone do not run that check.
    /// </remarks>
    val freeParameterOn: name: string -> dimension: Dimension -> Step<Expr>
    /// <summary>Adds a single number to the model's log density.</summary>
    /// <remarks>
    /// <para>
    /// Adding a term multiplies the density by the exponential of that term. For example,
    /// <c>do! addLogDensity (-0.5 * x * x)</c> gives a free scalar x a standard normal density up to a constant. For
    /// independent terms in a vector, add them with <c>Functions.Sum</c>.
    /// </para>
    /// <para>
    /// The model cannot tell whether this factor represents a prior or data. It disables prior sampling and provides no
    /// individual observation scores for the factor. For a custom likelihood with one score per row, use
    /// <c>observeLogLikelihoods</c>.
    /// </para>
    /// </remarks>
    /// <example>
    /// Give a free parameter the shape of a standard normal prior, then observe 2 with standard deviation 1.
    /// The prior and the measurement have equal precision, so the posterior mean is halfway between 0 and 2.
    /// For routine use, <c>parameter "x" (normal 0. 1.)</c> also supports prior sampling.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    ///
    /// let model =
    ///     bayes {
    ///         let! x = freeParameter "x"
    ///         do! addLogDensity (-0.5 * x * x)
    ///         do! observeValues "reading" (normal x 1.) [| 2. |]
    ///     }
    ///     |> build
    ///
    /// let fit = model.Sample(NutsOptions 42UL)
    /// let estimate = fit["x"].Summary().Mean
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentException">
    /// The factor has more than one element or belongs to another model.
    /// </exception>
    val addLogDensity: factor: Expr -> Step<unit>

    /// <summary>Declares a scalar with a continuous prior and returns an expression on the prior's scale.</summary>
    /// <remarks>
    /// A prior can depend on earlier parameters. For example, <c>let! sd = parameter "sd" (HalfNormal 2.)</c> gives a
    /// positive scale that you can use in <c>Normal(0., sd)</c>. Here 2 is the standard deviation of the normal
    /// distribution before taking the absolute value. The sampler works with the logarithm of sd, but the expression
    /// and saved draws give sd itself.
    /// <para>
    /// A parameter is declared once. Reusing its expression in several observations makes them share the same
    /// unknown value. To let values vary by row or group, use <c>parameterOn</c> or <c>parameterBy</c>.
    /// </para>
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// A prior input has more than one value or comes from another model.
    /// </exception>
    val parameter: name: string -> prior: RealDistribution -> Step<Expr>
    /// <summary>Declares one parameter per element of a named dimension and returns a vector in that order.</summary>
    /// <remarks>
    /// Each prior input is shared or has one value per element. The elements are independent given those inputs. They
    /// can vary together across draws if, for example, they share an unknown mean. Inputs pair by position. Matching
    /// sets of names in a different order cause an <c>ArgumentException</c> at build time. Use <c>Functions.Gather</c>
    /// to reorder them.
    /// </remarks>
    /// <example>
    /// The sites share an unknown baseline. Given that baseline their levels vary independently with standard
    /// deviation 0.5. In the difference, the common baseline cancels, leaving variance 0.5² + 0.5² = 0.5.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    ///
    /// let sites = Dimension("site", [| "north"; "south" |])
    /// let model =
    ///     bayes {
    ///         let! baseline = parameter "baseline" (normal 0. 2.)
    ///         let! levels = parameterOn "levels" sites (normal baseline 0.5)
    ///         let! _ = deterministic "difference" (levels[0] - levels[1])
    ///         return ()
    ///     }
    ///     |> build
    ///
    /// let draws = model.SamplePrior(5000, 42UL)
    /// let spread = draws["difference"].Summary().StandardDeviation
    /// </code>
    /// </example>
    val parameterOn: name: string -> dimension: Dimension -> prior: RealDistribution -> Step<Expr>
    /// <summary>Declares one parameter per fitted group, in the key order of the group index.</summary>
    /// <remarks>
    /// Use <c>byRow</c> to look up the value for each observation. Rows from the same group share the same parameter.
    /// Each prior input can be shared or have one value per group. Even a key without observations gets a parameter.
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// A prior input has the wrong length, group dimension or key order.
    /// </exception>
    val parameterBy: name: string -> groups: GroupIndex -> prior: RealDistribution -> Step<Expr>
    /// <summary>Declares a scalar with a normal or Student t prior, and chooses what the sampler moves.</summary>
    /// <remarks>
    /// Both forms describe the same model. <c>ParameterCoordinates.Values</c> is the form of <c>parameter</c> and works with
    /// any prior. <c>ParameterCoordinates.Standardized</c> samples the distance from the location divided by the scale, and
    /// saves it under the name plus <c>.z</c>. The value itself is then a calculation with the name that you gave.
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// A prior input has more than one value or comes from another model, or the prior has no standardized form.
    /// </exception>
    /// <exception cref="T:System.ArgumentOutOfRangeException">The coordinates are not one of the defined values.</exception>
    val parameterWith: name: string -> prior: RealDistribution -> coordinates: ParameterCoordinates -> Step<Expr>
    /// <summary>Declares one value per element of a dimension, and chooses what the sampler moves.</summary>
    /// <remarks>
    /// Both forms describe the same model as <c>parameterOn</c>. <c>ParameterCoordinates.Values</c> is its form and works
    /// with any prior. <c>ParameterCoordinates.Standardized</c> needs a normal or Student t prior. It samples the distance
    /// of each value from the location divided by the scale. It usually samples better if the data say little about each
    /// value. If they fix each value closely, sample the values themselves.
    /// <para>
    /// The standardized values are saved under the name plus <c>.z</c>. The values themselves are then a calculation with the
    /// name that you gave. A saved posterior needs a model in the form of its fit.
    /// </para>
    /// </remarks>
    /// <example>
    /// Each site has one noisy reading, which says little about its own level.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    ///
    /// let sites = Dimension("site", [| "north"; "south"; "east"; "west" |])
    /// let model =
    ///     bayes {
    ///         let! mean = parameter "mean" (normal 0. 5.)
    ///         let! spread = parameter "spread" (halfNormal 2.)
    ///         let! level = parameterOnWith "level" sites (normal mean spread) ParameterCoordinates.Standardized
    ///         do! observeValues "reading" (normal level 3.) [| 2.1; -0.4; 1.7; 3.2 |]
    ///     }
    ///     |> build
    ///
    /// let fit = model.Sample(NutsOptions 42UL)
    /// let north = fit["level"].Summary(0).Mean
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentException">
    /// A prior input has the wrong length, element order or model, or the prior has no standardized form.
    /// </exception>
    /// <exception cref="T:System.ArgumentOutOfRangeException">The coordinates are not one of the defined values.</exception>
    val parameterOnWith:
        name: string ->
        dimension: Dimension ->
        prior: RealDistribution ->
        coordinates: ParameterCoordinates ->
            Step<Expr>
    /// <summary>Declares one value per fitted group, and chooses what the sampler moves.</summary>
    /// <remarks>
    /// Both forms describe the same model as <c>parameterBy</c>. See <c>parameterOnWith</c> for the two forms and how to
    /// choose. Use <c>byRow</c> to look up the value for each observation.
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// A prior input has the wrong length, group dimension or key order, or the prior has no standardized form.
    /// </exception>
    /// <exception cref="T:System.ArgumentOutOfRangeException">The coordinates are not one of the defined values.</exception>
    val parameterByWith:
        name: string -> groups: GroupIndex -> prior: RealDistribution -> coordinates: ParameterCoordinates -> Step<Expr>
    /// <summary>Names a calculation, saves its value at each retained draw and returns the expression.</summary>
    /// <remarks>
    /// This adds no evidence. For example, if x is the log odds of success,
    /// <c>let! p = deterministic "p" (Functions.Logistic x)</c> saves the corresponding probability 1 / (1 + exp(−x)).
    /// The mean of these probabilities generally differs from the probability calculated from the mean log odds.
    /// </remarks>
    /// <example>
    /// For independent trials with a common probability p of success, the chance of no successes in two
    /// trials is (1 − p)². Subtract from one to get the probability of at least one success. A uniform prior
    /// on p gives an average probability of 2/3. Plugging in the mean p of 0.5 would give 0.75.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    ///
    /// let model =
    ///     bayes {
    ///         let! p = parameter "p" (beta 1. 1.)
    ///         let miss = 1. - p
    ///         let! _ = deterministic "atLeastOne" (1. - miss * miss)
    ///         return ()
    ///     }
    ///     |> build
    ///
    /// let draws = model.SamplePrior(10_000, 42UL)
    /// let chance = draws["atLeastOne"].Summary().Mean
    /// </code>
    /// </example>
    val deterministic: name: string -> value: Expr -> Step<Expr>
    /// <summary>
    /// Adds one continuous observation per array element and copies the array when the step is created.
    /// </summary>
    /// <remarks>
    /// Given the distribution inputs, the observations are independent. For <c>Normal(mu, sd)</c>, mu is the mean and
    /// sd is the standard deviation of an individual measurement in the same units. Each input can be shared or have
    /// one value per observation.
    /// <para>
    /// For example, take two readings of a known zero signal with a sensor whose bias b is unknown. Both
    /// readings can use <c>normal b 0.5</c>. Each adds a term to the log likelihood. The noise is independent
    /// given b, even though uncertainty about b affects both readings.
    /// </para>
    /// </remarks>
    /// <example>
    /// Estimate the center of four readings, one far from the others. The last argument is the scale.
    /// With four degrees of freedom and scale 1, each reading has conditional variance 2.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    ///
    /// let model =
    ///     bayes {
    ///         let! center = parameter "center" (normal 0. 5.)
    ///         do! observeValues "y" (studentT 4. center 1.) [| 0.1; -0.2; 0.3; 9. |]
    ///     }
    ///     |> build
    ///
    /// let fit = model.Sample(NutsOptions 42UL)
    /// let estimate = fit["center"].Summary().Mean
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentException">
    /// The array is empty, a value is nonfinite or outside the distribution's range, or the inputs do not match the
    /// rows or model.
    /// </exception>
    val observeValues: name: string -> distribution: RealDistribution -> observed: float array -> Step<unit>

    /// <summary>
    /// Adds one natural log probability or log density per observation and keeps the rows separate for scoring.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Supply the complete expression in <c>terms</c>, including all constants and the dependence on the observed data.
    /// The step copies <c>observed</c> for comparison. The values do not enter the formula automatically.
    /// Use <c>LikelihoodKind.Probability</c> for discrete outcomes and <c>LikelihoodKind.Density</c> for continuous
    /// measurements. A log probability is at most zero, while a log density can be positive.
    /// </para>
    /// <para>
    /// If a log probability is above zero by more than 1e-6, a fit, an update or a score throws
    /// <c>ArithmeticException</c> with the response and the row. Terms without a parameter fail when you build the model.
    /// </para>
    /// <para>
    /// Prior sampling remains available with suitable priors. The terms alone give no rule for generating observations
    /// or their means. Calling <c>Simulate</c> or <c>PredictExpectedResponse</c> on this model throws
    /// <c>InvalidOperationException</c>. For continuous measurements, <c>CustomDistribution</c> lets you supply a draw
    /// function for simulation and a mean for expected responses.
    /// </para>
    /// <para>
    /// For counts of successes in known numbers of trials, use <c>observeLogLikelihoodsWithTrials</c>. It also keeps the
    /// trial counts, which a comparison with a binomial model needs.
    /// </para>
    /// </remarks>
    /// <example>
    /// For independent trials with success probability p, one success followed by one failure has log likelihood ln(p)
    /// + ln(1 − p). Keep both contributions so each trial can be scored separately.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    ///
    /// let model =
    ///     bayes {
    ///         let! logOdds = parameter "logOdds" (Normal(0., 1.))
    ///         let hit = Functions.LogLogistic logOdds
    ///         let miss = Functions.Log1mLogistic logOdds
    ///         let terms = Functions.Concat(hit, miss)
    ///         do! observeLogLikelihoods "trials" terms LikelihoodKind.Probability [| 1.; 0. |]
    ///     }
    ///     |> build
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentException">
    /// The observations are empty or nonfinite, the kind is invalid, the expression does not supply one term per row
    /// from this model, or terms without a parameter include a log probability above zero.
    /// </exception>
    val observeLogLikelihoods:
        name: string -> terms: Expr -> kind: LikelihoodKind -> observed: float array -> Step<unit>

    /// <summary>
    /// Adds one natural log probability per count of successes and keeps the number of trials in each row.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This works like <c>observeLogLikelihoods</c>, and also copies <c>trials</c>, with one total per row.
    /// <c>ModelComparison.Compare</c> refuses two scores whose trial counts differ. With the totals, you can compare this
    /// model with one that passes the same counts to <c>observeSuccesses</c>.
    /// </para>
    /// <para>
    /// The kind must be <c>LikelihoodKind.Probability</c>. Each value in <c>observed</c> must be a whole number from zero
    /// to the total for its row. The trial counts do not enter the formula automatically, so <c>terms</c> must already
    /// use them.
    /// </para>
    /// <para>
    /// Supply the full log probability of each count. If you write out the binomial formula as in the example below,
    /// include the log of the binomial coefficient once. The coefficient counts the ways to arrange the successes among
    /// the trials. Without it the posterior stays the same, but the scores are wrong. The terms from
    /// <c>Binomial(p).LogProbabilities(counts)</c> already include it.
    /// </para>
    /// </remarks>
    /// <example>
    /// The first row has 6 successes in 9 trials and the second has 3 in 5. There are 84 ways to arrange the first row
    /// and 10 ways to arrange the second.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    /// open type Axiotypic.Statistics.Bayesian.Functions
    ///
    /// let model =
    ///     bayes {
    ///         let! p = parameter "p" (Beta(2., 2.))
    ///         let ways = Expr.Constant [| log 84.; log 10. |]
    ///         let hits = Expr.Constant [| 6.; 3. |]
    ///         let misses = Expr.Constant [| 3.; 2. |]
    ///         let terms = ways + hits * Log p + misses * Log(1. - p)
    ///         do! observeLogLikelihoodsWithTrials "hits" terms LikelihoodKind.Probability [| 6.; 3. |] [| 9; 5 |]
    ///     }
    ///     |> build
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentException">
    /// The observations or trial counts are empty or differ in length, a count of successes is not a whole number from
    /// zero to its trial count, the kind is not a probability, the expression does not supply one term per row from this
    /// model, or terms without a parameter include a log probability above zero by more than 1e-6.
    /// </exception>
    val observeLogLikelihoodsWithTrials:
        name: string -> terms: Expr -> kind: LikelihoodKind -> observed: float array -> trials: int array -> Step<unit>

    /// <summary>Copies a matrix of measurements and adds one joint normal log density per row.</summary>
    /// <remarks>
    /// Use a row per subject and a column per measurement. Measurements within one row can be correlated. <c>nan</c>
    /// marks a missing entry. Only the observed columns contribute, so a completely missing row adds zero. Simulation
    /// generates entire new rows, without conditioning on the observed cells of a partially filled row.
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// The matrix is empty, contains an infinity or has dimensions incompatible with the distribution.
    /// </exception>
    val observeMultivariateNormal: name: string -> distribution: MultivariateNormal -> observed: float[,] -> Step<unit>

    /// <summary>
    /// Copies a numeric array for a continuous likelihood and converts its values to F# floats when the step runs.
    /// </summary>
    /// <remarks>
    /// Converting a large <c>int64</c> or a <c>decimal</c> to a double can lose precision. The distribution determines
    /// what the measurements mean. For example, a temperature recorded to the nearest integer can still use a normal
    /// model. Use <c>observeExactCounts</c> for a model of event counts.
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// A measurement is missing, nonfinite, outside the range of a double or outside the distribution's range.
    /// </exception>
    val observeNumeric:
        name: string -> distribution: RealDistribution -> observed: 'T array -> Step<unit>
            when 'T: struct and 'T: (new: unit -> 'T) and 'T :> ValueType and 'T :> INumberBase<'T>

    /// <summary>Adds one count of successes per row, with the number of trials supplied by the response.</summary>
    /// <remarks>
    /// For n independent trials with the same success probability p, a binomial count has mean n p and variance n p (1
    /// − p). The constructor takes p. For log odds x, use <c>Binomial(Functions.Logistic x)</c>. A <c>BetaBinomial</c>
    /// lets the probability vary between rows, with trials in a row sharing one probability.
    /// <para>
    /// Six successes in nine trials give one score for a single count, or nine scores if each trial has its own
    /// row. With a common p, the binomial likelihood for the count is 84 times the likelihood for one particular
    /// sequence of six successes and three failures, since there are 84 ways to arrange them. This constant
    /// cancels in the posterior for p. Leaving out a row asks a different prediction question in each case.
    /// </para>
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// A success count or trial count is missing, or the distribution does not match the rows.
    /// </exception>
    val observeSuccesses: name: string -> distribution: SuccessDistribution -> counts: BinomialResponse -> Step<unit>

    /// <summary>Copies one log odds predictor per answer after the reference, in label order.</summary>
    /// <exception cref="T:System.ArgumentException">There are no predictors or a predictor is null.</exception>
    val categorical: predictors: Expr array -> Categorical

    /// <summary>Adds one log probability per row, with the first label as the reference.</summary>
    /// <exception cref="T:System.ArgumentException">The distribution does not fit the labels, rows or model.</exception>
    val observeAnswers: name: string -> distribution: Categorical -> answers: UnorderedAnswers -> Step<unit>

    /// <summary>Copies the labels, reference first, and adds one joint log probability per row of counts.</summary>
    /// <exception cref="T:System.ArgumentException">The labels, counts, distribution or model do not agree.</exception>
    val observeAnswerCounts:
        name: string -> distribution: Categorical -> labels: string array -> counts: MultinomialResponse -> Step<unit>

    /// <summary>
    /// Creates a distribution that divides a row's total among categories with probabilities that vary between rows.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Supply at least two positive shapes in category order. Each shape can be shared or have one value per row. This
    /// function copies the array of expressions immediately. It returns a distribution, so bind it with <c>let</c>.
    /// </para>
    /// <para>
    /// Think of each row as first drawing category probabilities from a Dirichlet distribution, then drawing counts
    /// using those probabilities. Divide each shape by the sum of the shapes to get the mean proportion for that
    /// category. Holding these proportions fixed, a larger sum makes the probabilities vary less between rows.
    /// </para>
    /// </remarks>
    /// <example>
    /// In 20 trials the expected category counts are 6, 8 and 6. Their sum is always 20 in a simulation, although the
    /// individual counts vary.
    /// <code lang="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let rows = [| [| 3; 4; 3 |]; [| 5; 1; 4 |] |]
    /// let counts = Response.Multinomial(ReadOnlySpan&lt;int array> rows)
    /// let model =
    ///     bayes {
    ///         let! k = parameter "k" (LogNormal(1., 0.5))
    ///         let law = dirichletMultinomial [| 0.3 * k; 0.4 * k; 0.3 * k |]
    ///         do! observeCategories "votes" law counts
    ///         do! outcomeCategories "next" law [| 20 |]
    ///     }
    ///     |> build
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentException">There are fewer than two shapes.</exception>
    /// <exception cref="T:System.ArgumentOutOfRangeException">A constant shape is not positive.</exception>
    val dirichletMultinomial: shapes: Expr array -> DirichletMultinomial

    /// Copies one positive shape per category for a Dirichlet prior.
    val dirichlet: shapes: Expr array -> Dirichlet

    /// Declares proportions in category order. Use Functions.Log for their logarithms.
    val proportions: name: string -> dimension: Dimension -> prior: Dirichlet -> Step<Expr>

    /// <summary>Declares one vector of category proportions per group.</summary>
    /// <remarks>
    /// The categories cannot be the cells of another set of grouped proportions, or of a <c>zeroSumTable</c>, if group keys
    /// name them. A file could hold the names of those cells but not their keys. To use only the names, pass
    /// <c>Dimension(cells.Name, nonNull cells.ElementNames)</c>.
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// The shapes do not match the model or groups, the category dimension does not fit, or group keys name its cells.
    /// </exception>
    val proportionsBy:
        name: string -> groups: GroupIndex -> dimension: Dimension -> prior: Dirichlet -> Step<GroupedProportions>

    /// Adds one joint log probability per row of counts.
    val observeMultinomial: name: string -> distribution: Multinomial -> counts: MultinomialResponse -> Step<unit>

    /// Copies the row totals for future multinomial counts.
    val outcomeMultinomial: name: string -> distribution: Multinomial -> trials: int array -> Step<unit>

    /// <summary>Adds one joint log probability per row of category counts.</summary>
    /// <remarks>
    /// Each column must correspond to a shape in the same position in the distribution. The counts in a row sum to the
    /// number of trials. A row with no trials adds zero to the log likelihood.
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// The shapes do not match the number of categories or rows.
    /// </exception>
    val observeCategories:
        name: string -> distribution: DirichletMultinomial -> counts: MultinomialResponse -> Step<unit>

    /// <summary>Adds a likelihood for counts with no fixed upper limit, such as a Poisson or negative binomial.</summary>
    /// <remarks>
    /// The input to <c>Poisson</c> is the expected count for the whole row. At three events per hour, a two-hour row
    /// has mean and variance 6. If x is the log mean, use <c>Poisson(Functions.Exp x)</c>. A negative binomial
    /// distribution with mean m and precision r allows extra variation, with variance m + m² / r. To supply your own
    /// log probabilities, use a <c>CustomCountDistribution</c>.
    /// <para>
    /// The <c>PoissonResponse</c> holds the observed counts even if you choose a negative binomial likelihood.
    /// The distribution you pass determines the formula for the log probability. To pass an array of counts without a
    /// response, use <c>observeExactCounts</c>.
    /// </para>
    /// </remarks>
    /// <example>
    /// Estimate an hourly rate from three events in one hour and four in two hours. Starting with a gamma
    /// prior of shape 2 and rate 1, add the seven events to the shape and the three hours to the rate.
    /// The posterior mean is 9 / 4 events per hour. The expected number in two more hours is 4.5.
    /// <code lang="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let hours = [| 1.; 2. |]
    /// let counts = Response.Poisson(ReadOnlySpan [| 3; 4 |])
    /// let model =
    ///     bayes {
    ///         let! rate = parameter "rate" (gamma 2. 1.)
    ///         do! observeCounts "events" (poisson (rate * hours)) counts
    ///         do! outcomeCounts "next" (poisson (2. * rate)) 1
    ///     }
    ///     |> build
    ///
    /// let fit = model.Sample(NutsOptions 42UL)
    /// let expected = model.PredictExpectedResponse(fit).["next"].Summary().Mean
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentException">
    /// A count is missing, the distribution inputs do not match the rows, or the formula of a
    /// <c>CustomCountDistribution</c> is refused.
    /// </exception>
    val observeCounts: name: string -> distribution: CountDistribution -> counts: PoissonResponse -> Step<unit>

    /// <summary>Adds one exact count per row from an array, for counts with no known upper limit.</summary>
    /// <remarks>
    /// The step copies the array when created. It gives the same model as <c>observeCounts</c> with
    /// <c>Response.Poisson</c> of the same counts. Only the distribution chooses the likelihood.
    /// <para>
    /// If each row counts successes in a known number of trials, such as 6 correct answers to 9 questions, a count
    /// cannot exceed its trials. Use <c>observeSuccesses</c> with <c>Response.Binomial</c> instead. For counts reported
    /// as ranges, use <c>observeCountRanges</c>.
    /// </para>
    /// </remarks>
    /// <example>
    /// These counts vary more than a Poisson distribution allows, so the model uses a negative binomial.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    ///
    /// let model =
    ///     bayes {
    ///         let! mean = parameter "mean" (gamma 2. 1.)
    ///         let! precision = parameter "precision" (exponential 0.5)
    ///         do! observeExactCounts "events" (negativeBinomial mean precision) [| 3; 0; 10; 0; 5; 1; 2; 6 |]
    ///     }
    ///     |> build
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentNullException">The array is null.</exception>
    /// <exception cref="T:System.ArgumentOutOfRangeException">There are no counts.</exception>
    /// <exception cref="T:System.ArgumentException">
    /// A count is negative, the distribution inputs do not match the rows, or the formula of a
    /// <c>CustomCountDistribution</c> is refused.
    /// </exception>
    val observeExactCounts: name: string -> distribution: CountDistribution -> counts: int array -> Step<unit>

    /// <summary>Adds one count per row, reported exactly or between two inclusive limits.</summary>
    /// <remarks>
    /// The step copies the array when created. For <c>CountRange(1, 3)</c> the model adds the probabilities
    /// of 1, 2 and 3 before taking the logarithm. Use <c>CountRange 0</c> for an exact zero. Each row contributes
    /// one score. <c>Simulate</c> returns the underlying counts before the reporting rule is applied.
    /// A <c>CustomCountDistribution</c> accepts only exact counts.
    /// </remarks>
    /// <exception cref="T:System.ArgumentOutOfRangeException">There are no rows.</exception>
    /// <exception cref="T:System.ArgumentException">
    /// A custom distribution receives an interval with different endpoints, or the inputs do not match the rows.
    /// </exception>
    val observeCountRanges: name: string -> distribution: CountDistribution -> counts: CountRange array -> Step<unit>

    /// <summary>Copies the reports now. An exact value contributes its density and a range contributes its probability.</summary>
    /// <remarks>Predictions describe the values before censoring. Use ValueRange.Contains to check a report.</remarks>
    val observeValueRanges: name: string -> distribution: RealDistribution -> observed: ValueRange array -> Step<unit>

    /// <summary>Declares a regression coefficient for each column of the design, in schema order.</summary>
    /// <remarks>
    /// For a design with columns 1 and x, the coefficients a and b give the linear predictor a + b x. Each input of the
    /// prior can be shared or have one value per column. Vector inputs pair with columns by position. A positive prior
    /// applies to the intercept too. Use <c>coefficientsByColumn</c> to assign different priors.
    /// </remarks>
    val coefficients: name: string -> schema: DesignSchema -> prior: RealDistribution -> Step<CoefficientExpr>

    /// <summary>Declares a regression coefficient for each column of the design, and chooses what the sampler moves.</summary>
    /// <remarks>
    /// Both forms describe the same model as <c>coefficients</c>. <c>ParameterCoordinates.Values</c> is its form and works
    /// with any prior. <c>ParameterCoordinates.Standardized</c> needs a normal or Student t prior. It samples the distance
    /// of each coefficient from the location divided by the scale, and saves it under the name plus <c>.z</c>. The
    /// coefficients are then a calculation with the name that you gave, and they keep their columns.
    /// <para>
    /// The choice matters if the model estimates the scale of the coefficients. To leave the intercept out of that, give the
    /// prior one scale for each column. A saved posterior needs a model in the form of its fit.
    /// </para>
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// A prior input has the wrong length or comes from another model, or the prior has no standardized form.
    /// </exception>
    /// <exception cref="T:System.ArgumentOutOfRangeException">The coordinates are not one of the defined values.</exception>
    val coefficientsWith:
        name: string ->
        schema: DesignSchema ->
        prior: RealDistribution ->
        coordinates: ParameterCoordinates ->
            Step<CoefficientExpr>

    /// <summary>Declares regression coefficients whose prior follows from priors for probabilities.</summary>
    /// <remarks>
    /// Choose one profile (a row of predictor values) per coefficient. Encode the profiles with the training
    /// schema. Their rows must be linearly independent so that the log odds determine a unique set of coefficients.
    /// <c>InducedPrior.Logit</c> uses independent beta priors on the profile probabilities. The resulting coefficients
    /// can be correlated. Use them with <c>Link.Logit</c> and the same schema. For another link, use
    /// <c>InducedPrior.Probit</c> with <c>Functions.Phi</c>, or <c>InducedPrior.Cloglog</c> with
    /// <c>Functions.InverseCloglog</c>.
    /// <para>
    /// Here the dose is centered at 20. The log odds at doses 10 and 30 are a − 10b and a + 10b. The intercept a
    /// is their average and the slope b is their difference (high minus low) divided by 20. The two prior means
    /// for the probabilities are 2/7 and 5/7. They express beliefs before the six trials at each dose.
    /// </para>
    /// </remarks>
    /// <example>
    /// Set priors at two doses and build a model for the success counts at three doses.
    /// <code lang="fsharp">
    /// open System
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    /// open Axiotypic.Statistics.Distributions
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let doses = [| 10.; 20.; 30. |]
    /// let design = DesignMatrixBuilder().Intercept().Continuous&lt;float>("dose", doses, Center.Mean).Build()
    /// let passed = Response.Binomial(ReadOnlySpan&lt;int> [| 2; 3; 5 |], 6)
    /// let spec = RegressionSpec(design, passed, Link.Logit)
    ///
    /// let profiles = DataFrame()
    /// profiles.Add(Series.Create([| 10.; 30. |], name = "dose"))
    /// let anchors = design.Schema.Transform profiles
    /// let chances = [| BetaDistribution(2., 5.); BetaDistribution(5., 2.) |]
    /// let prior = InducedPrior.Logit(ProfileProbabilityPrior.Create(anchors, ReadOnlySpan chances))
    ///
    /// let model =
    ///     bayes {
    ///         let! beta = coefficientsFromProbabilities "beta" prior
    ///         do! observe "y" spec beta
    ///     }
    ///     |> build
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentNullException">The prior is null.</exception>
    val coefficientsFromProbabilities: name: string -> prior: InducedPrior -> Step<CoefficientExpr>

    /// <summary>Declares one coefficient per design column, with a separate prior for each assigned column.</summary>
    /// <remarks>
    /// Use column objects from the supplied schema. Each prior must have scalar inputs. The step copies the assignments
    /// when created. Their order does not matter. Use <c>Some prior</c> to give each unassigned column that prior, or
    /// <c>None</c> to require a complete set.
    /// </remarks>
    /// <example>
    /// Allow the intercept to be any real number and constrain the slope to be positive. The last argument to
    /// <c>observeGaussian</c> is the standard deviation of a measurement around the line.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let x = [| -1.; 0.; 1. |]
    /// let design = DesignMatrixBuilder().Intercept().Continuous&lt;float>("x", x).Build()
    /// let spec = RegressionSpec(design, Response.Gaussian([| 8.; 10.; 11. |]), Link.Identity)
    /// let priors: (DesignColumn * RealDistribution) array =
    ///     [| design.Schema.Columns[1], LogNormal(0., 0.5) |]
    ///
    /// let model =
    ///     bayes {
    ///         let! beta = coefficientsByColumn "beta" design.Schema priors (Some(Normal(10., 2.)))
    ///         do! observeGaussian "y" spec beta (Expr.FromDouble 1.)
    ///     }
    ///     |> build
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentException">
    /// A column belongs to another schema, is assigned twice or lacks a prior, or a prior is incompatible with this
    /// model.
    /// </exception>
    val coefficientsByColumn:
        name: string ->
        schema: DesignSchema ->
        priors: (DesignColumn * RealDistribution) array ->
        defaultPrior: RealDistribution option ->
            Step<CoefficientExpr>

    /// <summary>Copies the encoded values of a design column into a constant expression in observation order.</summary>
    /// <remarks>
    /// Use a column from the design's own schema. The result reflects any transformation used to encode the predictor.
    /// For example, a centered column contains differences from the training center.
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// The column belongs to another schema or the design has missing or nonfinite values.
    /// </exception>
    val designColumn: design: DesignMatrix -> column: DesignColumn -> Expr
    /// <summary>Looks up one group value for each observation, in row order.</summary>
    /// <remarks>
    /// Use an expression on the fitted group dimension, such as the result of <c>parameterBy</c>. Rows with the same
    /// key receive the same value. This is an expression, so bind it with <c>let</c>.
    /// </remarks>
    /// <example>
    /// The three readings come from sensors B, A and B. The first and third share one unknown mean but have independent
    /// measurement errors.
    /// <code lang="fsharp">
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let sensor = Series.Create([| "B"; "A"; "B" |], name = "sensor")
    /// let groups = GroupIndex.Create(sensor, [| "A"; "B" |])
    /// let model =
    ///     bayes {
    ///         let! means = parameterBy "means" groups (Normal(0., 2.))
    ///         let mu = byRow groups means
    ///         do! observeValues "reading" (Normal(mu, 0.5)) [| 1.2; -0.4; 0.9 |]
    ///     }
    ///     |> build
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentException">The expression does not use the fitted group dimension.</exception>
    /// <exception cref="T:System.InvalidOperationException">
    /// The index has no row mapping. A saved fit keeps the group keys only. Use the typed group index's <c>Map</c>
    /// method with the keys of the new rows first.
    /// </exception>
    val byRow: groups: GroupIndex -> effect: Expr -> Expr
    /// <summary>
    /// Declares a correlation matrix for the given number of variables and records the pairwise correlations.
    /// </summary>
    /// <remarks>
    /// The LKJ prior describes the correlations jointly. This keeps them consistent with one another. For two
    /// variables, <c>CorrelationPrior.Lkj 1.</c> gives a uniform correlation between −1 and 1. Larger shapes favor
    /// correlations closer to zero.
    /// <para>
    /// Read the correlations from the draws by name. For three variables the zero-based pairs are (1, 0),
    /// (2, 0) and (2, 1), in that order. To convert a correlation to a covariance, multiply it by the two
    /// standard deviations.
    /// </para>
    /// </remarks>
    /// <exception cref="T:System.ArgumentOutOfRangeException">
    /// The order is less than 2 or greater than 46,340.
    /// </exception>
    val correlationMatrix: name: string -> order: int -> prior: CorrelationPrior -> Step<CorrelationExpr>
    /// <summary>Lets a block of regression coefficients vary across groups.</summary>
    /// <remarks>
    /// For example, each school can have its own intercept and slope deviations from the population line. The model
    /// learns how much schools differ, allowing a school with few observations to borrow information from the others.
    /// Supply one prior for a positive standard deviation per local column. Use <c>GaussianGroupPrior.Correlated</c>
    /// for multiple columns with unstructured covariance and <c>GaussianGroupPrior.Diagonal</c> for deviations that are
    /// independent given their scales.
    /// <para>
    /// This sharing of information is called partial pooling. In a binomial regression, a school's
    /// intercept deviation shifts the log odds of success at the reference predictor values. A deviation
    /// of ln(2) doubles the odds. Starting from a probability of 0.5, that gives a probability of 2/3.
    /// </para>
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// The scales or correlation structure do not match the block, or the design is incomplete.
    /// </exception>
    val groupEffects: name: string -> block: VaryingBlock -> prior: GaussianGroupPrior -> Step<GroupEffect>
    /// <summary>Lets the coefficients of a block vary by group, and chooses what the sampler moves.</summary>
    /// <remarks>
    /// Both forms describe the same model and return the deviations from the population coefficients.
    /// <c>GroupCoordinates.StandardNormal</c> is the form of <c>groupEffects</c>. It usually samples better with few rows
    /// per group. <c>GroupCoordinates.GroupMeans</c> samples the coefficient of each group around the population
    /// coefficient. It usually samples better with many rows per group.
    /// <para>
    /// Pass the population coefficients of the same regression. A varying column uses the coefficient of the population
    /// column with the same name. If there is none, its population value is zero.
    /// </para>
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// The scales or correlation structure do not match the block, the design is incomplete, or the coefficients belong
    /// to another model.
    /// </exception>
    /// <exception cref="T:System.ArgumentOutOfRangeException">The coordinates are not one of the defined values.</exception>
    val groupEffectsWith:
        name: string ->
        block: VaryingBlock ->
        prior: GaussianGroupPrior ->
        coefficients: CoefficientExpr ->
        coordinates: GroupCoordinates ->
            Step<GroupEffect>
    /// <summary>Declares one effect per group, with all the effects adding up to zero.</summary>
    /// <remarks>
    /// Use these effects when the data hold every group that you want to describe, such as all the regions of a country.
    /// An intercept is then the average over exactly those groups, each with the same weight. If the groups are a sample
    /// from a wider population, or you need predictions for a new group, use <c>groupEffects</c>.
    /// <para>
    /// The scale is one positive float, parameter or calculation. The effects have the distribution that K independent
    /// normal effects with mean zero and standard deviation s have after you subtract their average. Each effect has
    /// variance s² (1 − 1/K), and each pair has covariance −s²/K. To give each effect the standard deviation s itself,
    /// multiply the scale by √(K / (K − 1)).
    /// </para>
    /// <para>
    /// The model samples K − 1 independent standard normal values, saved under the name plus <c>.z</c>, and calculates the
    /// effects from them. If a calculation gives a scale that is not positive, the density rejects the position and a prior
    /// draw raises <c>ArithmeticException</c>. With many rows per group and an estimated scale, these values can be slow to
    /// sample. Then use <c>zeroSumEffectsWith</c>.
    /// </para>
    /// </remarks>
    /// <example>
    /// Each of three regions has two readings, with a known standard deviation of 0.5.
    /// <code lang="fsharp">
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let region = Series.Create([| "North"; "South"; "East"; "North"; "South"; "East" |], name = "region")
    /// let regions = GroupIndex.Create(region, [| "North"; "South"; "East" |])
    /// let model =
    ///     bayes {
    ///         let! average = parameter "average" (normal 0. 5.)
    ///         let! scale = parameter "scale" (halfNormal 1.)
    ///         let! effect = zeroSumEffects "region" (Dimension.ForGroups regions) scale
    ///         do! observeValues "y" (normal (average + effect[regions]) 0.5) [| 2.1; 3.4; 2.9; 1.8; 3.9; 3.2 |]
    ///     }
    ///     |> build
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentException">
    /// The dimension has fewer than two elements, or the scale has more than one value or belongs to another model.
    /// </exception>
    /// <exception cref="T:System.ArgumentOutOfRangeException">A constant scale is not finite or not positive.</exception>
    val inline zeroSumEffects:
        name: string -> dimension: Dimension -> scale: ^Scale -> Step<Expr>
            when (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)
    /// <summary>Declares effects that add up to zero, and chooses what the sampler moves.</summary>
    /// <remarks>
    /// Both forms describe the same model as <c>zeroSumEffects</c> and return its effects.
    /// <c>ZeroSumCoordinates.StandardNormal</c> is the form of <c>zeroSumEffects</c>. It usually samples better with few
    /// rows per group. <c>ZeroSumCoordinates.EffectScale</c> samples K − 1 values from a normal distribution whose standard
    /// deviation is the scale. It usually samples better with many rows in nearly every group and an estimated scale.
    /// <para>
    /// The sampled values are saved under the name plus <c>.z</c> for the first form and <c>.contrast</c> for the second.
    /// A saved posterior needs a model in the form of its fit.
    /// </para>
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// The dimension has fewer than two elements, or the scale has more than one value or belongs to another model.
    /// </exception>
    /// <exception cref="T:System.ArgumentOutOfRangeException">
    /// A constant scale is not finite or not positive, or the coordinates are not one of the defined values.
    /// </exception>
    val inline zeroSumEffectsWith:
        name: string -> dimension: Dimension -> scale: ^Scale -> coordinates: ZeroSumCoordinates -> Step<Expr>
            when (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)
    /// <summary>Declares one effect for each cell of a table. Every row and every column of the table adds up to zero.</summary>
    /// <remarks>
    /// Use a table to let the difference between the columns vary by row, where the data hold every row and every column that
    /// you want to describe. Give the rows and the columns effects of their own with <c>zeroSumEffects</c>. Without them the
    /// model assumes that all rows have the same average and that all columns do. Look up the cell of each row of the data
    /// with both groupings, as in <c>table[years, ages]</c>.
    /// <para>
    /// The scale is one positive float, parameter or calculation. The effects have the distribution that independent normal
    /// effects with mean zero and standard deviation s have after you subtract the average of each row and of each column,
    /// and add back the average of the table. With R rows and C columns each effect has variance s² (1 − 1/R)(1 − 1/C). To
    /// give each effect the standard deviation s itself, multiply the scale by √(R / (R − 1) × C / (C − 1)).
    /// </para>
    /// <para>
    /// The model samples (R − 1)(C − 1) independent standard normal values, saved under the name plus <c>.z</c>, and
    /// calculates the effects from them. If a calculation gives a scale that is not positive, the density rejects the position
    /// and a prior draw raises <c>ArithmeticException</c>. With many rows of data per cell and an estimated scale, these
    /// values can be slow to sample. Then use <c>zeroSumTableWith</c>.
    /// </para>
    /// <para>
    /// The rows and the columns cannot be the cells of another table, or the proportions of <c>proportionsBy</c>, if group
    /// keys name them. A file could hold the names of those cells but not their keys. To use only the names, pass
    /// <c>Dimension(cells.Name, nonNull cells.ElementNames)</c>.
    /// </para>
    /// </remarks>
    /// <example>
    /// A survey asked three age groups the same question in two years. Each cell has one average answer, with a known
    /// standard deviation of 0.2.
    /// <code lang="fsharp">
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let year = Series.Create([| 2024; 2024; 2024; 2025; 2025; 2025 |], name = "year")
    /// let years = GroupIndex.Create(year, [| 2024; 2025 |])
    /// let age = Series.Create([| "18-39"; "40-64"; "65+"; "18-39"; "40-64"; "65+" |], name = "age")
    /// let ages = GroupIndex.Create(age, [| "18-39"; "40-64"; "65+" |])
    /// let model =
    ///     bayes {
    ///         let! average = parameter "average" (normal 0. 5.)
    ///         let! yearEffect = zeroSumEffects "year" (Dimension.ForGroups years) 1.
    ///         let! ageEffect = zeroSumEffects "age" (Dimension.ForGroups ages) 1.
    ///         let! table = zeroSumTable "year:age" (Dimension.ForGroups years) (Dimension.ForGroups ages) 0.5
    ///         let mean = average + yearEffect[years] + ageEffect[ages] + table[years, ages]
    ///         do! observeValues "y" (normal mean 0.2) [| 3.1; 3.4; 4.0; 2.7; 3.3; 4.4 |]
    ///     }
    ///     |> build
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentException">
    /// A dimension has fewer than two elements, has two group keys with the same text or has cells that group keys name, or
    /// the scale has more than one value or belongs to another model.
    /// </exception>
    /// <exception cref="T:System.ArgumentOutOfRangeException">A constant scale is not finite or not positive.</exception>
    val inline zeroSumTable:
        name: string -> rows: Dimension -> columns: Dimension -> scale: ^Scale -> Step<ZeroSumEffectTable>
            when (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)
    /// <summary>Declares a table whose rows and columns add up to zero, and chooses what the sampler moves.</summary>
    /// <remarks>
    /// Both forms describe the same model as <c>zeroSumTable</c> and return its effects.
    /// <c>ZeroSumCoordinates.StandardNormal</c> is the form of <c>zeroSumTable</c>. It usually samples better with few
    /// observations per cell. <c>ZeroSumCoordinates.EffectScale</c> samples (R − 1)(C − 1) values from a normal
    /// distribution whose standard deviation is the scale. It usually samples better with many observations in nearly every
    /// cell and an estimated scale.
    /// <para>
    /// The sampled values are saved under the name plus <c>.z</c> for the first form and <c>.contrast</c> for the second.
    /// A saved posterior needs a model in the form of its fit.
    /// </para>
    /// <para>
    /// As for <c>zeroSumTable</c>, the rows and the columns cannot be cells that group keys name. To use only the names, pass
    /// <c>Dimension(cells.Name, nonNull cells.ElementNames)</c>.
    /// </para>
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// A dimension has fewer than two elements, has two group keys with the same text or has cells that group keys name, or
    /// the scale has more than one value or belongs to another model.
    /// </exception>
    /// <exception cref="T:System.ArgumentOutOfRangeException">
    /// A constant scale is not finite or not positive, or the coordinates are not one of the defined values.
    /// </exception>
    val inline zeroSumTableWith:
        name: string ->
        rows: Dimension ->
        columns: Dimension ->
        scale: ^Scale ->
        coordinates: ZeroSumCoordinates ->
            Step<ZeroSumEffectTable>
            when (^Scale or DistributionInput): (static member op_Implicit: ^Scale -> DistributionInput)
    /// <summary>Adds the binomial or Poisson likelihood of a regression without varying blocks.</summary>
    /// <remarks>
    /// Multiply each predictor by its coefficient, then add the products and any known offset. This sum is the linear
    /// predictor. For binomial data the predictor is the log odds of success. The inverse logit,
    /// <c>Functions.Logistic</c>, converts it to a probability. For Poisson data it is the log mean.
    /// <c>Functions.Exp</c> converts it to an expected count. Use <c>observeGaussian</c> for continuous normal
    /// measurements.
    /// </remarks>
    val observe: name: string -> spec: RegressionSpec -> beta: CoefficientExpr -> Step<unit>
    /// <summary>Adds a binomial or Poisson regression with a custom contribution to its linear predictor.</summary>
    /// <remarks>
    /// Use a specification without varying blocks. Supply one <c>delta</c> for all rows or one per row. With a logit
    /// link, adding ln(2) doubles the odds of success, p / (1 − p), where p is the probability of success. With a log
    /// link, it doubles the expected count. The specification already includes any offset.
    /// </remarks>
    val observeWithEffects: name: string -> spec: RegressionSpec -> beta: CoefficientExpr -> delta: Expr -> Step<unit>
    /// <summary>Adds a Gaussian regression with a known or estimated residual standard deviation.</summary>
    /// <remarks>
    /// With the identity link, the linear predictor gives the mean response. The positive <c>sd</c> measures the spread
    /// of individual observations around that mean, in response units. Use one value for all rows or one per row. For a
    /// specification with varying blocks, use <c>observeGaussianMixed</c>.
    /// <para>
    /// For example, a fitted mean of 10 and a residual standard deviation of 2 put about 95% of new
    /// measurements between 6 and 14 at that draw. Predictions across draws also include uncertainty in
    /// the mean and any estimated standard deviation.
    /// </para>
    /// </remarks>
    val observeGaussian: name: string -> spec: RegressionSpec -> beta: CoefficientExpr -> sd: Expr -> Step<unit>
    /// <summary>Adds a Gaussian regression with a custom contribution to the mean.</summary>
    /// <remarks>
    /// Use a specification without varying blocks. With the identity link, <c>delta</c> shifts the mean in response
    /// units and <c>sd</c> is the positive residual standard deviation. Each can be shared across rows or supplied per
    /// row. The model adds any offset once.
    /// </remarks>
    val observeGaussianWithEffects:
        name: string -> spec: RegressionSpec -> beta: CoefficientExpr -> sd: Expr -> delta: Expr -> Step<unit>
    /// <summary>Adds a binomial or Poisson regression with group effects.</summary>
    /// <remarks>
    /// Pass one result of <c>groupEffects</c> for each block of <c>spec.Varying</c>, in the same order. The step copies
    /// the array. Group contributions enter the linear predictor before it is converted to a probability or an expected
    /// count.
    /// </remarks>
    val observeMixed:
        name: string -> spec: RegressionSpec -> beta: CoefficientExpr -> varying: GroupEffect array -> Step<unit>
    /// <summary>Adds a Gaussian regression with group effects and residual standard deviation <c>sd</c>.</summary>
    /// <remarks>
    /// The group scales describe variation between groups. The positive <c>sd</c> describes the remaining observation
    /// noise, shared or one value per row. The step copies the array of effects. Supply one effect per block of
    /// <c>spec.Varying</c>, in order.
    /// </remarks>
    val observeGaussianMixed:
        name: string ->
        spec: RegressionSpec ->
        beta: CoefficientExpr ->
        sd: Expr ->
        varying: GroupEffect array ->
            Step<unit>

    /// <summary>
    /// Adds the likelihood of a regression with any combination of group effects, a custom contribution to the linear
    /// predictor and a Gaussian standard deviation.
    /// </summary>
    /// <remarks>
    /// Use this for group effects together with your own contribution. Otherwise a function such as <c>observe</c> or
    /// <c>observeMixed</c> is shorter. The step copies the array of effects. The model adds any offset once.
    /// </remarks>
    /// <example>
    /// Use a binomial or Poisson specification with a single varying intercept by site. Supply one dose
    /// per row. The dose term is separate from the design, so omit it from the design columns.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    /// open Axiotypic.Statistics.Modeling
    /// open Axiotypic.DataFrames
    /// open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
    ///
    /// let dosed (spec: RegressionSpec) (dose: float array) =
    ///     bayes {
    ///         let! beta = coefficients "beta" spec.Design.Schema (normal 0. 1.)
    ///         let! slope = parameter "dose" (normal 0. 1.)
    ///         let! site = groupEffects "site" spec.Varying[0] (GaussianGroupPrior.Diagonal(halfNormal 1.))
    ///         let options =
    ///             { ObservationOptions.Default with
    ///                 AdditionalPredictor = Some(slope * dose)
    ///                 Varying = [| site |] }
    ///         do! observeWith "y" spec beta options
    ///     }
    ///
    /// let levels = CategorySet&lt;string>([| "A"; "B" |])
    /// let site = Series.Create([| "B"; "A"; "B" |], name = "site", categories = levels)
    /// let hits = Series.Create([| 3; 4; 5 |], name = "hits")
    /// let spec = Binomial(hits, 10).On(Intercept + Varying(Intercept, site))
    /// let model = dosed spec [| 1.; 2.; 3. |] |> build
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentNullException">
    /// The array of effects is null, or a Gaussian response has no standard deviation.
    /// </exception>
    /// <exception cref="T:System.ArgumentException">
    /// An option does not fit the specification or comes from another model. Counts take no standard deviation.
    /// </exception>
    /// <exception cref="T:System.InvalidOperationException">
    /// The specification requires group effects and none were supplied.
    /// </exception>
    val observeWith:
        name: string -> spec: RegressionSpec -> beta: CoefficientExpr -> options: ObservationOptions -> Step<unit>

    /// <summary>Declares a positive number of continuous prediction rows without adding observations.</summary>
    /// <remarks>
    /// For example, with <c>Normal(mu, sd)</c>, <c>PredictExpectedResponse</c> returns mu at each draw. <c>Simulate</c>
    /// adds fresh normal noise with standard deviation sd. Both use the outcome name as the lookup key, including any
    /// scope prefix. A custom distribution needs a mean for expected responses and a draw function for simulation.
    /// </remarks>
    val outcomeValues: name: string -> distribution: RealDistribution -> count: int -> Step<unit>

    /// <summary>Declares complete normal prediction rows without adding observations.</summary>
    /// <remarks>
    /// Supply the positive number of rows in <c>count</c>. Simulation preserves the correlations between measurements
    /// within a row. The result lists every column of the first row, then every column of the next row, and so on.
    /// </remarks>
    val outcomeMultivariateNormal: name: string -> distribution: MultivariateNormal -> count: int -> Step<unit>

    /// <summary>Declares binomial or beta-binomial prediction rows without adding observations.</summary>
    /// <remarks>
    /// The step copies one nonnegative trial count per row. A row with 10 trials and success probability 0.25 has
    /// expected count 2.5. A simulated count is an integer from 0 through 10. With zero trials both results are zero.
    /// </remarks>
    /// <example>
    /// Both predictions use a Beta(2, 2) prior, so each row has the same distribution with five successes
    /// expected in ten trials. The binomial rows share p within a draw. The beta-binomial rows each get
    /// a fresh p. The average absolute difference between counts should be larger for the separate draws.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    ///
    /// let model =
    ///     bayes {
    ///         let! p = parameter "p" (beta 2. 2.)
    ///         do! outcomeSuccesses "shared" (binomial p) [| 10; 10 |]
    ///         do! outcomeSuccesses "separate" (betaBinomial 2. 2.) [| 10; 10 |]
    ///     }
    ///     |> build
    ///
    /// let draws = model.SamplePrior(5000, 1UL)
    /// let counts = model.Simulate(draws, 2UL)
    /// let difference (name: string) =
    ///     let rows = counts[name]
    ///     Array.map2 (-) (rows.Draws 0) (rows.Draws 1) |> Array.map abs |> Array.average
    ///
    /// let shared = difference "shared"
    /// let separate = difference "separate"
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentException">
    /// The array is empty, a trial count is negative or the distribution does not fit the rows.
    /// </exception>
    val outcomeSuccesses: name: string -> distribution: SuccessDistribution -> trials: int array -> Step<unit>

    /// <summary>Copies the labels, reference first, for future unordered answers.</summary>
    /// <remarks>Expect one probability per label in each row and one simulated position per row.</remarks>
    /// <exception cref="T:System.ArgumentException">The labels, row count or distribution are invalid.</exception>
    val outcomeAnswers: name: string -> distribution: Categorical -> labels: string array -> count: int -> Step<unit>

    /// <summary>Copies the labels and trial totals for future rows of unordered answer counts.</summary>
    /// <remarks>Expected counts and simulated counts follow the supplied label order within each row.</remarks>
    /// <exception cref="T:System.ArgumentException">The labels, totals or distribution are invalid.</exception>
    val outcomeAnswerCounts:
        name: string -> distribution: Categorical -> labels: string array -> trials: int array -> Step<unit>

    /// <summary>Declares category counts for future rows without adding observations.</summary>
    /// <remarks>
    /// The step copies one nonnegative total per row. Predictions list the categories of the first row in shape order,
    /// then those of the next row. Each simulated row sums to its own total.
    /// </remarks>
    /// <exception cref="T:System.ArgumentException">
    /// The array is empty, a total is negative or the shapes do not fit the rows.
    /// </exception>
    val outcomeCategories: name: string -> distribution: DirichletMultinomial -> trials: int array -> Step<unit>

    /// <summary>Declares prediction rows for counts with no fixed upper limit, without adding observations.</summary>
    /// <remarks>
    /// Pass the positive number of rows in <c>count</c>. The distribution supplies each row's expected count. Each
    /// simulated count is a nonnegative integer.
    /// <para>
    /// For example, <c>outcomeCounts "next" (poisson 3.) 2</c> requests two counts with expected value 3
    /// each. For one count covering twice the exposure, use a mean of 6 and request one row.
    /// </para>
    /// </remarks>
    val outcomeCounts: name: string -> distribution: CountDistribution -> count: int -> Step<unit>

    /// <summary>
    /// Declares a regression prediction on rows encoded with the training schema, without adding evidence.
    /// </summary>
    /// <remarks>
    /// Pass trial counts for a binomial response and a residual standard deviation for a Gaussian response. Use the
    /// fitted coefficients and supply any offsets and group effects for the prediction rows. The step copies the trial
    /// counts and group effects in <c>options</c> when it is created.
    /// <para>
    /// Use <c>spec.Design.Schema.Transform</c> to apply the training centers and category coding to new rows.
    /// For a binomial model, <c>spec.PredictMean</c> gives a probability per trial. Calling
    /// <c>PredictExpectedResponse</c> on the model gives the expected number of successes per row.
    /// </para>
    /// </remarks>
    /// <example>
    /// Use the same intercept for two future rows with different trial counts. At each draw the success probability is
    /// the same, so doubling the trials doubles the expected count.
    /// <code lang="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Bayesian.FSharp
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let design = DesignMatrixBuilder(2).Intercept().Build()
    /// let spec = RegressionSpec(design, Response.Binomial([| 2; 3 |], 5), Link.Logit)
    /// let future = { OutcomeOptions.Default with Trials = [| 10; 20 |] }
    /// let model =
    ///     bayes {
    ///         let! beta = coefficients "beta" design.Schema (Normal(0., 1.))
    ///         do! observe "hits" spec beta
    ///         do! outcome "next" spec design beta future
    ///     }
    ///     |> build
    ///
    /// let fit = model.Sample(NutsOptions(42UL))
    /// let means = model.PredictExpectedResponse(fit).["next"]
    /// let firstRow = means.Draws(0)
    /// let secondRow = means.Draws(1)
    /// </code>
    /// </example>
    /// <exception cref="T:System.ArgumentException">
    /// The rows, coefficients, offsets, trials, scale or effects do not match the model or specification.
    /// </exception>
    /// <exception cref="T:System.InvalidOperationException">
    /// The specification requires group effects and none were supplied.
    /// </exception>
    /// <exception cref="T:System.ArgumentNullException">
    /// A Gaussian response lacks a standard deviation, or one of the option arrays is null.
    /// </exception>
    val outcome:
        name: string ->
        spec: RegressionSpec ->
        rows: DesignMatrix ->
        beta: CoefficientExpr ->
        options: OutcomeOptions ->
            Step<unit>
