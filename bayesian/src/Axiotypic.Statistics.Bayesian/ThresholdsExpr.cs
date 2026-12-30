// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Increasing numbers that separate ordered answers, declared with <see cref="Model.Thresholds"/>.</summary>
/// <remarks>
/// K answers have K − 1 thresholds. The first one separates the lowest answer from all the others. Only a model can
/// create this type, so an <see cref="OrderedLogistic"/> never receives thresholds that could be out of order.
/// </remarks>
public sealed class ThresholdsExpr
{
    private readonly string[] _labels;
    private readonly GroupIndex? _groups;

    // Two answers have one threshold and no gaps.
    internal ThresholdsExpr(Expr values, Expr? gaps, string[] labels, GroupIndex? groups)
        : this(values, gaps is null ? values : Expr.Join(values, gaps), labels, groups, null)
    {
    }

    private ThresholdsExpr(Expr values, Expr bounds, string[] labels, GroupIndex? groups, int[]? rows)
    {
        Values = values;
        Bounds = bounds;
        _labels = labels;
        _groups = groups;
        Rows = rows;
        Labels = Array.AsReadOnly(labels);
    }

    /// <summary>Gets the thresholds, lowest first.</summary>
    /// <remarks>
    /// With one set for each group, this lists the whole set of the first group, then that of the next. The order is that
    /// of the groups, and <see cref="this[GroupIndex]"/> does not change it.
    /// </remarks>
    public Expr Values { get; }

    /// <summary>Gets the answers that the thresholds separate, from the lowest to the highest.</summary>
    public IReadOnlyList<string> Labels { get; }

    /// <summary>Gets the thresholds of the group of each row.</summary>
    /// <param name="groups">
    /// The grouping that declared the thresholds, or a <c>Map</c> of it to other rows. For a questionnaire it gives the
    /// question that each row answers.
    /// </param>
    /// <exception cref="ArgumentNullException">The grouping is null.</exception>
    /// <exception cref="ArgumentException">
    /// The thresholds belong to another grouping, or all rows share them. A grouping that was created separately is
    /// another one, even if its groups have the same names.
    /// </exception>
    /// <exception cref="InvalidOperationException">The grouping comes from a file, which keeps no rows.</exception>
    [SuppressMessage("Design", "CA1043:Use integral or string argument for indexers",
        Justification = "The grouping carries the identity of its groups, as in the same indexer of Expr.")]
    public ThresholdsExpr this[GroupIndex groups]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(groups);
            if (_groups?.SharesLevels(groups) != true)
            {
                throw new ArgumentException(_groups is null
                    ? "All rows share these thresholds. To have one set for each group, pass the grouping to Thresholds."
                    : "The thresholds belong to another grouping. Look them up with the grouping that declared them.",
                    nameof(groups));
            }

            Functions.CheckRows(groups);
            return new ThresholdsExpr(Values, Bounds, _labels, _groups, groups.Codes.ToArray());
        }
    }

    /// <summary>Gets every threshold and then every gap, for the likelihood.</summary>
    internal Expr Bounds { get; }

    // The group of each row, or null if all rows share one set or nobody has looked up the groups yet.
    internal int[]? Rows { get; }

    internal ThresholdsExpr ForRows(int[] rows) =>
        Rows is null ? this : new(Values, Bounds, _labels, _groups, SelectedRows.Take(Rows, rows));

    internal int AnswerCount => _labels.Length;

    internal string[] LabelArray => _labels;

    internal bool NeedsRows => _groups is not null && Rows is null;
}
