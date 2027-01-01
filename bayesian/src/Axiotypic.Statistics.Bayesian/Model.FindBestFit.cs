// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Finds the parameter values that make the observations most probable, with a standard error for each.</summary>
    /// <remarks>
    /// These are the maximum likelihood estimates. The method searches from several starting points for the highest
    /// log likelihood of the observations. A prior sets the range of its parameter and supplies the starting points. It has no
    /// other effect. To let the priors count, use <see cref="Sample(NutsOptions, IReadOnlyList{double[]}, CancellationToken)"/>.
    /// <para>
    /// The method checks that the log likelihood falls in every direction from the best point, so it does not report estimates
    /// that the data leave open. It cannot tell whether every search missed a higher peak. Neither can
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
    /// start a probability at 0.5 by supplying its log odds, zero. A search from a point where the log likelihood is not finite
    /// finds nothing.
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
    /// var fit = model.FindBestFit(new BestFitOptions(Seed: 1)).GetFitOrThrow();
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
    /// match model.FindBestFit(BestFitOptions 1UL).Value with
    /// | :? BestFit as fit ->
    ///     let rate = fit["rate"]
    ///     printfn $"{rate.Value:F3} ± {rate.StandardError.Value:F3}" // 0.110 ± 0.016
    /// | :? FlatLikelihood -> printfn "The data do not settle every parameter."
    /// | :? SeveralBestFits -> printfn "Different estimates fit equally well."
    /// | _ -> printfn "No search ended at a clear best fit."
    /// </code>
    /// </example>
    public BestFitResult FindBestFit(BestFitOptions options, IReadOnlyList<double[]>? initialPositions = null,
        CancellationToken cancellationToken = default) => Compile().FindBestFit(options, initialPositions, cancellationToken);
}
