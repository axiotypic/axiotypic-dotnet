// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    // Terms of the density that are zero, or NaN if a scale is not positive.
    private readonly List<Expr> _scaleChecks = [];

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
    /// <see cref="GroupEffects(string, Modeling.VaryingBlock, GaussianGroupPrior)"/>. For the way in which two groupings act
    /// together, add a <see cref="ZeroSumTable(string, DistributionInput, Dimension, Dimension)"/>.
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
    /// <para>
    /// With many rows per group and an estimated scale, these values can be slow to sample. Then use
    /// <see cref="ZeroSumEffects(string, DistributionInput, Dimension, ZeroSumCoordinates)"/> to sample values on the scale of
    /// the effects.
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
    public Expr ZeroSumEffects(string name, DistributionInput scale, Dimension dimension) =>
        ZeroSumEffects(name, scale, dimension, ZeroSumCoordinates.StandardNormal);

    /// <summary>Declares one effect per group, with all the effects adding up to zero, and chooses what the sampler moves.</summary>
    /// <param name="name">
    /// The name of the effects. The sampled values add <c>.z</c> to it for <see cref="ZeroSumCoordinates.StandardNormal"/>
    /// and <c>.contrast</c> for <see cref="ZeroSumCoordinates.EffectScale"/>.
    /// </param>
    /// <param name="scale">
    /// One positive number, parameter or calculation. The difference between any two effects has this standard deviation
    /// times √2, as for independent effects.
    /// </param>
    /// <param name="dimension">
    /// The groups, at least two. They give the order of the effects. A group without rows has an effect too, and counts in
    /// the sum.
    /// </param>
    /// <param name="coordinates">The values that the sampler moves.</param>
    /// <returns>The effects, in the order of the dimension. They have the same distribution in either form.</returns>
    /// <remarks>
    /// Both forms describe the same model, and <see cref="ZeroSumEffects(string, DistributionInput, Dimension)"/> describes
    /// its effects and its scale s. For K groups, <see cref="ZeroSumCoordinates.StandardNormal"/> samples K − 1 values from
    /// a standard normal distribution and multiplies them by s. <see cref="ZeroSumCoordinates.EffectScale"/> samples them
    /// from a normal distribution with mean zero and standard deviation s. Both then calculate the K effects in the same
    /// way.
    /// <para>
    /// With many rows per group, the data fix the effects closely, but not how each splits into s and a standard normal
    /// value. The sampler then moves faster along values on the scale of the effects. With few rows per group, s decides
    /// how far those values can spread, and the standard normal values are easier to sample. Keep them if the scale is a
    /// number. Keep them too if there are few groups and only some have many rows, and make the run longer if its checks
    /// fail.
    /// </para>
    /// <para>
    /// A saved posterior needs a model in the form of its fit. The model refuses draws from the other form.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">The dimension is null, or the scale is a null expression.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, the dimension has fewer than two elements, or the scale has more than one value or
    /// belongs to another model.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A constant scale is not finite or not positive, or the coordinates are not one of the defined values.
    /// </exception>
    public Expr ZeroSumEffects(string name, DistributionInput scale, Dimension dimension, ZeroSumCoordinates coordinates)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var spread = scale.AsExpression(nameof(scale));
        CheckProcessParameter(spread, nameof(scale));
        ArgumentNullException.ThrowIfNull(dimension);
        if (dimension.Length < 2)
        {
            throw new ArgumentException("Effects that add up to zero need two or more groups.", nameof(dimension));
        }

        CheckCoordinates(coordinates);
        return DeclareZeroSum(name, spread, coordinates, dimension.Length - 1, ZeroSum, dimension);
    }

    private static void CheckCoordinates(ZeroSumCoordinates coordinates)
    {
        if (!Enum.IsDefined(coordinates))
        {
            throw new ArgumentOutOfRangeException(nameof(coordinates), coordinates, "Choose one of the defined coordinates.");
        }
    }

    // The matrix of the map must have orthonormal columns that span the space of the effects. The scale then has the meaning
    // that the documentation gives it.
    private Expr DeclareZeroSum(string name, Expr scale, ZeroSumCoordinates coordinates, int count, Func<Expr, Expr> map,
        Dimension dimension)
    {
        var standard = coordinates == ZeroSumCoordinates.StandardNormal;
        var sampled = name + (standard ? ".z" : ".contrast");
        CheckAvailable(name);
        CheckAvailable(sampled);
        Expr? check = null;
        if (scale.Operation != Operation.Constant)
        {
            // The density needs the check too, because it does not read effects that only a prediction uses.
            check = ZeroIfPositive(scale);
            AddPrior(check);
            _scaleChecks.Add(check);

            // Functions.Log can find the logarithm of a scale before it rounds. It cannot see through this sum, so a prior
            // takes the logarithm of the same value that it divides by.
            scale += check;
        }

        var unit = standard ? new Normal(0, 1) : new Normal(0, scale);
        var contrasts = map(Parameter(sampled, unit, new Dimension("contrast", count)));

        // The effects carry the check in both forms, because a best fit leaves the priors out.
        var effects = new Expr(standard ? Operation.Multiply : Operation.Add, dimension.Length,
            standard ? scale : check ?? 0, contrasts, dimension: dimension.Groups is null ? null : dimension);
        var values = Deterministic(name, effects, dimension);
        _outputs[^1] = _outputs[^1] with { IsZeroSum = true };
        return values;
    }

    // A check reads the parameters of a scale but adds nothing to the density. If nothing else reads a parameter without a
    // prior, the density is flat along it.
    private void CheckContributions(Expr target)
    {
        if (_scaleChecks.Count == 0 || !_priors.Contains(default))
        {
            return;
        }

        var read = CompiledModel.Order([target], _scaleChecks)
            .Where(node => node.Operation == Operation.Parameter).Select(node => node.Offset).ToHashSet();
        for (var i = 0; i < _parameters.Count; i++)
        {
            if (_priors[i] == default && !read.Contains(_parameters[i].Offset))
            {
                throw CompiledModel.UnusedParameter();
            }
        }
    }

    // Maps K − 1 values to K values that add up to zero. The matrix of this map is the first K − 1 columns of the Householder
    // reflection that takes the last axis to the direction −(1, …, 1). Its columns are orthonormal and each adds up to
    // zero, so independent normal values with variance s² give the covariance s² (I − J/K). With S the sum of the input,
    // every value but the last is xᵢ − S / (K + √K), and the last is −S / √K. This takes K steps, where the full matrix
    // would take K².
    private static Expr ZeroSum(Expr values)
    {
        var count = values.Length + 1;
        var root = Math.Sqrt(count);
        var sum = Functions.Sum(values);
        return Functions.Concat(values - (sum / (count + root)), -sum / root);
    }

    // A negative scale would only change the signs of the effects, so nothing else would refuse it. Zero times the logarithm
    // is zero for a positive value and NaN for any other. Functions.Log would not do, because it can find a finite
    // logarithm for a value that rounds to zero.
    private static Expr ZeroIfPositive(Expr value) => 0 * Expr.Unary(Operation.Log, value);
}
