// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

/// <summary>The rows of one data frame, encoded one at a time for a <see cref="RegressionPredictor"/>.</summary>
internal sealed class PredictorFrame
{
    private const string Parameter = "data";

    private readonly ModelSchema _schema;
    private readonly double[][] _population;
    private readonly Block[] _blocks;
    private readonly double[]? _offsets;
    private readonly List<SharedColumn> _sharedColumns;

    /// <summary>Reads every column that a scale needs, so that a problem with a column comes before any with a row.</summary>
    /// <exception cref="ArgumentException">A column is missing, appears twice, has the wrong type or holds a value that the
    /// model cannot use.</exception>
    public PredictorFrame(PredictorState state, FrameColumnIndex frame, PredictionScale scale)
    {
        _schema = state.Schema;
        RowCount = frame.RowCount;
        Row = new PredictorRow(_schema);
        var population = _schema.Population!;
        _population = ReadInputs(population);
        var groups = _schema.Groups.ToDictionary(group => group.Name,
            group => group.MapSeries(Find(group.Name, group.KeyType), Parameter), StringComparer.Ordinal);
        _blocks = [.. _schema.Varying.Select(block => new Block(block.Design,
            block.Design == population ? _population : ReadInputs(block.Design), groups[block.Groups.Name]))];
        if (state.Offset is { } offset && scale != PredictionScale.Rate)
        {
            _offsets = offset.Type.ReadNumbers(offset.Name, Find(offset.Name, offset.Type.ItemType), Parameter);
            if (state.IsLogExposure)
            {
                Offset.TakeLogs(offset.Name, _offsets, allowMissing: true, Parameter);
            }
        }

        Trials = scale == PredictionScale.ExpectedSuccesses && state.Trials is { } trials
            ? trials.Type.ReadCounts(trials.Name, Find(trials.Name, trials.Type.ItemType), Parameter)
            : null;
        _sharedColumns = FindSharedColumns(groups,
            [(population, Row.Population), .. _schema.Varying.Select((block, b) => (block.Design, Row.Blocks[b]))]);

        double[][] ReadInputs(DesignSchema design) =>
            [.. design.Inputs.Select(input => input.Read(Find(input.Name, input.ItemType)))];

        IReadOnlySeries Find(string name, Type itemType)
        {
            var series = !frame.TryFind(name, out var match) ? throw FrameExtensions.Missing(name, Parameter)
                : match.Second is not null ? throw FrameExtensions.Ambiguous(name, Parameter)
                : frame[match.First].Series;
            series.CheckValues(name, itemType, Parameter);
            return series;
        }
    }

    public int RowCount { get; }

    /// <summary>Gets the last row that <see cref="Read"/> encoded.</summary>
    public PredictorRow Row { get; }

    /// <summary>Gets the number of trials of every row, or null if the scale does not use them.</summary>
    public Counts? Trials { get; }

    /// <summary>Encodes one row, and returns whether it has a missing number that the prediction needs.</summary>
    /// <exception cref="ArgumentException">A column is both a group and a predictor, and the row has two values for it.</exception>
    public bool Read(int index)
    {
        _schema.Population!.WriteRow(index, _population, Row.Population, null);
        for (var b = 0; b < _blocks.Length; b++)
        {
            var (design, inputs, groups) = _blocks[b];
            design.WriteRow(index, inputs, Row.Blocks[b], null);
            Row.Groups[b] = groups.Codes[index];
        }

        Row.Offset = _offsets?[index];
        foreach (var shared in _sharedColumns)
        {
            shared.Check(index, Parameter);
        }

        return Row.HasMissing || Trials?.Missing[index] == true;
    }

    /// <summary>Finds each design that has a predictor with the name of a group.</summary>
    private static List<SharedColumn> FindSharedColumns(Dictionary<string, GroupIndex> groups, (DesignSchema Schema, double[] Row)[] designs)
    {
        var found = new List<SharedColumn>();
        foreach (var (schema, row) in designs.DistinctBy(design => design.Schema))
        {
            foreach (var input in schema.Inputs)
            {
                if (groups.TryGetValue(input.Name, out var group))
                {
                    found.Add(new SharedColumn(group, input, row.AsMemory(schema.Term(input.Name).ColumnIndices[0], input.ColumnCount)));
                }
            }
        }

        return found;
    }

    /// <summary>The columns and the groups of one varying block.</summary>
    private sealed record Block(DesignSchema Design, double[][] Inputs, GroupIndex Groups);

    /// <summary>A column that is both a group and a predictor of one design.</summary>
    /// <remarks>
    /// The two can compare values in different ways. For example, a group can ignore the sign of its keys while a slope uses it.
    /// The fits refuse a row for which the key that they find is not the value of the predictor, and so does this.
    /// </remarks>
    private sealed class SharedColumn(GroupIndex groups, DesignInput input, ReadOnlyMemory<double> columns)
    {
        private readonly double[] _expected = new double[columns.Length];

        /// <summary>Checks the row that the design holds now.</summary>
        public void Check(int row, string parameter) => groups.ValidateRow(input, row, columns.Span, _expected, parameter);
    }
}
