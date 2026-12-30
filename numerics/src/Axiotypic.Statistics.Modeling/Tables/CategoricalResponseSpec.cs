// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling.Tables;

/// <summary>Counts of labeled classes with one design row per profile.</summary>
/// <remarks>
/// A profile is one combination of predictor values. Each profile has one count for every class and its total is
/// fixed. Every class uses the same design columns. A fitter estimates separate coefficients for each class relative
/// to a reference, so the reference belongs to the fit and not to this specification.
/// </remarks>
public sealed class CategoricalResponseSpec
{
    private CategoricalResponseSpec(TableAxis classes, MultinomialResponse response, DesignMatrix design,
        ImmutableArray<TableAxis> profileAxes)
    {
        Classes = classes;
        Response = response;
        Design = design;
        ProfileAxes = profileAxes;
    }

    /// <summary>Gets the classes in the order of the counts, including any that were never observed.</summary>
    public TableAxis Classes { get; }

    /// <summary>Gets the counts, one row per profile, including profiles with no trials.</summary>
    public MultinomialResponse Response { get; }

    /// <summary>Gets the predictors, one row per profile, shared by every class.</summary>
    public DesignMatrix Design { get; }

    /// <summary>Gets the axes that label the profiles, in table order. The last one varies fastest.</summary>
    /// <remarks>
    /// Empty for a specification made by <see cref="Create"/>, which identifies a profile only by its row. Also empty
    /// for a table that has no axis besides the classes, which is a single profile.
    /// </remarks>
    public IReadOnlyList<TableAxis> ProfileAxes { get; }

    /// <summary>Joins class labels to counts that already have one row per profile.</summary>
    /// <param name="classes">The labels, in the order of the counts in each row.</param>
    /// <param name="response">The counts, with one row per profile. A row can have no trials.</param>
    /// <param name="design">The predictors, in the same row order as the counts.</param>
    /// <remarks>
    /// Rows have no labels, so this method cannot detect counts and predictors in different orders. Two rows with the
    /// same predictors stay separate.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The number of classes or rows differs, or a predictor has the name of the class axis.
    /// </exception>
    public static CategoricalResponseSpec Create(TableAxis classes, MultinomialResponse response, DesignMatrix design)
    {
        ArgumentNullException.ThrowIfNull(classes);
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(design);
        if (response.CategoryCount != classes.LevelCount)
            throw new ArgumentException(
                $"Expected {classes.LevelCount} counts per row for '{MessageText.Describe(classes.Name)}'. " +
                $"Each row has {response.CategoryCount}.", nameof(response));
        CheckDesign(classes, response.Count, design);
        return new CategoricalResponseSpec(classes, response, design, []);
    }

    /// <summary>Takes the profiles from every combination of the table's other axes.</summary>
    /// <param name="table">The counts. Every cell must be possible, because each profile allows every class.</param>
    /// <param name="classes">The axis of the table that holds the classes. It can be in any position.</param>
    /// <param name="design">
    /// The predictors, with one row per profile. The profiles follow the order of the table's other axes, and the last
    /// of those axes varies fastest.
    /// </param>
    /// <remarks>
    /// A profile with no trials keeps its row. If a predictor has the name of a profile axis, each of its rows must
    /// hold the key of that axis, in the same type, and the predictor must have a different value for each key. A predictor
    /// with any other name is not compared with the table.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The table lacks the class axis, has an excluded cell, or has a count or a profile total above
    /// <see cref="int.MaxValue"/>. There are fewer than two classes. The design has a different number of rows, a
    /// predictor with the name of the class axis, or a predictor that conflicts with a profile axis.
    /// </exception>
    public static CategoricalResponseSpec FromTable(CountTable table, TableAxis classes, DesignMatrix design)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(classes);
        ArgumentNullException.ThrowIfNull(design);
        var layout = table.Layout;
        var classPosition = layout.Resolve([classes], nameof(classes))[0];
        // A selector identifies an axis. Keep the table's own axis, including its label.
        var classAxis = table.Axes[classPosition];
        if (classAxis.LevelCount < 2)
            throw new ArgumentException($"'{MessageText.Describe(classAxis.Name)}' needs at least two classes.", nameof(classes));

        var profileCount = layout.Size / classAxis.LevelCount;
        CheckDesign(classAxis, profileCount, design);
        var positions = Enumerable.Range(0, table.Axes.Count).Where(i => i != classPosition).ToArray();
        var varying = layout.Varying(positions);
        var counts = new int[layout.Size];
        var trials = new int[profileCount];
        for (var cell = 0; cell < counts.Length; cell++)
        {
            if (!table.Support[cell])
                throw new ArgumentException($"Cell {cell} is excluded. Every class must be possible in every profile.", nameof(table));

            var profile = layout.IndexOn(cell, varying);
            // The table has already checked that the sum of all its counts fits in Int64.
            var total = trials[profile] + table.Counts[cell];
            if (total > int.MaxValue)
                throw new ArgumentException(
                    $"The counts of profile {profile} exceed {int.MaxValue} at cell {cell}.", nameof(table));
            trials[profile] = (int)total;
            counts[(profile * classAxis.LevelCount) + layout.Level(cell, classPosition)] = (int)table.Counts[cell];
        }

        foreach (var position in positions)
        {
            var axis = table.Axes[position];
            if (design.Schema.Inputs.FirstOrDefault(input => input.Name == axis.Name) is not { } predictor)
                continue;

            var codes = new int[profileCount];
            for (var cell = 0; cell < counts.Length; cell++)
                codes[layout.IndexOn(cell, varying)] = layout.Level(cell, position);
            axis.ToGroups(codes).ValidateRows(design);
            CheckDistinctKeys(axis, predictor, nameof(design));
        }

        var axes = Array.ConvertAll(positions, i => table.Axes[i]);
        return new CategoricalResponseSpec(classAxis, new MultinomialResponse(counts, trials, classAxis.LevelCount), design,
            ImmutableCollectionsMarshal.AsImmutableArray(axes));
    }

    /// <summary>Checks that the predictor tells every key of the axis apart. Otherwise two swapped rows would look right.</summary>
    private static void CheckDistinctKeys(TableAxis axis, DesignInput predictor, string parameter)
    {
        var keys = axis.ToGroups([.. Enumerable.Range(0, axis.LevelCount)]);
        var levels = new Dictionary<double, int>(axis.LevelCount);
        var columns = new double[predictor.ColumnCount];
        for (var level = 0; level < axis.LevelCount; level++)
        {
            var value = predictor.ReadGroupKey(keys, level, parameter);
            // Centering and scaling can round two numbers to one. Different levels of a factor always have different columns.
            if (predictor.TermKind == TermKind.Continuous)
            {
                predictor.TryEncode(value, columns);
                value = columns[0];
            }

            if (!levels.TryAdd(value, level))
                throw new ArgumentException(
                    $"The predictor '{MessageText.Describe(axis.Name)}' has the same value for the keys " +
                    $"'{MessageText.Describe(keys.KeyText(levels[value]))}' and '{MessageText.Describe(keys.KeyText(level))}'.",
                    parameter);
        }
    }

    private static void CheckDesign(TableAxis classes, int profileCount, DesignMatrix design)
    {
        if (design.RowCount != profileCount)
            throw new ArgumentException(
                $"Supply one design row per profile. Expected {profileCount} and found {design.RowCount}.", nameof(design));
        if (design.Schema.Inputs.Any(input => input.Name == classes.Name))
            throw new ArgumentException(
                $"The classes '{MessageText.Describe(classes.Name)}' cannot also be a predictor.", nameof(design));
    }
}
