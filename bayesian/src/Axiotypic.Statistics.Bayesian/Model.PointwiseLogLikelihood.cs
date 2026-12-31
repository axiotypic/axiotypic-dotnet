// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Identifies the rows and prediction question of a named observation before fitting.</summary>
    /// <remarks>
    /// Call once after Observe. Earlier compiled models retain their original observations.
    /// Draws from an earlier fit cannot acquire keys by changing the model after sampling.
    /// </remarks>
    public void IdentifyObservations(ObservationTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var index = _observations.FindIndex(row => row.Name == target.Name);
        if (index < 0)
        {
            throw new ArgumentException($"No observed likelihood named '{target.Name}'.", nameof(target));
        }

        var factor = _observations[index];
        if (factor.Target is not null)
        {
            throw new InvalidOperationException($"Observation '{target.Name}' already has a target.");
        }

        // A Gaussian process has one joint term for all its rows. Other terms each represent one row.
        ObservationTarget.CheckCount(target, factor.Terms.Process is null ? factor.Terms.Length : factor.Data.Length);
        _observations[index] = factor with { Target = target };
        _densityId = new object();
    }

    /// <summary>Evaluates one named observation factor at every posterior draw, including normalizing constants.</summary>
    /// <remarks>
    /// Each independent row gives one term, even if the row has several measurements.
    /// A Gaussian process whose curve was integrated out gives a single joint term for
    /// the entire block. For separate rows, call <see cref="PointwiseLogLikelihood.ByGroup"/>
    /// before scoring to leave out all rows of one group together.
    /// <para>
    /// To score after loading a file, compute the terms before saving and attach them
    /// with <see cref="Posterior.WithLogLikelihoods"/>. Retrieve them from the loaded
    /// draws with <see cref="Posterior.LogLikelihood"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The draws were loaded from a file.</exception>
    /// <exception cref="ArgumentException">The response is unknown or the draws do not match this model.</exception>
    /// <exception cref="ArithmeticException">A log likelihood term is not finite.</exception>
    public PointwiseLogLikelihood LogLikelihood(Posterior source, string name,
        CancellationToken cancellationToken = default) => Compile().LogLikelihood(source, name, cancellationToken);

    /// <summary>Evaluates the answers of each group together, averaged over the effect that a new group could have.</summary>
    /// <param name="source">The posterior draws from this model.</param>
    /// <param name="name">The name of the observations.</param>
    /// <param name="averageOver">
    /// The effect with one value for each group. Name the parameter, or a calculation that multiplies it by a standard
    /// deviation.
    /// </param>
    /// <param name="cancellationToken">Cancels the call between two draws.</param>
    /// <returns>One term for each group with rows, in the order of their first rows.</returns>
    /// <remarks>
    /// <para>
    /// Use this to score how well a model predicts all the answers of a person, school or other group that it has not
    /// seen. Nobody knows the effect of a new group. So at each draw this multiplies the likelihoods of the group's rows
    /// at one value of the effect, and averages the products over the normal prior of the effect. The result keeps the
    /// constants, so <see cref="PointwiseLogLikelihood.Loo"/> and model comparison can use it.
    /// </para>
    /// <para>
    /// <see cref="PointwiseLogLikelihood.ByGroup"/> uses the effect that was fitted to the same rows. If a group has many
    /// rows, its score is then often unreliable.
    /// </para>
    /// <para>
    /// The calculation adds up points at equal steps around the peak of each group. It halves the steps until that
    /// changes the logarithm by no more than 1e-6 and a shifted set of points agrees, so there is no number of points to
    /// choose.
    /// </para>
    /// <para>
    /// A mixture can have a narrow peak on the side of a wide one. If you add up its parts with
    /// <see cref="Functions.LogAddExp"/> or <see cref="Functions.LogSumExp"/>, this checks each part. It then uses steps
    /// that fit the narrow peak, or throws an exception if that takes too many of them.
    /// </para>
    /// <para>
    /// Otherwise it looks for one peak, and gives no error if it misses another. That can happen if the likelihood of a
    /// group has peaks with almost nothing between them, or if you calculate a mixture in another way.
    /// </para>
    /// <para>
    /// To average over two effects, such as a level and a slope, or to use several threads, call
    /// <see cref="LogLikelihood(Posterior, string, IReadOnlyList{string}, int, CancellationToken)"/>.
    /// </para>
    /// </remarks>
    /// <example>
    /// Each of six participants has two visits. Score a new participant.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    ///
    /// double[] y = [-0.8, -0.4, 0.1, 0.5, -0.6, 0.2, 0.9, 0.3, -0.1, 0.3, 0.5, -0.3];
    /// int[] person = [0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5];
    /// var model = new Model();
    /// var mean = model.Parameter("mean", new Normal(0, 1));
    /// var effect = model.Parameter("effect", new Normal(0, 0.6), new Dimension("person", 6));
    /// model.Observe("y", new Normal(mean + effect[person], 1), y);
    /// var fit = model.Sample(new NutsOptions(3513));
    /// var score = model.LogLikelihood(fit, "y", averageOver: "effect").Loo();
    /// System.Console.WriteLine(score.Pointwise.Count); // 6
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    ///
    /// let y = [| -0.8; -0.4; 0.1; 0.5; -0.6; 0.2; 0.9; 0.3; -0.1; 0.3; 0.5; -0.3 |]
    /// let person = [| 0; 0; 1; 1; 2; 2; 3; 3; 4; 4; 5; 5 |]
    /// let model = Model()
    /// let mean = model.Parameter("mean", Normal(0., 1.))
    /// let effect = model.Parameter("effect", Normal(0., 0.6), Dimension("person", 6))
    /// let center = mean + effect[ReadOnlySpan person]
    /// model.Observe("y", Normal(center, 1.), ReadOnlySpan y)
    /// let fit = model.Sample(NutsOptions 3513UL)
    /// let score = model.LogLikelihood(fit, "y", averageOver = "effect").Loo()
    /// printfn "%d" score.Pointwise.Count  // 6
    /// </code>
    /// </example>
    /// <exception cref="ArgumentException">
    /// The response or the effect is unknown, or the draws do not match this model. The effect does not have a normal
    /// prior and exactly one value for each row. Or something else depends on the groups: another effect with separate
    /// values for them, or another response, prior or factor that uses this effect.
    /// </exception>
    /// <exception cref="InvalidOperationException">The draws were loaded from a file.</exception>
    /// <exception cref="ArithmeticException">
    /// The average did not settle for a group. Its likelihood can have a jump, several separate peaks, or a narrow peak on
    /// top of a much wider one or on its side.
    /// </exception>
    /// <exception cref="OperationCanceledException">The caller canceled the call.</exception>
#pragma warning disable RS0026 // The type of the third argument separates the overloads. A bare `default` is a token, as before.
    public PointwiseLogLikelihood LogLikelihood(Posterior source, string name, string averageOver,
        CancellationToken cancellationToken = default) => Compile().LogLikelihood(source, name, averageOver, cancellationToken);

    /// <summary>
    /// Evaluates the answers of each group together, averaged over one or two effects that a new group could have.
    /// </summary>
    /// <param name="source">The posterior draws from this model.</param>
    /// <param name="name">The name of the observations.</param>
    /// <param name="averageOver">
    /// The names of one or two effects, in any order. Each has one value for each group, such as the level and the slope of
    /// a person. Name the parameters, or calculations such as those of
    /// <see cref="GroupEffects(string, Modeling.VaryingBlock, GaussianGroupPrior)"/>.
    /// </param>
    /// <param name="workers">
    /// The most threads that calculate at the same time. Each one works on another draw. The result does not depend on this
    /// number.
    /// </param>
    /// <param name="cancellationToken">Cancels the call. With two effects, it can also stop within a draw.</param>
    /// <returns>
    /// One term for each group with rows, in the order of their first rows. The unit of a term is the position of the group
    /// in the effect that the model declares first, whatever the order of the names.
    /// </returns>
    /// <remarks>
    /// <para>
    /// At each draw this multiplies the likelihoods of the group's rows at one value of each effect. It then averages the
    /// products over the joint normal prior of the effects. The two effects can be independent or correlated. For one
    /// effect, the result is the same as that of
    /// <see cref="LogLikelihood(Posterior, string, string, CancellationToken)"/>, which explains when to use this score.
    /// </para>
    /// <para>
    /// For two effects, the calculation adds up points on a lattice around the peak of each group. It puts more points
    /// between them until the sum over half of the points gives the same logarithm within 1e-6, for each of three ways to
    /// choose that half. A shifted lattice must agree, and what lies outside must be too small to matter. A smooth
    /// likelihood often needs about a thousand points for each group and draw. A likelihood with corners, such as Laplace
    /// noise, can need more than the limit of 65,536, and the call then throws an exception.
    /// </para>
    /// <para>
    /// A mixture can have a narrow peak on top of a wide one or on its side. If you add up its parts with
    /// <see cref="Functions.LogAddExp"/> or <see cref="Functions.LogSumExp"/>, this checks each part, and pairs of parts
    /// of two rows. A part that the lattice does not fit then gets a lattice of its own. A narrow part with long tails, such
    /// as a Student t distribution with three degrees of freedom, often needs too many points, and the call then throws an
    /// exception. So does a narrow part of a mixture that has other mixtures in it, if that makes more than 256 parts.
    /// </para>
    /// <para>
    /// Otherwise it looks for one peak, and gives no error if it misses another. That can happen if the likelihood of a
    /// group has peaks with almost nothing between them, if a peak needs other parts of a mixture for three or more rows,
    /// if a narrow part is exactly zero at every point of the lattice, or if you calculate a mixture in another way.
    /// </para>
    /// </remarks>
    /// <example>
    /// Three people have three measurements each, and each person has a level and a slope. Score a new person.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    ///
    /// double[] y = [-0.9, -0.2, 0.3, 0.4, 0.5, 0.9, -0.1, 0.8, 1.9];
    /// double[] time = [-1, 0, 1, -1, 0, 1, -1, 0, 1];
    /// int[] person = [0, 0, 0, 1, 1, 1, 2, 2, 2];
    /// var model = new Model();
    /// var mean = model.Parameter("mean", new Normal(0, 1));
    /// var trend = model.Parameter("trend", new Normal(0, 1));
    /// var level = model.Parameter("level", new Normal(0, 0.6), new Dimension("person", 3));
    /// var slope = model.Parameter("slope", new Normal(0, 0.4), new Dimension("person", 3));
    /// model.Observe("y", new Normal(mean + trend * time + level[person] + time * slope[person], 0.5), y);
    /// var fit = model.Sample(new NutsOptions(3513));
    /// var score = model.LogLikelihood(fit, "y", averageOver: ["level", "slope"], workers: 4).Loo();
    /// System.Console.WriteLine(score.Pointwise.Count); // 3
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    ///
    /// let y = [| -0.9; -0.2; 0.3; 0.4; 0.5; 0.9; -0.1; 0.8; 1.9 |]
    /// let time = [| -1.; 0.; 1.; -1.; 0.; 1.; -1.; 0.; 1. |]
    /// let person = [| 0; 0; 0; 1; 1; 1; 2; 2; 2 |]
    /// let model = Model()
    /// let mean = model.Parameter("mean", Normal(0., 1.))
    /// let trend = model.Parameter("trend", Normal(0., 1.))
    /// let level = model.Parameter("level", Normal(0., 0.6), Dimension("person", 3))
    /// let slope = model.Parameter("slope", Normal(0., 0.4), Dimension("person", 3))
    /// let center = mean + trend * time + level[ReadOnlySpan person] + time * slope[ReadOnlySpan person]
    /// model.Observe("y", Normal(center, 0.5), ReadOnlySpan y)
    /// let fit = model.Sample(NutsOptions 3513UL)
    /// let score = model.LogLikelihood(fit, "y", averageOver = [| "level"; "slope" |], workers = 4).Loo()
    /// printfn "%d" score.Pointwise.Count  // 3
    /// </code>
    /// </example>
    /// <exception cref="ArgumentException">
    /// The response or an effect is unknown, or the draws do not match this model. There are no effects or more than two, or
    /// a name is repeated. An effect does not have a normal prior and exactly one value for each row, or the two effects have different groups. Or
    /// something else depends on the groups: another effect with separate values for them, or another response, prior or
    /// factor that uses these effects.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="workers"/> is not positive.</exception>
    /// <exception cref="InvalidOperationException">The draws were loaded from a file.</exception>
    /// <exception cref="ArithmeticException">
    /// The average did not settle for a group. Its likelihood can have a jump, several separate peaks, or a narrow peak on
    /// top of a much wider one or on its side. The message names the first such draw.
    /// </exception>
    /// <exception cref="OperationCanceledException">The caller canceled the call.</exception>
    public PointwiseLogLikelihood LogLikelihood(Posterior source, string name, IReadOnlyList<string> averageOver,
        int workers = 1, CancellationToken cancellationToken = default) =>
        Compile().LogLikelihood(source, name, averageOver, workers, cancellationToken);
#pragma warning restore RS0026
}
