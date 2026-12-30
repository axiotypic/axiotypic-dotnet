// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Declares one effect for each cell of a table, such as year by age, whose rows and columns add up to zero.</summary>
    /// <param name="name">The name of the effects. The standard normal values that give them add <c>.z</c> to it.</param>
    /// <param name="scale">
    /// One positive number, parameter or calculation. It is the standard deviation of independent normal effects before you
    /// subtract the average of each row and then of each column.
    /// </param>
    /// <param name="rows">
    /// The groups that the rows describe, at least two. Use <see cref="Dimension.ForGroups"/> to look up the effect of each
    /// observation.
    /// </param>
    /// <param name="columns">The groups that the columns describe, at least two.</param>
    /// <returns>The effects, as a table that <c>effect[years, ages]</c> looks up.</returns>
    /// <remarks>
    /// Use a table for what is left after the effects of two groupings, when the data hold every group of both. Declare
    /// those effects with <see cref="ZeroSumEffects(string, DistributionInput, Dimension)"/>. The average of each row and of
    /// each column then depends on them alone, and the table says how far each cell differs from their sum.
    /// <para>
    /// For R rows and C columns and the scale s, each effect has variance s² (1 − 1/R)(1 − 1/C). Two effects in the same row
    /// have covariance −s² (1 − 1/R)/C, two in the same column −s² (1 − 1/C)/R, and any other two s²/(RC). The
    /// <c>ZeroSumNormal</c> of PyMC with two zero-sum axes gives its scale the same meaning. To give each effect the standard
    /// deviation s itself, multiply the scale by √(RC / ((R − 1)(C − 1))).
    /// </para>
    /// <para>
    /// The model samples (R − 1)(C − 1) independent standard normal values and calculates the effects from them, so the
    /// sampler never sees the constraints. No single value belongs to one cell. A cell without observations has an effect
    /// too. If a calculation gives a scale that is not positive, the density rejects the position and a prior draw throws
    /// <see cref="ArithmeticException"/>.
    /// </para>
    /// <para>
    /// A summary names each effect after its row and its column, such as <c>effect[2024, 30-44]</c>. A dimension without
    /// names gives positions. If two cells would get the same name, a comma or backslash inside a name gets a backslash
    /// before it.
    /// </para>
    /// <para>
    /// With many observations per cell and an estimated scale, these values can be slow to sample. Then use
    /// <see cref="ZeroSumTable(string, DistributionInput, Dimension, Dimension, ZeroSumCoordinates)"/> to sample values on
    /// the scale of the effects.
    /// </para>
    /// </remarks>
    /// <example>
    /// Two years and three ages give six cells with one reading each, and a known standard deviation of 0.5.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Modeling;
    /// var year = Series.Create([2023, 2023, 2023, 2024, 2024, 2024], name: "year");
    /// var age = Series.Create(["young", "middle", "old", "young", "middle", "old"], name: "age");
    /// var years = GroupIndex.Create(year, [2023, 2024]);
    /// var ages = GroupIndex.Create(age, ["young", "middle", "old"]);
    /// var model = new Model();
    /// var average = model.Parameter("average", new Normal(0, 5));
    /// var yearEffect = model.ZeroSumEffects("year", 1, Dimension.ForGroups(years));
    /// var ageEffect = model.ZeroSumEffects("age", 1, Dimension.ForGroups(ages));
    /// var both = model.ZeroSumTable("year and age", 0.5, Dimension.ForGroups(years), Dimension.ForGroups(ages));
    /// var mean = average + yearEffect[years] + ageEffect[ages] + both[years, ages];
    /// model.Observe("y", new Normal(mean, 0.5), [2.1, 3.4, 2.9, 1.8, 3.9, 4.2]);
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let year = Series.Create([| 2023; 2023; 2023; 2024; 2024; 2024 |], name = "year")
    /// let age = Series.Create([| "young"; "middle"; "old"; "young"; "middle"; "old" |], name = "age")
    /// let years = GroupIndex.Create(year, [| 2023; 2024 |])
    /// let ages = GroupIndex.Create(age, [| "young"; "middle"; "old" |])
    /// let model = Model()
    /// let average = model.Parameter("average", Normal(0., 5.))
    /// let yearEffect = model.ZeroSumEffects("year", 1., Dimension.ForGroups years)
    /// let ageEffect = model.ZeroSumEffects("age", 1., Dimension.ForGroups ages)
    /// let both = model.ZeroSumTable("year and age", 0.5, Dimension.ForGroups years, Dimension.ForGroups ages)
    /// let mean = average + yearEffect[years] + ageEffect[ages] + both[years, ages]
    /// model.Observe("y", Normal(mean, 0.5), [| 2.1; 3.4; 2.9; 1.8; 3.9; 4.2 |])
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">A dimension is null, or the scale is a null expression.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, a dimension has fewer than two elements, or the scale has more than one value or belongs
    /// to another model.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A constant scale is not finite or not positive.</exception>
    /// <exception cref="OverflowException">The table has more cells than an array can hold.</exception>
    public TableExpr ZeroSumTable(string name, DistributionInput scale, Dimension rows, Dimension columns) =>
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
    /// One positive number, parameter or calculation. It is the standard deviation of independent normal effects before you
    /// subtract the average of each row and then of each column.
    /// </param>
    /// <param name="rows">The groups that the rows describe, at least two.</param>
    /// <param name="columns">The groups that the columns describe, at least two.</param>
    /// <param name="coordinates">The values that the sampler moves.</param>
    /// <returns>The effects, as a table. They have the same distribution in either form.</returns>
    /// <remarks>
    /// Both forms describe the same model, and <see cref="ZeroSumTable(string, DistributionInput, Dimension, Dimension)"/>
    /// describes its effects and its scale s. For R rows and C columns, <see cref="ZeroSumCoordinates.StandardNormal"/>
    /// samples (R − 1)(C − 1) values from a standard normal distribution and multiplies them by s.
    /// <see cref="ZeroSumCoordinates.EffectScale"/> samples them from a normal distribution with mean zero and standard
    /// deviation s. Both then calculate the effects in the same way.
    /// <para>
    /// The choice depends on the number of observations in each cell, as it depends on those in each group for
    /// <see cref="ZeroSumEffects(string, DistributionInput, Dimension, ZeroSumCoordinates)"/>. A row or a column has more
    /// observations than one of its cells, so the effects of the two groupings can need another form than the table.
    /// </para>
    /// <para>
    /// A saved posterior needs a model in the form of its fit. The model refuses draws from the other form.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">A dimension is null, or the scale is a null expression.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, a dimension has fewer than two elements, or the scale has more than one value or belongs
    /// to another model.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A constant scale is not finite or not positive, or the coordinates are not one of the defined values.
    /// </exception>
    /// <exception cref="OverflowException">The table has more cells than an array can hold.</exception>
    public TableExpr ZeroSumTable(string name, DistributionInput scale, Dimension rows, Dimension columns,
        ZeroSumCoordinates coordinates)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var spread = scale.AsExpression(nameof(scale));
        CheckProcessParameter(spread, nameof(scale));
        CheckAxis(rows, "rows", nameof(rows));
        CheckAxis(columns, "columns", nameof(columns));
        CheckCoordinates(coordinates);
        var width = columns.Length;
        var length = checked(rows.Length * width);

        // The node keeps the number of columns as its offset.
        var values = DeclareZeroSum(name, spread, coordinates, (rows.Length - 1) * (width - 1),
            free => new Expr(Operation.ZeroSumTable, length, free, offset: width), CellNames(rows, columns));
        return new TableExpr(values, rows, columns);

        static void CheckAxis(Dimension dimension, string axis, string parameter)
        {
            ArgumentNullException.ThrowIfNull(dimension, parameter);
            if (dimension.Length < 2)
            {
                throw new ArgumentException($"A table in which every row and column adds up to zero needs two or more {axis}.",
                    parameter);
            }
        }
    }

    // A file keeps only these names, so they also show whether its draws belong to the same rows and columns. The names of
    // one axis all differ. Two cells can still get the same name if a comma inside a name looks like the one between them.
    private static Dimension CellNames(Dimension rows, Dimension columns)
    {
        var names = Names(text => text);
        return new Dimension("cell", names.Distinct(StringComparer.Ordinal).Count() == names.Length ? names
            : Names(text => text.Replace(@"\", @"\\", StringComparison.Ordinal).Replace(",", @"\,", StringComparison.Ordinal)));

        string[] Names(Func<string, string> mark)
        {
            string[] others = [.. Labels(columns).Select(mark)];
            return [.. Labels(rows).SelectMany(row => others.Select(column => $"{mark(row)}, {column}"))];
        }

        static IEnumerable<string> Labels(Dimension axis) =>
            Enumerable.Range(0, axis.Length).Select(i => axis.ElementLabel(i) ?? $"{i}");
    }
}
