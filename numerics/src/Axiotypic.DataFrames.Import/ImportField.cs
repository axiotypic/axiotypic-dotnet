// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Import;

internal sealed record FieldRules<T>(ColumnRef<T> Column, bool AllowsNull, T Missing,
    string? SourceName = null, int? Ordinal = null, ReadOnlyCategorySet<T>? Categories = null) where T : IEquatable<T>;

internal interface IReaderField
{
    TResult Accept<TResult>(IFieldVisitor<TResult> visitor);
    string? SourceName { get; }
    int? Ordinal { get; }
    string ExpectedInput { get; }
    ReaderColumn? TryBind(int ordinal, Type sourceType, int maxFieldLength);
}

// Adapters can bind a typed parser or writer once without reconstructing a generic type at runtime.
internal interface IFieldVisitor<out TResult>
{
    TResult Visit<TSource, T>(ImportField<TSource, T> field) where T : IEquatable<T>;
}

/// <summary>An immutable source binding and validation rules for a column of type <typeparamref name="T"/>.</summary>
/// <remarks>A record selector supplies the input in place of a reader name or ordinal.</remarks>
public sealed class ImportField<TSource, T> : ColumnRef, IReaderField where T : IEquatable<T>
{
    private readonly FieldRules<T> _rules;
    private readonly Func<TSource, T> _convert;
    private readonly bool _allowScalar;

    internal ImportField(FieldRules<T> rules, Func<TSource, T> convert, bool allowScalar)
        : base(rules.Column.Name, typeof(T))
    {
        _rules = rules;
        _convert = convert;
        _allowScalar = allowScalar;
    }

    string? IReaderField.SourceName => _rules.SourceName;
    TResult IReaderField.Accept<TResult>(IFieldVisitor<TResult> visitor) => visitor.Visit(this);
    internal FieldRules<T> Rules => _rules;
    internal bool HasConversion => !_allowScalar;
    int? IReaderField.Ordinal => _rules.Ordinal;
    string IReaderField.ExpectedInput => _allowScalar && FieldTypes.For<T>().Scalar is { } scalar
        ? $"{typeof(TSource)} or {scalar}"
        : typeof(TSource).ToString();

    /// <summary>Reads an input column by exact name, replacing any previous source binding.</summary>
    public ImportField<TSource, T> From(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new(_rules with { SourceName = name, Ordinal = null }, _convert, _allowScalar);
    }

    /// <summary>Reads an input column by zero-based position, replacing any previous source binding.</summary>
    public ImportField<TSource, T> From(int ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        return new(_rules with { SourceName = null, Ordinal = ordinal }, _convert, _allowScalar);
    }

    /// <summary>Substitutes this destination value for null without invoking the converter.</summary>
    public ImportField<TSource, T> NullAs(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(_rules with { AllowsNull = true, Missing = value }, _convert, _allowScalar);
    }

    /// <summary>Copies the category set, including its order and unused levels. Missing values need no category.</summary>
    public ImportField<TSource, T> WithCategories(ReadOnlyCategorySet<T> categories)
    {
        ArgumentNullException.ThrowIfNull(categories);
        return new(_rules with { Categories = categories.Copy() }, _convert, _allowScalar);
    }

    /// <summary>Replaces the conversion. The reader or selector must supply exactly <typeparamref name="TInput"/>.</summary>
    /// <remarks>
    /// <see cref="FormatException"/> and <see cref="OverflowException"/> from the converter reject the field.
    /// For a <see cref="Numerics.NaInt{T}"/> column, <see cref="ArgumentOutOfRangeException"/> also rejects the field.
    /// Other exceptions stop the read.
    /// </remarks>
    public ImportField<TInput, T> ConvertFrom<TInput>(Func<TInput, T> convert)
    {
        ArgumentNullException.ThrowIfNull(convert);
        return new(_rules, convert, allowScalar: false);
    }

    internal override ColumnRef Destination => _rules.Column;

    internal override bool Accepts(IReadOnlySeries series) => Destination.Accepts(series);

    internal FieldInput<TSource, T> CreateInput(int maxFieldLength, int? ordinal = null) => new(new(_rules, ordinal, maxFieldLength), _convert);

    ReaderColumn? IReaderField.TryBind(int ordinal, Type sourceType, int maxFieldLength)
    {
        var buffer = new ColumnBuffer<T>(_rules, ordinal, maxFieldLength);
        if (sourceType == typeof(TSource))
        {
            return new ReaderColumn<TSource, T>(ordinal, new(buffer, _convert));
        }

        var type = FieldTypes.For<T>();
        if (_allowScalar && type.Scalar == sourceType)
        {
            return type.BindScalar!(ordinal, buffer);
        }

        return null;
    }
}
