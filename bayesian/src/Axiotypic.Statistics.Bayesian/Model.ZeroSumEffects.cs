// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Declares one effect per group, with all the effects adding up to zero.</summary>
    /// <param name="name">The name of the effects. The standard normal values that give them add <c>.z</c> to it.</param>
    /// <param name="scale">
    /// One positive number, parameter or calculation. The difference between any two effects has this standard deviation
    /// times √2, as for independent effects.
    /// </param>
    /// <param name="dimension">
    /// The groups, at least two. They give the order of the effects. Use <see cref="Dimension.ForGroups"/> to look up the
    /// effect of each row. A group without rows has an effect too, and counts in the sum.
    /// </param>
    /// <returns>The effects, in the order of the dimension.</returns>
    /// <remarks>
    /// Use these effects when the data hold every group that you want to describe, such as all the regions of a country. An
    /// intercept is then the average over exactly those groups, each with the same weight. If the groups are a sample from
    /// a wider population, or you need predictions for a new group, use
    /// <see cref="GroupEffects(string, Modeling.VaryingBlock, GaussianGroupPrior)"/>.
    /// <para>
    /// The effects have the distribution that K independent normal effects with mean zero and standard deviation s have
    /// after you subtract their average. Each effect has variance s² (1 − 1/K), and each pair has covariance −s²/K. The
    /// <c>ZeroSumNormal</c> of PyMC gives its scale the same meaning. To give each effect the standard deviation s itself,
    /// multiply the scale by √(K / (K − 1)).
    /// </para>
    /// <para>
    /// The model samples K − 1 independent standard normal values and calculates the effects from them, so the sampler never
    /// sees the constraint. No single value belongs to one group. If a calculation gives a scale that is not positive, the
    /// density rejects the position and a prior draw throws <see cref="ArithmeticException"/>.
    /// </para>
    /// </remarks>
    /// <example>
    /// Each of three regions has two readings, with a known standard deviation of 0.5.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Modeling;
    /// var region = Series.Create(["North", "South", "East", "North", "South", "East"], name: "region");
    /// var regions = GroupIndex.Create(region, ["North", "South", "East"]);
    /// var model = new Model();
    /// var average = model.Parameter("average", new Normal(0, 5));
    /// var scale = model.Parameter("scale", new HalfNormal(1));
    /// var effect = model.ZeroSumEffects("region", scale, Dimension.ForGroups(regions));
    /// model.Observe("y", new Normal(average + effect[regions], 0.5), [2.1, 3.4, 2.9, 1.8, 3.9, 3.2]);
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let region = Series.Create([| "North"; "South"; "East"; "North"; "South"; "East" |], name = "region")
    /// let regions = GroupIndex.Create(region, [| "North"; "South"; "East" |])
    /// let model = Model()
    /// let average = model.Parameter("average", Normal(0., 5.))
    /// let scale = model.Parameter("scale", HalfNormal 1.)
    /// let effect = model.ZeroSumEffects("region", scale, Dimension.ForGroups regions)
    /// let mean = average + effect[regions]
    /// model.Observe("y", Normal(mean, 0.5), [| 2.1; 3.4; 2.9; 1.8; 3.9; 3.2 |])
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The dimension is null, or the scale is a null expression.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, the dimension has fewer than two elements, or the scale has more than one value or
    /// belongs to another model.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A constant scale is not finite or not positive.</exception>
    public Expr ZeroSumEffects(string name, DistributionInput scale, Dimension dimension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var spread = scale.AsExpression(nameof(scale));
        CheckProcessParameter(spread, nameof(scale));
        ArgumentNullException.ThrowIfNull(dimension);
        if (dimension.Length < 2)
        {
            throw new ArgumentException("Effects that add up to zero need two or more groups.", nameof(dimension));
        }

        CheckAvailable(name);
        CheckAvailable(name + ".z");
        var z = Parameter(name + ".z", new Normal(0, 1), new Dimension("contrast", dimension.Length - 1));
        var unit = ZeroSum(z);
        var effects = new Expr(Operation.Multiply, unit.Length, PositiveScale(spread), unit,
            dimension: dimension.Groups is null ? null : dimension);
        return Deterministic(name, effects, dimension);
    }

    // Maps K − 1 values to K values that add up to zero. The matrix of this map is the first K − 1 columns of the Householder
    // reflection that takes the last axis to the direction −(1, …, 1). Its columns are orthonormal and each adds up to
    // zero, so independent standard normal values give the covariance I − J/K. With S the sum of the input, every value but the
    // last is xᵢ − S / (K + √K), and the last is −S / √K. This takes K steps, where the full matrix would take K².
    private static Expr ZeroSum(Expr values)
    {
        var count = values.Length + 1;
        var root = Math.Sqrt(count);
        var sum = Functions.Sum(values);
        return Functions.Concat(values - (sum / (count + root)), -sum / root);
    }

    // A negative scale would only change the signs of the effects, so nothing else would refuse it. Zero times the logarithm
    // adds nothing to a positive scale, and gives NaN for any other. An exponential is never negative.
    private static Expr PositiveScale(Expr scale) => scale.Operation is Operation.Constant or Operation.Exp
        ? scale : scale + (0 * Functions.Log(scale));
}
