// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Data;

internal sealed record FieldRules<T>(ColumnRef<T> Column, bool AllowsNull, T Missing,
    string? SourceName = null, int? Ordinal = null, ReadOnlyCategorySet<T>? Categories = null) where T : IEquatable<T>;

internal interface IReaderField
{
    string? SourceName { get; }
    int? Ordinal { get; }
    string ExpectedInput { get; }
    ReaderColumn? TryBind(int ordinal, Type sourceType, int maxFieldLength);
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
    int? IReaderField.Ordinal => _rules.Ordinal;
    string IReaderField.ExpectedInput => _allowScalar && FieldTypes.For<T>().Scalar is { } scalar
        ? $"{typeof(TSource)} or {scalar}"
        : typeof(TSource).ToString();

    /// <summary>Reads a provider column by exact name, replacing any previous source binding.</summary>
    public ImportField<TSource, T> From(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new(_rules with { SourceName = name, Ordinal = null }, _convert, _allowScalar);
    }

    /// <summary>Reads a provider column by zero-based position, replacing any previous source binding.</summary>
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
    /// <remarks>Format and overflow exceptions from this delegate reject the field. Other exceptions stop the read.</remarks>
    public ImportField<TInput, T> ConvertFrom<TInput>(Func<TInput, T> convert)
    {
        ArgumentNullException.ThrowIfNull(convert);
        return new(_rules, convert, allowScalar: false);
    }

    internal override bool Accepts(IReadOnlySeries series) => _rules.Column.Accepts(series);

    internal FieldInput<TSource, T> CreateInput(int maxFieldLength) => new(new(_rules, null, maxFieldLength), _convert);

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
