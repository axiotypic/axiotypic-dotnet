// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Sql.EntityFrameworkCore.Testing;

/// <summary>
/// A column's SQL Server type with every facet SQL Server would default spelled out, so that EF Core's
/// store type and a SQL project's declaration compare as values.
/// </summary>
/// <param name="Name">The lower-case base type name, with aliases resolved: <c>numeric</c> is
/// <c>decimal</c>, <c>timestamp</c> is <c>rowversion</c>, and <c>float(24)</c> or less is <c>real</c>.</param>
/// <param name="Length">The length of a string or binary type (<see cref="Max"/> for <c>(max)</c>), or
/// the dimension of a vector; otherwise <see langword="null"/>.</param>
/// <param name="Precision">The precision of a decimal; otherwise <see langword="null"/>.</param>
/// <param name="Scale">The scale of a decimal, or the fractional-second precision of <c>datetime2</c>,
/// <c>datetimeoffset</c> or <c>time</c>; otherwise <see langword="null"/>.</param>
internal readonly record struct SqlStoreType(string Name, int? Length = null, int? Precision = null, int? Scale = null)
{
    /// <summary>The <see cref="Length"/> of a <c>(max)</c> type.</summary>
    public const int Max = -1;

    /// <summary>Gets a value indicating whether this is <c>char</c>, <c>varchar</c>, <c>nchar</c> or <c>nvarchar</c>.</summary>
    public bool IsString => Name is "char" or "varchar" or "nchar" or "nvarchar";

    /// <summary>Gets a value indicating whether this is <c>binary</c> or <c>varbinary</c>.</summary>
    public bool IsBinary => Name is "binary" or "varbinary";

    /// <summary>Gets a value indicating whether this is <c>nchar</c> or <c>nvarchar</c>.</summary>
    public bool IsUnicode => Name is "nchar" or "nvarchar";

    /// <summary>Gets a value indicating whether this is <c>char</c>, <c>nchar</c> or <c>binary</c>.</summary>
    public bool IsFixedLength => Name is "char" or "nchar" or "binary";

    /// <summary>Gets a value indicating whether this is a <c>(max)</c> type.</summary>
    public bool IsMax => Length == Max;

    /// <summary>
    /// Creates a type from its declared facets, applying SQL Server's defaults to those not declared.
    /// </summary>
    /// <param name="name">The base type name, in any case.</param>
    /// <param name="length">The declared length or vector dimension, or <see langword="null"/> or 0 if none.</param>
    /// <param name="isMax">Whether the type is declared <c>(max)</c>.</param>
    /// <param name="precision">The declared precision, or <see langword="null"/> or 0 if none.</param>
    /// <param name="scale">The declared scale or fractional-second precision, or <see langword="null"/> if none.</param>
    /// <returns>The type.</returns>
    public static SqlStoreType Create(string name, int? length, bool isMax, int? precision, int? scale)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        name = name.Trim().ToLowerInvariant() switch
        {
            "numeric" => "decimal",
            "timestamp" => "rowversion",
            "double precision" => "float",
            var other => other,
        };

        switch (name)
        {
            case "char" or "varchar" or "nchar" or "nvarchar" or "binary" or "varbinary":
                return new(name, isMax ? Max : length is null or 0 ? 1 : length);
            case "decimal":
                return new(name, Precision: precision is null or 0 ? 18 : precision, Scale: scale ?? 0);
            case "datetime2" or "datetimeoffset" or "time":
                return new(name, Scale: scale ?? 7);
            case "float":
                return precision is > 0 and <= 24 ? new("real") : new("float");
            case "vector":
                return new(name, length);
            case "sysname":
                return new("nvarchar", 128);
            default:
                return new(name);
        }
    }

    /// <summary>
    /// Parses a store type as EF Core spells it, such as <c>nvarchar(max)</c> or <c>decimal(18,2)</c>.
    /// </summary>
    /// <param name="storeType">The store type.</param>
    /// <returns>The type.</returns>
    /// <exception cref="FormatException"><paramref name="storeType"/> has an unclosed or non-numeric facet.</exception>
    public static SqlStoreType Parse(string storeType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storeType);

        var open = storeType.IndexOf('(', StringComparison.Ordinal);

        if (open < 0)
        {
            return Create(storeType, length: null, isMax: false, precision: null, scale: null);
        }

        var close = storeType.LastIndexOf(')', StringComparison.Ordinal);

        if (close < open)
        {
            throw new FormatException($"The store type '{storeType}' has an unclosed facet list.");
        }

        var name = storeType[..open];
        var facets = storeType[(open + 1)..close].Split(',', StringSplitOptions.TrimEntries);

        if (facets[0].Equals("max", StringComparison.OrdinalIgnoreCase))
        {
            return Create(name, length: null, isMax: true, precision: null, scale: null);
        }

        var first = ParseFacet(storeType, facets[0]);

        return name.Trim().ToLowerInvariant() switch
        {
            "decimal" or "numeric" => Create(name, null, false, first, facets.Length > 1 ? ParseFacet(storeType, facets[1]) : null),
            "datetime2" or "datetimeoffset" or "time" => Create(name, null, false, null, first),
            "float" => Create(name, null, false, first, null),
            _ => Create(name, first, false, null, null),
        };
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (Precision is { } precision)
        {
            return $"{Name}({precision},{Scale})";
        }

        if (Scale is { } scale)
        {
            return $"{Name}({scale})";
        }

        return Length switch
        {
            Max => $"{Name}(max)",
            { } length => $"{Name}({length})",
            _ => Name,
        };
    }

    private static int ParseFacet(string storeType, string facet)
    {
        return int.TryParse(facet, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new FormatException($"The store type '{storeType}' has a non-numeric facet '{facet}'.");
    }
}
