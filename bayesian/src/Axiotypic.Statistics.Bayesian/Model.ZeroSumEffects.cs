// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    // Terms of the density that are zero, or NaN if a scale is not positive.
    private readonly List<Expr> _scaleChecks = [];

    /// <summary>Declares one effect per group, with all the effects adding up to zero.</summary>
    /// <param name="name">The name of the effects. The sampled values that give them add <c>.z</c> or <c>.scaled</c> to it.</param>
    /// <param name="scale">
    /// One positive number, parameter or calculation. The difference between any two effects has this standard deviation
    /// times √2, as for independent effects.
    /// </param>
    /// <param name="dimension">
    /// The groups, at least two. They give the order of the effects. Use <see cref="Dimension.ForGroups"/> to look up the
    /// effect of each row. A group without rows has an effect too, and counts in the sum.
    /// </param>
    /// <param name="coordinates">
    /// The values that the sampler moves. The default usually samples better with few rows per group, and
    /// <see cref="ZeroSumCoordinates.Scaled"/> with many. The model and its posterior are the same.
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
    /// The model samples K − 1 independent normal values and calculates the effects from them, so the sampler never sees the
    /// constraint. No single value belongs to one group. The values have standard deviation 1, or s if you choose
    /// <see cref="ZeroSumCoordinates.Scaled"/>. A model with one choice refuses a saved posterior from the other. If a
    /// calculation gives a scale that is not positive, the density rejects the position and a prior draw throws
    /// <see cref="ArithmeticException"/>.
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
    /// <exception cref="ArgumentOutOfRangeException">
    /// A constant scale is not finite or not positive, or the coordinates are not one of the defined values.
    /// </exception>
    public Expr ZeroSumEffects(string name, DistributionInput scale, Dimension dimension,
        ZeroSumCoordinates coordinates = ZeroSumCoordinates.StandardNormal)
    {
        var spread = CheckScale(name, scale);
        CheckSide(dimension, "groups", nameof(dimension));
        CheckCoordinates(coordinates);
        return DeclareZeroSum(name, spread, dimension.Length - 1, values => ZeroSum(values, 1), dimension, coordinates);
    }

    /// <summary>Declares one effect for each cell of a table. Every row and every column of the table adds up to zero.</summary>
    /// <param name="name">The name of the effects. The sampled values that give them add <c>.z</c> or <c>.scaled</c> to it.</param>
    /// <param name="scale">
    /// One positive number, parameter or calculation. It is the standard deviation that independent effects have before you
    /// subtract the averages of the rows and the columns.
    /// </param>
    /// <param name="rows">The rows of the table, at least two, such as years.</param>
    /// <param name="columns">The columns of the table, at least two, such as age groups.</param>
    /// <param name="coordinates">
    /// The values that the sampler moves. The default usually samples better with few rows per cell, and
    /// <see cref="ZeroSumCoordinates.Scaled"/> with many. The model and its posterior are the same.
    /// </param>
    /// <returns>
    /// The effects. Look up the cell of each row of the data with both groupings, as in <c>table[years, ages]</c>.
    /// </returns>
    /// <remarks>
    /// Use a table to let the difference between the columns vary by row, where the data hold every row and every column
    /// that you want to describe. The table holds only what its row and its column do not explain together. Give the rows
    /// and the columns effects of their own with <see cref="ZeroSumEffects"/>. Without them the model assumes that
    /// all rows have the same average and that all columns do.
    /// <para>
    /// The effects have the distribution that independent normal effects with mean zero and standard deviation s have after
    /// you subtract the average of each row and of each column, and add back the average of the table. With R rows and C
    /// columns each effect has variance s² (1 − 1/R)(1 − 1/C). Take the difference between two columns in one row, and
    /// subtract the same difference in another row. The result has standard deviation 2s, as for independent effects. The
    /// <c>ZeroSumNormal</c> of PyMC gives its scale the same meaning if <c>n_zerosum_axes</c> is 2. To give each effect the
    /// standard deviation s itself, multiply the scale by √(R / (R − 1) × C / (C − 1)).
    /// </para>
    /// <para>
    /// The model samples (R − 1)(C − 1) independent normal values and calculates the effects from them. No single value
    /// belongs to one cell. The values have standard deviation 1, or s if you choose
    /// <see cref="ZeroSumCoordinates.Scaled"/>. A model with one choice refuses a saved posterior from the other. The names
    /// of the effects join the row and the column, as in <c>year:age[2025, 18-39]</c>. If a calculation gives a scale that
    /// is not positive, the density rejects the position and a prior draw throws <see cref="ArithmeticException"/>.
    /// </para>
    /// <para>
    /// A saved file holds the groups of the rows and of the columns, and a model that reads it must have the same ones. You
    /// cannot save the draws if the keys of a grouping have a type with no saved form, such as a type of your own.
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
    /// The name is blank or in use, a dimension has fewer than two elements or has two group keys with the same text, or the
    /// scale has more than one value or belongs to another model.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A constant scale is not finite or not positive, or the coordinates are not one of the defined values.
    /// </exception>
    public ZeroSumEffectTable ZeroSumTable(string name, DistributionInput scale, Dimension rows, Dimension columns,
        ZeroSumCoordinates coordinates = ZeroSumCoordinates.StandardNormal)
    {
        var spread = CheckScale(name, scale);
        CheckSide(rows, "rows", nameof(rows));
        CheckSide(columns, "columns", nameof(columns));

        // The names of the cells must tell them apart.
        CheckKeys(rows, nameof(rows));
        CheckKeys(columns, nameof(columns));
        CheckCoordinates(coordinates);
        var cells = Dimension.ForTable(rows, columns);

        // The first step adds the last column of the table and the second adds the last row.
        var values = DeclareZeroSum(name, spread, (rows.Length - 1) * (columns.Length - 1),
            x => ZeroSum(ZeroSum(x, rows.Length - 1), columns.Length), cells, coordinates);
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

    private static void CheckCoordinates(ZeroSumCoordinates coordinates)
    {
        if (!Enum.IsDefined(coordinates))
        {
            throw new ArgumentOutOfRangeException(nameof(coordinates), coordinates, "Choose one of the defined coordinates.");
        }
    }

    private Expr DeclareZeroSum(string name, Expr spread, int count, Func<Expr, Expr> map, Dimension dimension,
        ZeroSumCoordinates coordinates)
    {
        // The two endings differ, so a model in one form refuses the saved draws of the other.
        var scaled = coordinates == ZeroSumCoordinates.Scaled;
        var sampled = name + (scaled ? ".scaled" : ".z");
        CheckAvailable(name);
        CheckAvailable(sampled);
        var mapped = map(Parameter(sampled, new Normal(0, scaled ? spread : 1), new Dimension("contrast", count)));
        var factor = scaled ? Expr.Constant(1) : spread;
        // The prior of the scaled values divides by the scale and takes its logarithm, so it refuses one that is not positive.
        if (!scaled && spread.Operation != Operation.Constant)
        {
            // The density needs the check too, because it does not read effects that only a prediction uses.
            var check = ZeroIfPositive(spread);
            AddPrior(check);
            _scaleChecks.Add(check);
            factor += check;
        }

        var effects = new Expr(Operation.Multiply, mapped.Length, factor, mapped,
            dimension: dimension.Groups is null ? null : dimension)
        {
            IsZeroSum = true,
        };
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

    // Gives each row of the values one more, so that it adds up to zero, and turns the rows into columns.
    private static Expr ZeroSum(Expr values, int rows) => new(Operation.ZeroSum, checked(values.Length + rows), values);

    // A negative scale would only change the signs of the effects, so nothing else would refuse it. Zero times the logarithm
    // is zero for a positive value and NaN for any other. Functions.Log would not do, because it can find a finite
    // logarithm for a value that rounds to zero.
    private static Expr ZeroIfPositive(Expr value) => 0 * Expr.Unary(Operation.Log, value);
}
