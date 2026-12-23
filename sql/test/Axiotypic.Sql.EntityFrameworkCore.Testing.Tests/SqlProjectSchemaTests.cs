// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.IO.Compression;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Axiotypic.Sql.EntityFrameworkCore.Testing.Tests;

public class SqlProjectSchemaTests
{
    [Fact]
    public void Column_types_read_with_their_facets()
    {
        var schema = new ModelXmlBuilder()
            .Table("dbo.t",
                new TestColumn("text", "nvarchar") { IsMax = true },
                new TestColumn("code", "char") { Length = 2 },
                new TestColumn("amount", "numeric") { Precision = 9, Scale = 2 },
                new TestColumn("ratio", "float") { Precision = 24 },
                new TestColumn("embedding") { Dimension = 3 },
                new TestColumn("node", "sys.hierarchyid"),
                new TestColumn("login", "sys.sysname"))
            .Read();

        var columns = schema.Tables["dbo.t"].Columns;

        Assert.Equal("nvarchar(max)", columns["text"].Type.ToString());
        Assert.Equal("char(2)", columns["code"].Type.ToString());
        Assert.Equal("decimal(9,2)", columns["amount"].Type.ToString());
        Assert.Equal("real", columns["ratio"].Type.ToString());
        Assert.Equal("vector(3)", columns["embedding"].Type.ToString());
        Assert.Equal("hierarchyid", columns["node"].Type.ToString());
        Assert.Equal("nvarchar(128)", columns["login"].Type.ToString());
    }

    [Fact]
    public void An_omitted_time_scale_is_zero_because_the_default_is_written()
    {
        // datetime2 is serialized with Scale 7; a declared datetime2(0) has no Scale property.
        var columns = new ModelXmlBuilder()
            .Table("dbo.t",
                new TestColumn("undeclared", "datetime2") { Scale = 7 },
                new TestColumn("whole_seconds", "datetime2"))
            .Read()
            .Tables["dbo.t"].Columns;

        Assert.Equal("datetime2(7)", columns["undeclared"].Type.ToString());
        Assert.Equal("datetime2(0)", columns["whole_seconds"].Type.ToString());
    }

    [Fact]
    public void Column_flags_read()
    {
        var columns = new ModelXmlBuilder()
            .Table("dbo.t",
                new TestColumn("id") { IsIdentity = true },
                new TestColumn("note", "nvarchar") { Length = 10, IsNullable = true },
                new TestColumn("valid_from", "datetime2") { Scale = 7, IsGeneratedAlways = true },
                new TestColumn("total") { IsComputed = true })
            .Read()
            .Tables["dbo.t"].Columns;

        Assert.True(columns["id"].IsIdentity);
        Assert.False(columns["id"].IsNullable);
        Assert.True(columns["note"].IsNullable);
        Assert.True(columns["valid_from"].IsGeneratedAlways);
        Assert.True(columns["total"].IsComputed);
        Assert.Null(columns["total"].Type);
    }

    [Fact]
    public void Constraints_attach_to_their_tables()
    {
        var schema = new ModelXmlBuilder()
            .Table("sales.customer", new TestColumn("id"))
            .Table("sales.order", new TestColumn("id"), new TestColumn("line"), new TestColumn("customer_id"), new TestColumn("status"))
            .PrimaryKey("sales.order", "id", "line")
            .ForeignKey("sales.order", ["customer_id"], "sales.customer", ["id"], onDeleteAction: 2)
            .Default("sales.order", "status")
            .Read();

        var order = schema.Tables["sales.order"];

        Assert.Equal(["id", "line"], order.PrimaryKey);
        var foreignKey = Assert.Single(order.ForeignKeys);
        Assert.Equal(["customer_id"], foreignKey.Columns);
        Assert.Equal("sales.customer", foreignKey.PrincipalTable);
        Assert.Equal(["id"], foreignKey.PrincipalColumns);
        Assert.Equal(ReferentialAction.SetNull, foreignKey.OnDelete);
        Assert.True(order.Columns["status"].HasDefault);
        Assert.False(order.Columns["id"].HasDefault);
        Assert.Null(schema.Tables["sales.customer"].PrimaryKey);
    }

    [Theory]
    [InlineData(null, ReferentialAction.NoAction)]
    [InlineData(1, ReferentialAction.Cascade)]
    [InlineData(3, ReferentialAction.SetDefault)]
    public void Delete_actions_read(int? onDeleteAction, ReferentialAction expected)
    {
        var schema = new ModelXmlBuilder()
            .Table("dbo.p", new TestColumn("id"))
            .Table("dbo.d", new TestColumn("p_id"))
            .ForeignKey("dbo.d", ["p_id"], "dbo.p", ["id"], onDeleteAction)
            .Read();

        Assert.Equal(expected, Assert.Single(schema.Tables["dbo.d"].ForeignKeys).OnDelete);
    }

    [Theory]
    [InlineData("[rank] IS NOT NULL", true)]
    [InlineData("(rank is not null)", true)]
    [InlineData("rank is not null and rank > 0", true)]
    [InlineData("rank is not null and (rank >= 0 and rank <= 5)", true)]
    [InlineData("([rank] IS NOT NULL AND [rank]>(0))", true)]
    [InlineData("other > 0 and (rank is not null)", true)]
    [InlineData("rank is not null and rank between 1 and 4", true)]
    [InlineData("rank is not null and other <> 'or'", true)]
    [InlineData("(rank is not null and rank > 0) and other > 0", true)]
    [InlineData("other > 0 and ((rank > 0 and (rank is not null)) and rank < 9)", true)]
    [InlineData("(other <> ')' and rank is not null) and other > 0", true)]
    [InlineData("[other] IS NOT NULL", false)]
    [InlineData("rank is not null or other is not null", false)]
    [InlineData("rank is not null and other > 0 or other is null", false)]
    [InlineData("(rank is not null or other is null) and other > 0", false)]
    [InlineData("not rank is not null and other > 0", false)]
    [InlineData("not (rank is not null and rank > 0) and other > 0", false)]
    [InlineData("((rank is not null and rank > 0) or other is null) and other > 0", false)]
    [InlineData("(rank is not null and rank > 0) or other > 0", false)]
    [InlineData("other = 'x and rank is not null'", false)]
    // Another branch of a CASE lets NULL through.
    [InlineData("case when other = 1 and rank is not null and rank > 0 then 1 when other = 0 then 1 else 0 end = 1", false)]
    [InlineData("rank is not null and case when other = 1 and rank > 0 then 1 else 0 end = 1", true)]
    [InlineData("[a and b] = 1 and [rank] is not null", true)]
    [InlineData("\"rank\" is not null and other > 0", true)]
    public void A_not_null_test_makes_a_column_required_as_a_top_level_conjunct(string expression, bool required)
    {
        var rank = new ModelXmlBuilder()
            .Table("dbo.t", new TestColumn("rank") { IsNullable = true }, new TestColumn("other") { IsNullable = true })
            .Check("dbo.t", expression)
            .Read()
            .Tables["dbo.t"].Columns["rank"];

        Assert.Equal(required, rank.HasNotNullCheck);
        Assert.Equal(!required, rank.AcceptsNull);
    }

    [Theory]
    [InlineData("[first name] is not null", "first name")]
    [InlineData("([first name] is not null)", "first name")]
    [InlineData("[first name]is not null and [other] = 1", "first name")]
    [InlineData("[a]](b] is not null", "a](b")]
    [InlineData("\"a\"\"b\" is not null", "a\"b")]
    public void A_not_null_test_of_a_quoted_name_is_read(string expression, string column) =>
        Assert.Equal([column], SqlProjectSchema.NotNullCheckColumns(expression));

    [Fact]
    public void A_column_of_an_alias_type_has_the_type_that_the_alias_stands_for()
    {
        var contact = new ModelXmlBuilder()
            .AliasType("dbo.email", new TestColumn("", "varchar") { Length = 320 })
            .AliasType("dbo.body", new TestColumn("", "nvarchar") { IsMax = true })
            // The model writes no scale of 0.
            .AliasType("shop.at", new TestColumn("", "datetime2"))
            .Table("dbo.contact", new TestColumn("mail", "dbo.email"), new TestColumn("text", "dbo.body") { IsNullable = true }, new TestColumn("sent", "shop.at"))
            .Read()
            .Tables["dbo.contact"];

        Assert.Equal(["varchar(320)", "nvarchar(max)", "datetime2(0)"], contact.Columns.Values.Select(column => $"{column.Type}"));
        Assert.Equal([false, true, false], contact.Columns.Values.Select(column => column.AcceptsNull));
    }

    [Fact]
    public void Views_read_with_their_columns()
    {
        var view = new ModelXmlBuilder()
            .View("sales.order_summary", "id", "title")
            .Read()
            .Tables["sales.order_summary"];

        Assert.True(view.IsView);
        Assert.Equal(["id", "title"], view.Columns.Keys);
    }

    [Fact]
    public void Loads_from_a_package()
    {
        using var dacpac = new ModelXmlBuilder().Table("dbo.t", new TestColumn("id")).ToDacpac();

        var schema = SqlProjectSchema.Load(dacpac);

        Assert.Contains("dbo.t", schema.Tables.Keys);
    }

    [Fact]
    public void A_package_without_a_model_fails()
    {
        using var dacpac = new MemoryStream();

        using (var archive = new ZipArchive(dacpac, ZipArchiveMode.Create, leaveOpen: true))
        {
            _ = archive.CreateEntry("Origin.xml");
        }

        dacpac.Position = 0;

        _ = Assert.Throws<InvalidDataException>(() => SqlProjectSchema.Load(dacpac));
    }

    [Fact]
    public void A_column_the_reader_does_not_know_fails_rather_than_being_left_out()
    {
        var model = new ModelXmlBuilder().Table("dbo.t", new TestColumn("a")).ToDocument();
        model.Descendants().Single(e => (string?)e.Attribute("Type") == "SqlSimpleColumn").SetAttributeValue("Type", "SqlLedgerColumn");

        var exception = Assert.Throws<InvalidDataException>(() => SqlProjectSchema.Read(model));

        Assert.Contains("SqlLedgerColumn", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_table_and_a_column_set_read_as_a_table_and_an_xml_column()
    {
        var schema = new ModelXmlBuilder()
            .FileTable("dbo.docs", new TestColumn("stream_id", "uniqueidentifier"), new TestColumn("parent_path_locator") { IsComputed = true })
            .Default("dbo.docs", "stream_id")
            .Table("dbo.sparse", new TestColumn("id"), new TestColumn("all_values") { IsColumnSet = true })
            .Read();

        Assert.True(schema.Tables["dbo.docs"].Columns["stream_id"].HasDefault);
        Assert.Null(schema.Tables["dbo.docs"].Columns["parent_path_locator"].Type);
        var columnSet = schema.Tables["dbo.sparse"].Columns["all_values"];
        Assert.Equal(("xml", true), (columnSet.Type?.ToString(), columnSet.IsNullable));
    }

    [Fact]
    public void Constraints_on_the_table_that_a_function_returns_are_left_out()
    {
        var schema = new ModelXmlBuilder()
            .Function("dbo.f", new TestColumn("id"))
            .PrimaryKey("dbo.f", "id")
            .Default("dbo.f", "id")
            .Check("dbo.f", "id is not null")
            .Table("dbo.t", new TestColumn("id"))
            .PrimaryKey("dbo.t", "id")
            .Read();

        Assert.Equal(["dbo.t"], schema.Tables.Keys);
        Assert.Equal(["id"], schema.Tables["dbo.t"].PrimaryKey);
    }

    [Fact]
    public void A_constraint_on_an_undeclared_table_fails()
    {
        var builder = new ModelXmlBuilder().Default("dbo.missing", "a");

        _ = Assert.Throws<InvalidDataException>(builder.Read);
    }

    [Theory]
    [InlineData("[dbo].[orders].[id]", new[] { "dbo", "orders", "id" })]
    [InlineData("[dbo].[a]]b]", new[] { "dbo", "a]b" })]
    [InlineData("[dbo].[a.b]", new[] { "dbo", "a.b" })]
    public void Names_split_into_their_parts(string name, string[] expected)
    {
        Assert.Equal(expected, SqlProjectSchema.ParseName(name));
    }

    [Theory]
    [InlineData("dbo.orders")]
    [InlineData("[dbo].[orders")]
    [InlineData("[dbo][orders]")]
    public void Malformed_names_fail(string name)
    {
        _ = Assert.Throws<InvalidDataException>(() => SqlProjectSchema.ParseName(name));
    }
}
