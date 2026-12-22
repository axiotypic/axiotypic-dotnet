// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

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
    internal Term(DesignSchema owner, int id, TermKind kind, string name, IReadOnlyList<DesignInput> inputs,
        IReadOnlyList<int> columnIndices) =>
        (Owner, Id, Kind, Name, Inputs, ColumnIndices) = (owner, id, kind, name, inputs, columnIndices);

    internal DesignSchema Owner { get; }

    /// <summary>Gets the position of this term in <see cref="DesignSchema.Terms"/>.</summary>
    public int Id { get; }
    /// <summary>Gets the role of this term.</summary>
    public TermKind Kind { get; }
    /// <summary>Gets the predictor name, or both names joined by a colon for an interaction.</summary>
    public string Name { get; }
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
    private readonly int[] _starts;
    private readonly List<(int Index, int Left, int Right)> _products = [];

    internal DesignSchema(DesignInput[] inputs, bool intercept, List<(int Left, int Right)> terms)
    {
        Inputs = Array.AsReadOnly(inputs);
        _starts = new int[inputs.Length];
        var columns = new List<DesignColumn>();
        var assignments = new List<Term>();
        if (intercept)
        {
            columns.Add(new(this, 0, 0, Array.Empty<ColumnComponent>(), "Intercept"));
            assignments.Add(
                new(this, 0, TermKind.Intercept, "Intercept", Array.Empty<DesignInput>(), Array.AsReadOnly<int>([0])));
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
                    var components = Array.AsReadOnly<ColumnComponent>([new(a, j)]);
                    columns.Add(new(this, columns.Count, id, components, a.Label(j)));
                }

                assignments.Add(
                    new(this, id, a.TermKind, a.Name, Array.AsReadOnly([a]), Indices(start, a.ColumnCount)));
            }
            else
            {
                var b = inputs[right];
                var count = checked(a.ColumnCount * b.ColumnCount);
                for (var j = 0; j < a.ColumnCount; j++)
                {
                    for (var k = 0; k < b.ColumnCount; k++)
                    {
                        var components = Array.AsReadOnly<ColumnComponent>([new(a, j), new(b, k)]);
                        _products.Add((columns.Count, _starts[left] + j, _starts[right] + k));
                        columns.Add(new(this, columns.Count, id, components, $"{a.Label(j)}:{b.Label(k)}"));
                    }
                }

                assignments.Add(
                    new(this, id, TermKind.Interaction, $"{a.Name}:{b.Name}", Array.AsReadOnly([a, b]),
                        Indices(start, count)));
            }
        }

        Terms = assignments.AsReadOnly();
        Columns = columns.AsReadOnly();

        static IReadOnlyList<int> Indices(int start, int count) => Array.AsReadOnly(Enumerable.Range(start, count).ToArray());
    }

    /// <summary>Gets the source predictors in registration order.</summary>
    public IReadOnlyList<DesignInput> Inputs { get; }
    /// <summary>Gets the intercept, if present, followed by terms in declaration order.</summary>
    public IReadOnlyList<Term> Terms { get; }
    /// <summary>Gets the numerical coefficient coordinates.</summary>
    public IReadOnlyList<DesignColumn> Columns { get; }
    /// <summary>Gets the number of coefficients.</summary>
    public int ColumnCount => Columns.Count;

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
        return new DesignSchema(inputs, intercept, terms);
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

        return Create(rowCount, Array.Empty<double[]>());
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

        Write(values[0].Length, values, destination, null);
    }

    private double[][] Read(IReadOnlyDataFrame data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (Inputs.Count == 0)
        {
            throw new InvalidOperationException("Supply the prediction row count for an intercept-only design.");
        }

        var values = new double[Inputs.Count][];
        for (var i = 0; i < Inputs.Count; i++)
        {
            values[i] = Inputs[i].Read(data);
            if (values[i].Length == 0 || values[i].Length != values[0].Length)
            {
                throw new ArgumentException($"Invalid row count for '{Inputs[i].Name}'.", nameof(data));
            }
        }

        return values;
    }

    internal DesignMatrix Create(int rows, IReadOnlyList<double[]> values)
    {
        var storage = new double[checked(rows * ColumnCount)];
        var missing = new List<MissingObservation>();
        Write(rows, values, new TensorSpan<double>(storage, [rows, ColumnCount]), missing);
        return new DesignMatrix(this, rows, storage, missing);
    }

    private void Write(int rows, IReadOnlyList<double[]> values, TensorSpan<double> destination,
        List<MissingObservation>? missing)
    {
        for (var row = 0; row < rows; row++)
        {
            if (Terms[0].Kind == TermKind.Intercept)
            {
                destination[row, 0] = 1;
            }

            for (var i = 0; i < Inputs.Count; i++)
            {
                var input = Inputs[i];
                var value = values[i][row];
                if (double.IsNaN(value))
                {
                    missing?.Add(new(input.Name, row));
                }

                for (var j = 0; j < input.ColumnCount; j++)
                {
                    var encoded = input.Encode(value, j);
                    if (double.IsInfinity(encoded))
                    {
                        throw new OverflowException($"Encoding '{input.Name}' overflowed at row {row}.");
                    }

                    destination[row, _starts[i] + j] = encoded;
                }
            }

            foreach (var product in _products)
            {
                var value = destination[row, product.Left] * destination[row, product.Right];
                if (double.IsInfinity(value))
                {
                    throw new OverflowException($"Interaction column {product.Index} overflowed at row {row}.");
                }

                destination[row, product.Index] = value;
            }
        }
    }
}
