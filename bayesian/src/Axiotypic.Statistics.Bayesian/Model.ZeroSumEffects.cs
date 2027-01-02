// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    // Terms that are zero, or NaN if a scale is not positive or a location is not finite.
    private readonly List<Expr> _inputChecks = [];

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
        var spread = CheckScale(name, scale);
        CheckSide(dimension, "groups", nameof(dimension));
        CheckCoordinates(coordinates);
        return DeclareZeroSum(name, spread, coordinates, dimension.Length - 1, values => ZeroSum(values, 1), dimension);
    }

    /// <summary>Declares one effect for each cell of a table. Every row and every column of the table adds up to zero.</summary>
    /// <param name="name">The name of the effects. The standard normal values that give them add <c>.z</c> to it.</param>
    /// <param name="scale">
    /// One positive number, parameter or calculation. It is the standard deviation that independent effects have before you
    /// subtract the averages of the rows and the columns.
    /// </param>
    /// <param name="rows">The rows of the table, at least two, such as years.</param>
    /// <param name="columns">The columns of the table, at least two, such as age groups.</param>
    /// <returns>
    /// The effects. Look up the cell of each row of the data with both groupings, as in <c>table[years, ages]</c>.
    /// </returns>
    /// <remarks>
    /// Use a table to let the difference between the columns vary by row, where the data hold every row and every column
    /// that you want to describe. The table holds only what its row and its column do not explain together. Give the rows
    /// and the columns effects of their own with
    /// <see cref="ZeroSumEffects(string, DistributionInput, Dimension)"/>. Without them the model assumes that all rows have
    /// the same average and that all columns do.
    /// <para>
    /// The effects have the distribution that independent normal effects with mean zero and standard deviation s have after
    /// you subtract the average of each row and of each column, and add back the average of the table. With R rows and C
    /// columns each effect has variance s² (1 − 1/R)(1 − 1/C). Take the difference between two columns in one row, and
    /// subtract the same difference in another row. The result has standard deviation 2s, as for independent effects. The
    /// <c>ZeroSumNormal</c> of PyMC gives its scale the same meaning if <c>n_zerosum_axes</c> is 2. To give each effect the
    /// standard deviation s itself, multiply the scale by √(R / (R − 1) × C / (C − 1)).
    /// </para>
    /// <para>
    /// The model samples (R − 1)(C − 1) independent standard normal values and calculates the effects from them. No single
    /// value belongs to one cell. The names of the effects join the row and the column, as in <c>year:age[2025, 18-39]</c>. If a
    /// calculation gives a scale that is not positive, the density rejects the position and a prior draw throws
    /// <see cref="ArithmeticException"/>.
    /// </para>
    /// <para>
    /// With many rows of data per cell and an estimated scale, these values can be slow to sample. Then use
    /// <see cref="ZeroSumTable(string, DistributionInput, Dimension, Dimension, ZeroSumCoordinates)"/> to sample values on
    /// the scale of the effects.
    /// </para>
    /// <para>
    /// A saved file holds the groups of the rows and of the columns, and a model that reads it must have the same ones. You
    /// cannot save the draws if the keys of a grouping have a type with no saved form, such as a type of your own.
    /// </para>
    /// <para>
    /// The rows and the columns cannot be the cells of another table, or the proportions of
    /// <see cref="ProportionsBy"/>, if group keys name them. A file could hold the names of those cells but not their keys.
    /// To use only the names, create a <see cref="Dimension"/> from them.
    /// </para>
    /// </remarks>
    /// <example>
    /// A survey asked three age groups the same question in two years. Each cell has one average answer, with a known
    /// standard deviation of 0.2.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Modeling;
    /// var year = Series.Create([2024, 2024, 2024, 2025, 2025, 2025], name: "year");
    /// var years = GroupIndex.Create(year, [2024, 2025]);
    /// var age = Series.Create(["18-39", "40-64", "65+", "18-39", "40-64", "65+"], name: "age");
    /// var ages = GroupIndex.Create(age, ["18-39", "40-64", "65+"]);
    /// var model = new Model();
    /// var average = model.Parameter("average", new Normal(0, 5));
    /// var yearEffect = model.ZeroSumEffects("year", 1, Dimension.ForGroups(years));
    /// var ageEffect = model.ZeroSumEffects("age", 1, Dimension.ForGroups(ages));
    /// var table = model.ZeroSumTable("year:age", 0.5, Dimension.ForGroups(years), Dimension.ForGroups(ages));
    /// var mean = average + yearEffect[years] + ageEffect[ages] + table[years, ages];
    /// model.Observe("y", new Normal(mean, 0.2), [3.1, 3.4, 4.0, 2.7, 3.3, 4.4]);
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let year = Series.Create([| 2024; 2024; 2024; 2025; 2025; 2025 |], name = "year")
    /// let years = GroupIndex.Create(year, [| 2024; 2025 |])
    /// let age = Series.Create([| "18-39"; "40-64"; "65+"; "18-39"; "40-64"; "65+" |], name = "age")
    /// let ages = GroupIndex.Create(age, [| "18-39"; "40-64"; "65+" |])
    /// let model = Model()
    /// let average = model.Parameter("average", Normal(0., 5.))
    /// let yearEffect = model.ZeroSumEffects("year", 1., Dimension.ForGroups years)
    /// let ageEffect = model.ZeroSumEffects("age", 1., Dimension.ForGroups ages)
    /// let table = model.ZeroSumTable("year:age", 0.5, Dimension.ForGroups years, Dimension.ForGroups ages)
    /// let mean = average + yearEffect[years] + ageEffect[ages] + table[years, ages]
    /// model.Observe("y", Normal(mean, 0.2), [| 3.1; 3.4; 4.0; 2.7; 3.3; 4.4 |])
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">A dimension is null, or the scale is a null expression.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, a dimension has fewer than two elements or has two group keys with the same text, a
    /// dimension has cells that group keys name, or the scale has more than one value or belongs to another model.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A constant scale is not finite or not positive.</exception>
    public ZeroSumEffectTable ZeroSumTable(string name, DistributionInput scale, Dimension rows, Dimension columns) =>
        ZeroSumTable(name, scale, rows, columns, ZeroSumCoordinates.StandardNormal);

    /// <summary>
    /// Declares one effect for each cell of a table whose rows and columns add up to zero, and chooses what the sampler
    /// moves.
    /// </summary>
    /// <param name="name">
    /// The name of the effects. The sampled values add <c>.z</c> to it for <see cref="ZeroSumCoordinates.StandardNormal"/>
    /// and <c>.contrast</c> for <see cref="ZeroSumCoordinates.EffectScale"/>.
    /// </param>
    /// <param name="scale">
    /// One positive number, parameter or calculation. It is the standard deviation that independent effects have before you
    /// subtract the averages of the rows and the columns.
    /// </param>
    /// <param name="rows">The rows of the table, at least two, such as years.</param>
    /// <param name="columns">The columns of the table, at least two, such as age groups.</param>
    /// <param name="coordinates">The values that the sampler moves.</param>
    /// <returns>The effects, as a table. They have the same distribution in either form.</returns>
    /// <remarks>
    /// Both forms describe the same model, and <see cref="ZeroSumTable(string, DistributionInput, Dimension, Dimension)"/>
    /// describes its effects and its scale s. For R rows and C columns, <see cref="ZeroSumCoordinates.StandardNormal"/>
    /// samples (R − 1)(C − 1) values from a standard normal distribution and multiplies them by s.
    /// <see cref="ZeroSumCoordinates.EffectScale"/> samples them from a normal distribution with mean zero and standard
    /// deviation s. Both then calculate the effects in the same way.
    /// <para>
    /// The choice depends on the number of rows of data in each cell, as it depends on those in each group for
    /// <see cref="ZeroSumEffects(string, DistributionInput, Dimension, ZeroSumCoordinates)"/>. A row or a column of the table
    /// has more data than one of its cells, so the effects of the two groupings can need another form than the table.
    /// </para>
    /// <para>
    /// A saved posterior needs a model in the form of its fit. The model refuses draws from the other form.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">A dimension is null, or the scale is a null expression.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, a dimension has fewer than two elements or has two group keys with the same text, a
    /// dimension has cells that group keys name, or the scale has more than one value or belongs to another model.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A constant scale is not finite or not positive, or the coordinates are not one of the defined values.
    /// </exception>
    public ZeroSumEffectTable ZeroSumTable(string name, DistributionInput scale, Dimension rows, Dimension columns,
        ZeroSumCoordinates coordinates)
    {
        var spread = CheckScale(name, scale);
        CheckSide(rows, "rows", nameof(rows));
        CheckSide(columns, "columns", nameof(columns));

        // The names of the cells must tell them apart.
        CheckKeys(rows, nameof(rows));
        CheckKeys(columns, nameof(columns));
        CheckNotCells(rows, nameof(rows));
        CheckNotCells(columns, nameof(columns));
        CheckCoordinates(coordinates);
        var cells = Dimension.ForTable(rows, columns);

        // The first step adds the last column of the table and the second adds the last row.
        var values = DeclareZeroSum(name, spread, coordinates, (rows.Length - 1) * (columns.Length - 1),
            values => ZeroSum(ZeroSum(values, rows.Length - 1), columns.Length), cells);
        // A calculation records only the names of the cells. The table also keeps its groups.
        _outputs[^1] = _outputs[^1] with { Dimension = cells };
        return new ZeroSumEffectTable(values, rows, columns);
    }

    private Expr CheckScale(string name, DistributionInput scale)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var spread = scale.AsExpression(nameof(scale));
        CheckProcessParameter(spread, nameof(scale));
        return spread;
    }

    private static void CheckSide(Dimension dimension, string elements, string parameter)
    {
        ArgumentNullException.ThrowIfNull(dimension, parameter);
        if (dimension.Length < 2)
        {
            throw new ArgumentException($"Effects that add up to zero need two or more {elements}.", parameter);
        }
    }

    private static void CheckKeys(Dimension dimension, string parameter)
    {
        if (dimension.Groups is not null && dimension.ElementLabel(0) is null)
        {
            throw new ArgumentException($"Two keys of '{dimension.Name}' give the same text, so it cannot name the cells of a table.",
                parameter);
        }
    }

    // The new table would keep the names of the cells and lose their keys, so a file could not show that the keys differ.
    private static void CheckNotCells(Dimension dimension, string parameter)
    {
        if (dimension.HasCellsNamedAfterKeys)
        {
            throw new ArgumentException($"Group keys name the cells of '{dimension.Name}', and another table would keep only the names. " +
                "To use only the names, create a Dimension from them.", parameter);
        }
    }

    private static void CheckCoordinates(ZeroSumCoordinates coordinates)
    {
        if (!Enum.IsDefined(coordinates))
        {
            throw new ArgumentOutOfRangeException(nameof(coordinates), coordinates, "Choose one of the defined coordinates.");
        }
    }

    private Expr DeclareZeroSum(string name, Expr spread, ZeroSumCoordinates coordinates, int count, Func<Expr, Expr> map,
        Dimension dimension)
    {
        var standard = coordinates == ZeroSumCoordinates.StandardNormal;
        var sampled = name + (standard ? ".z" : ".contrast");
        CheckAvailable(name);
        CheckAvailable(sampled);
        var check = RefuseUnlessPositive(ref spread);
        var prior = standard ? new Normal(0, 1) : new Normal(0, spread);
        var choices = _choices.Count;
        var coordinate = Parameter(sampled, prior, new Dimension("contrast", count));
        // The choice belongs to the effects, and not to the contrasts that the sampler moves.
        _choices.RemoveRange(choices, _choices.Count - choices);
        AddChoice(name, CoordinateKind.ZeroSum, standard, coordinate, 0, spread);
        var contrasts = map(coordinate);

        // The effects carry the check in both forms, so they are undefined where the scale is not positive.
        var effects = new Expr(standard ? Operation.Multiply : Operation.Add, contrasts.Length,
            standard ? spread : check ?? 0, contrasts, dimension: dimension.Groups is null ? null : dimension)
        {
            IsZeroSum = true,
        };
        var values = Deterministic(name, effects, dimension);
        _outputs[^1] = _outputs[^1] with { IsZeroSum = true };
        return values;
    }

    // A check reads the parameters of a scale or a location but adds nothing to the density. If nothing else reads a
    // parameter without a prior, the density is flat along it.
    private void CheckContributions(Expr target)
    {
        if (_inputChecks.Count == 0 || !_priors.Contains(default))
        {
            return;
        }

        var read = CompiledModel.Order([target], _inputChecks)
            .Where(node => node.Operation == Operation.Parameter).Select(node => node.Offset).ToHashSet();
        for (var i = 0; i < _parameters.Count; i++)
        {
            if (_priors[i] == default && !read.Contains(_parameters[i].Offset))
            {
                throw CompiledModel.UnusedParameter();
            }
        }
    }

    // Gives each row of the values one more, so that it adds up to zero, and turns the rows into columns.
    private static Expr ZeroSum(Expr values, int rows) => new(Operation.ZeroSum, checked(values.Length + rows), values);

    // Makes the density, and every value that is calculated from the scale, undefined where the scale is not positive. Returns
    // the term that does this, or null for a number, which is checked already.
    private Expr? RefuseUnlessPositive(ref Expr scale)
    {
        if (scale.Operation == Operation.Constant)
        {
            return null;
        }

        // The density needs the check too, because it does not read values that only a prediction uses.
        var check = ZeroIfPositive(scale);
        AddPrior(Functions.Sum(check));
        _inputChecks.Add(check);

        // Functions.Log can find the logarithm of a scale before it rounds. It cannot see through this sum, so a prior
        // takes the logarithm of the same value that it divides by.
        scale += check;
        return check;
    }

    // A negative scale would only change the signs of the values, so nothing else would refuse it. Zero times the logarithm
    // is zero for a positive value and NaN for any other. Functions.Log would not do, because it can find a finite
    // logarithm for a value that rounds to zero.
    private static Expr ZeroIfPositive(Expr value) => 0 * Expr.Unary(Operation.Log, value);
}
