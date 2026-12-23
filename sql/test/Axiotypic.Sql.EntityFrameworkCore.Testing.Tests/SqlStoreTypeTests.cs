// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.EntityFrameworkCore.Testing.Tests;

public class SqlStoreTypeTests
{
    [Theory]
    [InlineData("nvarchar(max)", "nvarchar(max)")]
    [InlineData("VARBINARY(MAX)", "varbinary(max)")]
    [InlineData("varchar(128)", "varchar(128)")]
    [InlineData("char", "char(1)")]
    [InlineData("decimal(18,2)", "decimal(18,2)")]
    [InlineData("numeric(5, 2)", "decimal(5,2)")]
    [InlineData("decimal", "decimal(18,0)")]
    [InlineData("decimal(9)", "decimal(9,0)")]
    [InlineData("datetime2", "datetime2(7)")]
    [InlineData("datetime2(0)", "datetime2(0)")]
    [InlineData("datetimeoffset(3)", "datetimeoffset(3)")]
    [InlineData("time", "time(7)")]
    [InlineData("float", "float")]
    [InlineData("float(53)", "float")]
    [InlineData("float(24)", "real")]
    [InlineData("real", "real")]
    [InlineData("timestamp", "rowversion")]
    [InlineData("rowversion", "rowversion")]
    [InlineData("vector(1024)", "vector(1024)")]
    [InlineData("sysname", "nvarchar(128)")]
    [InlineData("hierarchyid", "hierarchyid")]
    [InlineData("int", "int")]
    public void Parse_spells_out_SQL_Server_defaults(string storeType, string expected)
    {
        Assert.Equal(expected, SqlStoreType.Parse(storeType).ToString());
    }

    [Fact]
    public void Undeclared_and_declared_default_facets_are_equal()
    {
        Assert.Equal(SqlStoreType.Parse("datetime2(7)"), SqlStoreType.Parse("datetime2"));
        Assert.Equal(SqlStoreType.Parse("decimal(18,0)"), SqlStoreType.Parse("decimal"));
        Assert.Equal(SqlStoreType.Parse("varchar(1)"), SqlStoreType.Parse("varchar"));
    }

    [Fact]
    public void Families_are_classified()
    {
        var nvarchar = SqlStoreType.Parse("nvarchar(10)");
        var fixedBinary = SqlStoreType.Parse("binary(16)");

        Assert.True(nvarchar.IsString);
        Assert.True(nvarchar.IsUnicode);
        Assert.False(nvarchar.IsFixedLength);
        Assert.True(fixedBinary.IsBinary);
        Assert.True(fixedBinary.IsFixedLength);
        Assert.True(SqlStoreType.Parse("varchar(max)").IsMax);
    }

    [Theory]
    [InlineData("decimal(18")]
    [InlineData("varchar(abc)")]
    public void Parse_rejects_malformed_facets(string storeType)
    {
        _ = Assert.Throws<FormatException>(() => SqlStoreType.Parse(storeType));
    }
}
