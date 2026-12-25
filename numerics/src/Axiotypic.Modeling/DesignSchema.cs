// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Collections.Generic;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Modeling;

/// <summary>The role of a term in a design.</summary>
public enum TermKind
{
    /// <summary>A column of ones.</summary>
    Intercept,
    /// <summary>A centered or scaled numeric predictor.</summary>
    Continuous,
    /// <summary>A set of coded factor columns.</summary>
    Categorical,
    /// <summary>Products of two encoded main effects.</summary>
    Interaction,
}

/// <summary>A term and its zero-based column assignment within one schema.</summary>
/// <remarks>Only a <see cref="DesignSchema"/> creates terms, so each one identifies the schema that it came from.</remarks>
public sealed class Term
{
    internal Term(DesignSchema owner, int id, TermKind kind, IReadOnlyList<DesignInput> inputs,
        IReadOnlyList<int> columnIndices) =>
        (Owner, Id, Kind, Inputs, ColumnIndices) = (owner, id, kind, inputs, columnIndices);

    internal DesignSchema Owner { get; }

    /// <summary>Gets the position of this term in <see cref="DesignSchema.Terms"/>.</summary>
    public int Id { get; }
    /// <summary>Gets the role of this term.</summary>
    public TermKind Kind { get; }
    /// <summary>Gets the predictor name, or both names joined by a colon for an interaction.</summary>
    /// <remarks>
    /// Each call joins the names of an interaction again. Many interactions can share one long name, so a schema that kept
    /// the text of each would need far more memory than its file.
    /// </remarks>
    public string Name => Inputs.Count switch
    {
        0 => "Intercept",
        1 => Inputs[0].Name,
        _ => $"{Inputs[0].Name}:{Inputs[1].Name}",
    };

    /// <summary>Gets the source predictors: none for an intercept and two for an interaction.</summary>
    public IReadOnlyList<DesignInput> Inputs { get; }
    /// <summary>Gets the columns of this term in the design.</summary>
    public IReadOnlyList<int> ColumnIndices { get; }

    /// <summary>Returns <see cref="Name"/>.</summary>
    public override string ToString() => Name;
}

/// <summary>Identifies a column of an encoded input before any interaction.</summary>
public sealed record ColumnComponent
{
    internal ColumnComponent(DesignInput input, int codingColumn) => (Input, CodingColumn) = (input, codingColumn);

    /// <summary>Gets the source predictor.</summary>
    public DesignInput Input { get; }
    /// <summary>Gets the zero-based column within the encoding of <see cref="Input"/>.</summary>
    public int CodingColumn { get; }
}

/// <summary>A schema-local coordinate and the input encodings that generate it.</summary>
/// <remarks>Only a <see cref="DesignSchema"/> creates columns, so each one identifies the schema that it came from.</remarks>
public sealed class DesignColumn
{
    internal DesignColumn(DesignSchema owner, int index, int termId, IReadOnlyList<ColumnComponent> components,
        string displayName) =>
        (Owner, Index, TermId, Components, DisplayName) = (owner, index, termId, components, displayName);

    internal DesignSchema Owner { get; }

    /// <summary>Gets the zero-based position of this column in the design and in the coefficients.</summary>
    public int Index { get; }
    /// <summary>Gets the <see cref="Term.Id"/> of the term that this column belongs to.</summary>
    public int TermId { get; }
    /// <summary>Gets the encoded inputs whose product gives this column: none for an intercept and two for an interaction.</summary>
    public IReadOnlyList<ColumnComponent> Components { get; }
    /// <summary>Gets the label of this column, such as the predictor and its level.</summary>
    public string DisplayName { get; }

    /// <summary>Returns <see cref="DisplayName"/>.</summary>
    public override string ToString() => DisplayName;
}

/// <summary>Immutable encoding rules learned on the training observations.</summary>
public sealed class DesignSchema
{
    private readonly DesignInput[] _inputs;
    private readonly bool _intercept;
    private readonly int[] _starts;
    private readonly List<(int Start, Range Left, Range Right)> _products = [];
    private Dictionary<string, int>? _positions;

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

            var left = Array.IndexOf(inputs, current.Inputs[0]);
            var right = current.Inputs.Count == 2 ? Array.IndexOf(inputs, current.Inputs[1]) : -1;
            terms.Add((left, right));
        }

        retained = Columns.Where(column => column.TermId != term.Id).Select(column => column.Index).ToArray();
        return new DesignSchema(inputs, intercept, terms, Array.ConvertAll(retained, i => Columns[i].DisplayName));
    }

    /// <summary>Looks up a main effect by its literal input name.</summary>
    public Term Term(string name) =>
        Terms.FirstOrDefault(term => term.Inputs.Count == 1 && term.Name == name)
            ?? throw new ArgumentException($"Unknown main effect '{name}'.", nameof(name));

    /// <summary>Looks up a product by its operands in either order.</summary>
    public Term Interaction(string left, string right) =>
        Terms.FirstOrDefault(term => term.Kind == TermKind.Interaction &&
            ((term.Inputs[0].Name == left && term.Inputs[1].Name == right)
            || (term.Inputs[0].Name == right && term.Inputs[1].Name == left)))
            ?? throw new ArgumentException($"Unknown interaction between '{left}' and '{right}'.");

    /// <summary>Creates an intercept-only prediction design.</summary>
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
    public DesignMatrix Transform(IReadOnlyDataFrame data)
    {
        var values = Read(data);
        return Create(values[0].Length, values);
    }

    /// <summary>Writes the design to a non-broadcast observation by coefficient destination.</summary>
    /// <remarks>If a value overflows, the destination may be partly written.</remarks>
    public void TransformInto(IReadOnlyDataFrame data, TensorSpan<double> destination)
    {
        var values = Read(data);
        if (destination.Rank != 2 || destination.Lengths[0] != values[0].Length ||
            destination.Lengths[1] != ColumnCount ||
            (values[0].Length > 1 && destination.Strides[0] == 0) ||
            (ColumnCount > 1 && destination.Strides[1] == 0))
        {
            throw new ArgumentException("Expected separate storage for every observation and coefficient.",
                nameof(destination));
        }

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
        _positions ??= Enumerable.Range(0, _inputs.Length).ToDictionary(i => _inputs[i].Name, StringComparer.Ordinal);
        var series = new IReadOnlySeries?[_inputs.Length];
        for (var i = 0; i < data.Count; i++)
        {
            var candidate = data[i];
            if (candidate.Name is { } name && _positions.TryGetValue(name, out var position))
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
                throw new ArgumentException($"Invalid row count for '{name}'.", nameof(data));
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

    private void WriteRow(int row, double[][] values, Span<double> columns, List<MissingObservation>? missing)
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
                throw new OverflowException($"Encoding '{input.Name}' overflowed at row {row}.");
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
