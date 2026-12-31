// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Collections.Generic;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Immutable encoding rules learned on the training observations.</summary>
/// <remarks>
/// A training design fixes the column order, numeric centers and divisors, category levels and coding.
/// Use this same schema to transform new observations and bind coefficients. Learning a new schema on
/// the prediction rows could give the same column names different meanings.
/// </remarks>
public sealed class DesignSchema
{
    private readonly DesignInput[] _inputs;
    private readonly bool _intercept;
    private readonly int[] _starts;
    private readonly List<(int Start, Range Left, Range Right)> _products = [];
    private volatile Dictionary<string, int>? _positions;

    private Dictionary<string, int> Positions =>
        _positions ??= Enumerable.Range(0, _inputs.Length).ToDictionary(i => _inputs[i].Name, StringComparer.Ordinal);

    // Building a label from a key can depend on the culture, so a schema that is loaded or reduced supplies its names.
    internal DesignSchema(DesignInput[] inputs, bool intercept, List<(int Left, int Right)> terms, string[]? names = null)
    {
        _inputs = inputs;
        _intercept = intercept;
        // A read-only wrapper would expose the array through ICollection.SyncRoot.
        Inputs = ImmutableCollectionsMarshal.AsImmutableArray(inputs);
        _starts = new int[inputs.Length];
        var columns = new List<DesignColumn>();
        var assignments = new List<Term>();
        if (intercept)
        {
            columns.Add(new(this, 0, 0, Array.Empty<ColumnComponent>(), names?[0] ?? "Intercept"));
            assignments.Add(
                new(this, 0, TermKind.Intercept, [], ImmutableArray.Create(0)));
        }

        // A formula may declare a product before its main effects. Resolve every input's
        // column offset before wiring products to their source columns.
        var next = columns.Count;
        foreach (var (left, right) in terms)
        {
            if (right < 0)
            {
                _starts[left] = next;
            }

            next = checked(next + (inputs[left].ColumnCount * (right < 0 ? 1 : inputs[right].ColumnCount)));
        }

        foreach (var (left, right) in terms)
        {
            var a = inputs[left];
            var start = columns.Count;
            var id = assignments.Count;
            if (right < 0)
            {
                for (var j = 0; j < a.ColumnCount; j++)
                {
                    var components = ImmutableArray.Create(new ColumnComponent(a, j));
                    columns.Add(new(this, columns.Count, id, components, names?[columns.Count] ?? a.Label(j)));
                }

                assignments.Add(
                    new(this, id, a.TermKind, ImmutableArray.Create(a), Indices(start, a.ColumnCount)));
            }
            else
            {
                var b = inputs[right];
                var count = checked(a.ColumnCount * b.ColumnCount);
                _products.Add((start, _starts[left]..(_starts[left] + a.ColumnCount), _starts[right]..(_starts[right] + b.ColumnCount)));
                for (var j = 0; j < a.ColumnCount; j++)
                {
                    for (var k = 0; k < b.ColumnCount; k++)
                    {
                        var components = ImmutableArray.Create(new ColumnComponent(a, j), new ColumnComponent(b, k));
                        columns.Add(new(this, columns.Count, id, components,
                            names?[columns.Count] ?? $"{a.Label(j)}:{b.Label(k)}"));
                    }
                }

                assignments.Add(
                    new(this, id, TermKind.Interaction, ImmutableArray.Create(a, b), Indices(start, count)));
            }
        }

        // Transfer ownership and keep List's argument checks for coefficient lookups.
        Terms = ReadOnlyListCollection.CreateUnsafe(assignments);
        Columns = ReadOnlyListCollection.CreateUnsafe(columns);

        static IReadOnlyList<int> Indices(int start, int count) => Enumerable.Range(start, count).ToImmutableArray();
    }

    /// <summary>Gets the source predictors in registration order.</summary>
    public IReadOnlyList<DesignInput> Inputs { get; }
    /// <summary>Gets the intercept, if present, followed by terms in declaration order.</summary>
    public IReadOnlyList<Term> Terms { get; }
    /// <summary>Gets the numerical coefficient coordinates.</summary>
    public IReadOnlyList<DesignColumn> Columns { get; }
    /// <summary>Gets the number of coefficients.</summary>
    public int ColumnCount => Columns.Count;

    /// <summary>Gets what a saved schema keeps from the training rows, which is always <see cref="SavedTrainingData.None"/>.</summary>
    /// <remarks>The category keys and the learned centers and divisors come from those rows, and a key can name a person.</remarks>
    public SavedTrainingData TrainingData { get; } = SavedTrainingData.None;

    /// <summary>Writes this schema to a stream as one complete file, and leaves the stream open.</summary>
    /// <param name="destination">Receives nothing if the schema cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">An input type or a comparer has no saved form, or the file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        SchemaFormat.Save(destination, new ModelSchema(this), limits ?? SavedFileLimits.Default);

    /// <summary>Reads one saved schema to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>The new schema transforms rows exactly as the original did. It is a separate schema, so bind coefficients to it again.</remarks>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown format or version, or exceeds a limit.</exception>
    public static DesignSchema Load(Stream source, SavedFileLimits? limits = null)
    {
        var model = SchemaFormat.Load(source, limits ?? SavedFileLimits.Default);
        return model.Population is { } schema && model.Groups.Count == 0
            ? schema
            : throw SavedFileError.Load(SavedFileError.UnsupportedContent, "The file has groups, or no population columns.");
    }

    /// <summary>Copies a finite coefficient vector in the column order of this schema.</summary>
    /// <remarks>Binding associates supplied numbers with columns. It does not estimate them from data.</remarks>
    /// <exception cref="ArgumentException">The number of values differs from <see cref="ColumnCount"/>
    /// or a value is NaN or infinite.</exception>
    public CoefficientVector BindCoefficients(ReadOnlySpan<double> values) => new(this, values);

    internal DesignSchema Without(Term term, out int[] retained)
    {
        ArgumentNullException.ThrowIfNull(term);
        if (term.Owner != this)
        {
            throw new ArgumentException("Select a term from this design.", nameof(term));
        }

        if (Terms.Count == 1)
        {
            throw new ArgumentException("At least one term must remain.", nameof(term));
        }

        var removed = term.Inputs.Count == 1 ? term.Inputs[0] : null;
        var inputs = Inputs.Where(input => input != removed).ToArray();
        var positions = Positions;
        var gap = removed is null ? inputs.Length : positions[removed.Name];
        var terms = new List<(int Left, int Right)>();
        var intercept = false;
        foreach (var current in Terms)
        {
            if (ReferenceEquals(current, term))
            {
                continue;
            }

            if (current.Kind == TermKind.Intercept)
            {
                intercept = true;
                continue;
            }

            if (removed is not null && current.Inputs.Contains(removed))
            {
                throw new ArgumentException("Remove the dependent interaction first.", nameof(term));
            }

            var left = Position(current.Inputs[0]);
            var right = current.Inputs.Count == 2 ? Position(current.Inputs[1]) : -1;
            terms.Add((left, right));
        }

        retained = Columns.Where(column => column.TermId != term.Id).Select(column => column.Index).ToArray();
        return new DesignSchema(inputs, intercept, terms, Array.ConvertAll(retained, i => Columns[i].DisplayName));

        int Position(DesignInput input)
        {
            var index = positions[input.Name];
            return index > gap ? index - 1 : index;
        }
    }

    /// <summary>Looks up a main effect by its literal input name.</summary>
    /// <remarks>Use <see cref="Interaction"/> for a product. An input name can itself contain a colon.</remarks>
    /// <exception cref="ArgumentException">There is no main effect with that name.</exception>
    public Term Term(string name) =>
        FindMainEffect(name)
            ?? throw new ArgumentException($"Unknown main effect '{MessageText.Describe(name)}'.", nameof(name));

    // Interactions can precede their main effects, so an input's position need not be its term ID.
    internal Term? FindMainEffect(string name) =>
        name is not null && Positions.TryGetValue(name, out var i) ? Terms[Columns[_starts[i]].TermId] : null;

    /// <summary>Looks up a product by its operands in either order.</summary>
    public Term Interaction(string left, string right) =>
        Terms.FirstOrDefault(term => term.Kind == TermKind.Interaction &&
            ((term.Inputs[0].Name == left && term.Inputs[1].Name == right)
            || (term.Inputs[0].Name == right && term.Inputs[1].Name == left)))
            ?? throw new ArgumentException(
                $"Unknown interaction between '{MessageText.Describe(left)}' and '{MessageText.Describe(right)}'.");

    /// <summary>Creates an intercept-only prediction design.</summary>
    /// <param name="rowCount">Number of predictions to make.</param>
    /// <returns>One column of ones with the requested number of rows.</returns>
    /// <exception cref="InvalidOperationException">The design requires predictors.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The row count is zero or negative.</exception>
    public DesignMatrix Transform(int rowCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowCount);
        if (Inputs.Count != 0)
        {
            throw new InvalidOperationException("This design requires a prediction frame.");
        }

        return Create(rowCount, []);
    }

    /// <summary>Applies the training transformations to the required frame columns.</summary>
    /// <param name="data">New observations. Each required predictor must occur once with its original name
    /// and element type. Order is immaterial. Extra columns are ignored.</param>
    /// <returns>Rows in frame order with the training column order. A missing input gives NaN in its
    /// encoded columns and products. The result records the source in <see cref="DesignMatrix.Missing"/>.</returns>
    /// <exception cref="ArgumentException">A required series is absent, ambiguous or incompatible, a key is
    /// unknown, or the row count is invalid.</exception>
    /// <exception cref="InvalidOperationException">The design has only an intercept. Use <see cref="Transform(int)"/>.</exception>
    /// <exception cref="OverflowException">An encoded value or product overflowed.</exception>
    /// <example>
    /// Age 13 is three years above the training mean of 10. The one new row keeps that center.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Modeling;
    ///
    /// var age = Series.Create([8d, 10, 12], name: "age");
    /// var training = new DesignMatrixBuilder().Intercept().Continuous(age, Center.Mean).Build();
    /// DataFrame next = [Series.Create([13d], name: "age")];
    /// var rows = training.Schema.Transform(next);
    /// double centered = rows[0, 1]; // 3
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let age = Series.Create([| 8.; 10.; 12. |], name = "age")
    /// let training = DesignMatrixBuilder().Intercept().Continuous(age, Center.Mean).Build()
    /// let next = DataFrame()
    /// next.Add(Series.Create([| 13. |], name = "age"))
    /// let rows = training.Schema.Transform next
    /// let centered = rows[0, 1] // 3
    /// </code>
    /// </example>
    public DesignMatrix Transform(IReadOnlyDataFrame data)
    {
        var values = Read(data);
        return Create(values[0].Length, values);
    }

    /// <summary>Writes the encoded rows into a two-dimensional buffer supplied by the caller.</summary>
    /// <remarks>
    /// <para>
    /// The destination needs one row per observation and one column per coefficient, with separate
    /// storage for each entry. Padding between rows is allowed. Use the same inputs as for
    /// <see cref="Transform(IReadOnlyDataFrame)"/>.
    /// </para>
    /// If a value overflows, the destination may be partly written.
    /// </remarks>
    public void TransformInto(IReadOnlyDataFrame data, TensorSpan<double> destination)
    {
        var values = Read(data);
        ValidateDestination(values[0].Length, destination);
        Write(values, destination);
    }

    internal void ValidateDestination(int rows, TensorSpan<double> destination)
    {
        if (destination.Rank != 2 || destination.Lengths[0] != rows ||
            destination.Lengths[1] != ColumnCount ||
            (rows > 1 && destination.Strides[0] == 0) ||
            (ColumnCount > 1 && destination.Strides[1] == 0))
        {
            throw new ArgumentException("Expected separate storage for every observation and coefficient.",
                nameof(destination));
        }
    }

    internal void Write(double[][] values, TensorSpan<double> destination)
    {
        var rows = values[0].Length;
        var width = ColumnCount;
        if (destination.IsDense && destination.FlattenedLength <= int.MaxValue)
        {
            var all = destination.GetSpan([0, 0], rows * width);
            for (var row = 0; row < rows; row++)
            {
                WriteRow(row, values, all.Slice(row * width, width), null);
            }

            return;
        }

        // GetSpan takes longer than it does to encode and copy a row of a few columns.
        var columns = new double[width];
        for (var row = 0; row < rows; row++)
        {
            WriteRow(row, values, columns, null);
            for (var j = 0; j < width; j++)
            {
                destination[row, j] = columns[j];
            }
        }
    }

    private double[][] Read(IReadOnlyDataFrame data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (_inputs.Length == 0)
        {
            throw new InvalidOperationException("Supply the prediction row count for an intercept-only design.");
        }

        // Find every input in one pass over the frame. A search for each input is slow if there are many.
        var positions = Positions;
        var series = new IReadOnlySeries?[_inputs.Length];
        for (var i = 0; i < data.Count; i++)
        {
            var candidate = data[i];
            if (candidate.Name is { } name && positions.TryGetValue(name, out var position))
            {
                series[position] = series[position] is null ? candidate : throw FrameExtensions.Ambiguous(name, nameof(data));
            }
        }

        var values = new double[_inputs.Length][];
        for (var i = 0; i < values.Length; i++)
        {
            var name = _inputs[i].Name;
            values[i] = _inputs[i].Read(series[i] ?? throw FrameExtensions.Missing(name, nameof(data)));
            if (values[i].Length == 0 || values[i].Length != values[0].Length)
            {
                throw new ArgumentException($"Invalid row count for '{MessageText.Describe(name)}'.", nameof(data));
            }
        }

        return values;
    }

    internal DesignMatrix Create(int rows, double[][] values)
    {
        var width = ColumnCount;
        var storage = new double[checked(rows * width)];
        var missing = new List<MissingObservation>();
        for (var row = 0; row < rows; row++)
        {
            WriteRow(row, values, storage.AsSpan(row * width, width), missing);
        }

        return new DesignMatrix(this, rows, storage, missing);
    }

    /// <summary>Encodes one row of the values that each input read.</summary>
    /// <exception cref="OverflowException">A value overflows.</exception>
    internal void WriteRow(int row, double[][] values, Span<double> columns, List<MissingObservation>? missing)
    {
        if (_intercept)
        {
            columns[0] = 1;
        }

        for (var i = 0; i < _inputs.Length; i++)
        {
            var input = _inputs[i];
            var value = values[i][row];
            if (double.IsNaN(value))
            {
                missing?.Add(new(input.Name, row));
            }

            if (!input.TryEncode(value, columns.Slice(_starts[i], input.ColumnCount)))
            {
                throw new OverflowException($"Encoding '{MessageText.Describe(input.Name)}' overflowed at row {row}.");
            }
        }

        // The column of the right input varies fastest.
        foreach (var (start, left, right) in _products)
        {
            var index = start;
            foreach (var x in columns[left])
            {
                foreach (var y in columns[right])
                {
                    columns[index] = x * y;
                    if (double.IsInfinity(columns[index]))
                    {
                        throw new OverflowException($"Interaction column {index} overflowed at row {row}.");
                    }

                    index++;
                }
            }
        }
    }
}
