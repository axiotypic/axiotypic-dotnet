// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// The built-in type of a column, in one spelling for each: <c>decimal</c> for <c>numeric</c>, and <c>real</c> for
/// <c>float(24)</c>.
/// </summary>
/// <param name="Name">The type's name in lower case. A CLR type's name has no schema.</param>
/// <param name="Length">The characters or bytes of a type that has a length, or <see cref="Max"/>.</param>
/// <param name="Precision">The digits of a <c>decimal</c>.</param>
/// <param name="Scale">The digits after the point of a <c>decimal</c>, or of the seconds.</param>
internal sealed record SqlColumnType(string Name, int Length = 0, int Precision = 0, int Scale = 0)
{
    /// <summary>The <see cref="Length"/> of a type written with <c>max</c>.</summary>
    public const int Max = -1;

    private const int DefaultTimeScale = 7;

    /// <summary>Reads a row of <c>sys.columns</c>, whose maximum length counts bytes.</summary>
    public static SqlColumnType FromCatalog(string name, int maximumLength, int precision, int scale) =>
        Create(name, maximumLength is Max || name is not ("nchar" or "nvarchar") ? maximumLength : maximumLength / 2, precision, scale);

    /// <summary>The type that a column definition gives a column, or the one that its alias type stands for.</summary>
    public static SqlColumnType FromScript(DataTypeReference type, IReadOnlyDictionary<string, SqlColumnType> aliasTypes)
    {
        var parameters = (type as ParameterizedDataTypeReference)?.Parameters ?? [];
        int? Number(int index) => parameters.Count > index && int.TryParse(parameters[index].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
        if (type is SqlDataTypeReference { SqlDataTypeOption: var option })
        {
            return FromFacets(option.ToString(), parameters is [MaxLiteral] ? Max : Number(0), Number(0), Number(1), scaleComesFirst: true);
        }

        var name = type.Name.BaseIdentifier.Value;
        var schema = type.Name.SchemaIdentifier?.Value;
        return aliasTypes.TryGetValue(SqlModelName.Format([schema ?? "dbo", name]), out var alias) ? alias
            : name.Equals("sysname", StringComparison.OrdinalIgnoreCase) && schema?.Equals("sys", StringComparison.OrdinalIgnoreCase) is not false ? new SqlColumnType("nvarchar", 128)
            : new SqlColumnType(name.ToLowerInvariant());
    }

    /// <summary>A type by the numbers that it is declared with, each of which has a default.</summary>
    /// <param name="name">The type's name.</param>
    /// <param name="length">The length.</param>
    /// <param name="precision">The precision.</param>
    /// <param name="scale">The scale.</param>
    /// <param name="scaleComesFirst">Whether a time's scale is in <paramref name="precision"/>, as it is where the type is written.</param>
    public static SqlColumnType FromFacets(string name, int? length, int? precision, int? scale, bool scaleComesFirst = false)
    {
        name = name.ToLowerInvariant();
        return name switch
        {
            "decimal" or "numeric" => Create(name, 0, precision ?? 18, scale ?? 0),
            "time" or "datetime2" or "datetimeoffset" => Create(name, 0, 0, (scaleComesFirst ? precision : scale) ?? DefaultTimeScale),
            "float" => Create(name, 0, precision ?? 53, 0),
            _ => Create(name, length ?? 1, 0, 0),
        };
    }

    /// <summary>
    /// Whether every value of the other type can become one of this type and stay the same. A shorter length, fewer
    /// digits or another kind of type can lose part of a value, or make SQL Server refuse it.
    /// </summary>
    public bool Holds(SqlColumnType other) => this == other || (other.Name, Name) switch
    {
        ("char" or "varchar", "char" or "varchar" or "nchar" or "nvarchar") or ("nchar" or "nvarchar", "nchar" or "nvarchar") => IsAsLongAs(other.Length),
        // UTF-8 takes up to three bytes for a UTF-16 unit. The collation check covers any other code page.
        ("nchar" or "nvarchar", "char" or "varchar") => Length is Max || (other.Length is not Max && Length >= 3 * other.Length),
        // A fixed length adds zeros, and nothing then says how long the value was.
        ("binary" or "varbinary", "varbinary") or ("binary", "binary") => IsAsLongAs(other.Length),
        ("text" or "ntext", "varchar" or "nvarchar") or ("image", "varbinary") => Length is Max,
        ("uniqueidentifier", "char" or "varchar" or "nchar" or "nvarchar") => IsAsLongAs(36),
        (_, "char" or "varchar" or "nchar" or "nvarchar") when IntegerDigits(other.Name) is { } digits => IsAsLongAs(other.Name is "bit" or "tinyint" ? digits : digits + 1),
        (_, "smallint" or "int" or "bigint" or "tinyint") when IntegerDigits(other.Name) is { } digits => digits < IntegerDigits(Name),
        (_, "decimal") when IntegerDigits(other.Name) is { } digits => Precision - Scale >= digits,
        ("bit" or "tinyint" or "smallint" or "int", "float" or "money") or ("bit" or "tinyint" or "smallint", "real" or "smallmoney") => true,
        ("decimal", "decimal") => Scale >= other.Scale && Precision - Scale >= other.Precision - other.Scale,
        ("money", "decimal") => Scale >= 4 && Precision - Scale >= 15,
        ("smallmoney", "decimal") => Scale >= 4 && Precision - Scale >= 6,
        ("smallmoney", "money") or ("real", "float") => true,
        ("date", "datetime2" or "datetimeoffset") or ("smalldatetime", "datetime" or "datetime2" or "datetimeoffset") => true,
        ("datetime", "datetime2" or "datetimeoffset") => Scale >= 3,
        ("time", "time") or ("datetime2", "datetime2" or "datetimeoffset") or ("datetimeoffset", "datetimeoffset") => Scale >= other.Scale,
        _ => false,
    };

    /// <inheritdoc/>
    public override string ToString() => Name switch
    {
        "char" or "varchar" or "nchar" or "nvarchar" or "binary" or "varbinary" => Length is Max ? $"{Name}(max)" : string.Create(CultureInfo.InvariantCulture, $"{Name}({Length})"),
        "decimal" => string.Create(CultureInfo.InvariantCulture, $"{Name}({Precision},{Scale})"),
        "time" or "datetime2" or "datetimeoffset" => string.Create(CultureInfo.InvariantCulture, $"{Name}({Scale})"),
        _ => Name,
    };

    // Keeps only what tells two types of the name apart.
    private static SqlColumnType Create(string name, int length, int precision, int scale) => name.ToLowerInvariant() switch
    {
        "decimal" or "numeric" => new SqlColumnType("decimal", 0, precision, scale),
        "float" => new SqlColumnType(precision <= 24 ? "real" : "float"),
        "rowversion" => new SqlColumnType("timestamp"),
        ("time" or "datetime2" or "datetimeoffset") and var time => new SqlColumnType(time, 0, 0, scale),
        ("char" or "varchar" or "nchar" or "nvarchar" or "binary" or "varbinary") and var sized => new SqlColumnType(sized, length),
        var other => new SqlColumnType(other),
    };

    // The digits of the type's largest value.
    private static int? IntegerDigits(string name) => name switch
    {
        "bit" => 1,
        "tinyint" => 3,
        "smallint" => 5,
        "int" => 10,
        "bigint" => 19,
        _ => null,
    };

    private bool IsAsLongAs(int length) => Length is Max || (length is not Max && Length >= length);
}
