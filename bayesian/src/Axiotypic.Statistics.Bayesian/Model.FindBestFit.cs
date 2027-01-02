// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <inheritdoc cref="FitMaximumLikelihood(BestFitOptions, IReadOnlyList{double[]}, CancellationToken)"/>
    [Obsolete("Use FitMaximumLikelihood with the same arguments. Priors supply support and starting points only.")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public BestFitResult FindBestFit(BestFitOptions options, IReadOnlyList<double[]>? initialPositions = null,
        CancellationToken cancellationToken = default) => FitMaximumLikelihood(options, initialPositions, cancellationToken);

    /// <summary>Finds maximum likelihood estimates, with a standard error for each.</summary>
    /// <remarks>
    /// These are the maximum likelihood estimates. The method searches from several starting points for the highest
    /// log likelihood of the observations. A prior sets the range of its parameter and supplies the starting points. It has no
    /// other effect. To let the priors count, use <see cref="Sample(NutsOptions, IReadOnlyList{double[]}, CancellationToken)"/>.
    /// The result is not the peak of the posterior. The guide shows
    /// <see href="https://github.com/axiotypic/axiotypic-dotnet/blob/main/bayesian/Custom-models.md#find-the-peak-of-the-posterior">how
    /// to find that peak</see> and why it differs.
    /// <para>
    /// The method checks that the log likelihood falls in every direction from the best point. This finds almost every case
    /// where the data leave an estimate open. The design notes describe
    /// <see href="https://github.com/axiotypic/axiotypic-dotnet/blob/main/docs/bayesian-best-fit.md#a-false-best-fit-on-a-curved-ridge">a
    /// rare case that it can miss</see>. It cannot tell whether every search missed a higher peak. Neither can
    /// <see cref="BestFit.SearchesThatAgree"/>. For a model that you do not know well, repeat the call with other seeds and
    /// more searches.
    /// </para>
    /// <para>
    /// A spread between groups has no best value here, because the effects of the groups can make up for any spread. For that,
    /// sample the model or use a mixed-effects regression.
    /// </para>
    /// </remarks>
    /// <param name="options">The seed and the number of searches.</param>
    /// <param name="initialPositions">
    /// One starting point per search, in unconstrained coordinate order, or null to draw them from the priors. For example,
    /// start a probability at 0.5 by supplying its log odds, zero. To give the probability itself, use
    /// <see cref="FitMaximumLikelihood(BestFitOptions, ReadOnlySpan{IReadOnlyDictionary{string, double[]}}, CancellationToken)"/>.
    /// A search from a point where the log likelihood is not finite finds nothing.
    /// </param>
    /// <param name="cancellationToken">Cancels the searches.</param>
    /// <returns>The best fit, or the reason why the data give none.</returns>
    /// <exception cref="ArgumentNullException">The options are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of searches is not positive.</exception>
    /// <exception cref="ArgumentException">The starting points do not match the searches or the parameters.</exception>
    /// <exception cref="InvalidOperationException">
    /// The model cannot compile, has no observations or uses <see cref="AddLogDensity"/>. Without starting points, the same
    /// applies if a parameter has no prior or its prior has no function that draws values.
    /// </exception>
    /// <exception cref="OperationCanceledException">The caller canceled the searches.</exception>
    /// <example>
    /// Out of 60 people, fewer recall a fact on each later day. These counts are invented. The model gives the share who recall
    /// it at first and the rate at which that share falls.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Modeling;
    /// using static Axiotypic.Statistics.Bayesian.Functions;
    ///
    /// double[] days = [0, 1, 3, 7, 14];
    /// var model = new Model();
    /// var start = model.Parameter("start", new Uniform(0, 1));
    /// var rate = model.Parameter("rate", new Exponential(1));
    /// model.Observe("recalled", new Binomial(start * Exp(-rate * days)), Response.Binomial([51, 44, 35, 22, 12], 60));
    ///
    /// var fit = model.FitMaximumLikelihood(new BestFitOptions(Seed: 1)).GetFitOrThrow();
    /// System.Console.WriteLine($"{fit["rate"].Value:F3} ± {fit["rate"].StandardError:F3}"); // 0.110 ± 0.016
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Modeling
    /// open type Axiotypic.Statistics.Bayesian.Functions
    ///
    /// let days = [| 0.; 1.; 3.; 7.; 14. |]
    /// let model = Model()
    /// let start = model.Parameter("start", Uniform(0., 1.))
    /// let rate = model.Parameter("rate", Exponential 1.)
    /// let share = start * Exp(-rate * days)
    /// model.Observe("recalled", Binomial share, Response.Binomial([| 51; 44; 35; 22; 12 |], 60))
    ///
    /// match model.FitMaximumLikelihood(BestFitOptions 1UL).Value with
    /// | :? BestFit as fit ->
    ///     let rate = fit["rate"]
    ///     printfn $"{rate.Value:F3} ± {rate.StandardError.Value:F3}" // 0.110 ± 0.016
    /// | :? FlatLikelihood -> printfn "The data do not settle every parameter."
    /// | :? SeveralBestFits -> printfn "Different estimates fit equally well."
    /// | _ -> printfn "No search ended at a clear best fit."
    /// </code>
    /// </example>
#pragma warning disable RS0026 // Only this overload accepts options alone. Its priority preserves positional null and [] calls.
    public BestFitResult FitMaximumLikelihood(BestFitOptions options, IReadOnlyList<double[]>? initialPositions = null,
        CancellationToken cancellationToken = default) => Compile().FitMaximumLikelihood(options, initialPositions, cancellationToken);
#pragma warning restore RS0026

    /// <summary>Finds maximum likelihood estimates starting at values on the scales of the model.</summary>
    /// <remarks>
    /// Name only the parameters that need a start. Each search draws the others from their priors. A prior that depends on a
    /// named parameter uses the value that you gave. Name every parameter that has no prior.
    /// <para>
    /// The result means the same as that of
    /// <see cref="FitMaximumLikelihood(BestFitOptions, IReadOnlyList{double[]}, CancellationToken)"/>. Searches that start close together
    /// are less able to find another peak, so their agreement says less. Give each search its own values if you can.
    /// </para>
    /// </remarks>
    /// <param name="options">The seed and the number of searches.</param>
    /// <param name="startingValues">
    /// One set of values for all searches, or one set per search. Each set maps the name of a parameter to its values, as they
    /// would appear in the draws: one value for a single number, one per element for a vector, and one per column for
    /// coefficients. Proportions need shares above 0 that add up to 1, one group after another.
    /// </param>
    /// <param name="cancellationToken">Cancels the searches.</param>
    /// <returns>The best fit, or the reason why the data give none.</returns>
    /// <exception cref="ArgumentNullException">The options are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number of searches is not positive.</exception>
    /// <exception cref="ArgumentException">
    /// The number of sets does not match the searches, or a set has an unknown name, a wrong number of values or a value outside
    /// the range of its parameter. The same applies if one set names every parameter and there are several searches, because they
    /// would all be the same.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The model cannot compile, has no observations or uses <see cref="AddLogDensity"/>. The same applies if a parameter without
    /// a value has no prior or its prior has no function that draws values.
    /// </exception>
    /// <exception cref="OperationCanceledException">The caller canceled the searches.</exception>
    /// <example>
    /// Out of 60 people, fewer recall a fact on each later day. These counts are invented. The rate has no prior, so the searches
    /// need a start for it.
    /// <code language="csharp">
    /// using System.Collections.Generic;
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Modeling;
    /// using static Axiotypic.Statistics.Bayesian.Functions;
    ///
    /// double[] days = [0, 1, 3, 7, 14];
    /// var model = new Model();
    /// var start = model.Parameter("start", new Uniform(0, 1));
    /// var rate = model.FreeParameter("rate");
    /// model.Observe("recalled", new Binomial(start * Exp(-rate * days)), Response.Binomial([51, 44, 35, 22, 12], 60));
    ///
    /// var first = new Dictionary&lt;string, double[]&gt; { ["rate"] = [0.1] };
    /// var fit = model.FitMaximumLikelihood(new BestFitOptions(Seed: 1), [first]).GetFitOrThrow();
    /// System.Console.WriteLine($"{fit["rate"].Value:F3} ± {fit["rate"].StandardError:F3}"); // 0.110 ± 0.016
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Modeling
    /// open type Axiotypic.Statistics.Bayesian.Functions
    ///
    /// let days = [| 0.; 1.; 3.; 7.; 14. |]
    /// let model = Model()
    /// let start = model.Parameter("start", Uniform(0., 1.))
    /// let rate = model.FreeParameter "rate"
    /// let share = start * Exp(-rate * days)
    /// model.Observe("recalled", Binomial share, Response.Binomial([| 51; 44; 35; 22; 12 |], 60))
    ///
    /// let first = readOnlyDict [ "rate", [| 0.1 |] ]
    /// let fit = model.FitMaximumLikelihood(BestFitOptions 1UL, [| first |]).GetFitOrThrow()
    /// let estimate = fit["rate"]
    /// printfn $"{estimate.Value:F3} ± {estimate.StandardError.Value:F3}" // 0.110 ± 0.016
    /// </code>
    /// </example>
#pragma warning disable RS0026 // The required starting values separate the overloads. No call without them can select this one.
    [OverloadResolutionPriority(-1)] // A null or an empty list by position keeps the meaning that it had before.
    public BestFitResult FitMaximumLikelihood(BestFitOptions options, ReadOnlySpan<IReadOnlyDictionary<string, double[]>> startingValues,
        CancellationToken cancellationToken = default)
#pragma warning restore RS0026
        => Compile().FitMaximumLikelihood(options, startingValues, cancellationToken);
}
