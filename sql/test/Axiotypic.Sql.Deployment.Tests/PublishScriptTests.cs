// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>What the gates read out of a publish script, as sqlpackage writes one.</summary>
public sealed class PublishScriptTests
{
    private static readonly Dictionary<string, SqlColumnType> s_aliases = new(StringComparer.OrdinalIgnoreCase) { ["[dbo].[email]"] = new("varchar", 320), ["[dbo].[quantity]"] = new("int") };

    [Theory]
    [InlineData("alter table [dbo].[gizmo] alter column [name] varchar(20) not null;", "[dbo].[gizmo].[name]")]
    [InlineData("execute sp_rename @objname = N'[dbo].[widget]', @newname = N'gizmo', @objtype = N'OBJECT';\ngo\nalter table [dbo].[gizmo] alter column [name] varchar(20) not null;", "[dbo].[widget].[name]", "[dbo].[gizmo].[name]")]
    [InlineData("execute sp_rename N'[dbo].[widget].[name]', N'label', N'COLUMN';\ngo\nalter table [dbo].[widget] alter column [label] varchar(20) not null;", "[dbo].[widget].[name]", "[dbo].[widget].[label]")]
    // The rebuild prefix identifies a temporary table. A column with that prefix can be renamed normally.
    [InlineData("execute sp_rename N'[dbo].[widget].[tmp_ms_xx_note]', N'label', N'COLUMN';\ngo\nalter table [dbo].[widget] alter column [label] varchar(20) not null;", "[dbo].[widget].[tmp_ms_xx_note]", "[dbo].[widget].[label]")]
    [InlineData("alter schema [shop] transfer [dbo].[widget];\ngo\nalter table [shop].[widget] alter column [name] varchar(20) not null;", "[dbo].[widget].[name]", "[shop].[widget].[name]")]
    // An index or a type can have the name of a column or a table, and the script renames that one instead.
    [InlineData("execute sp_rename N'[dbo].[widget].[name]', N'label', N'INDEX';\ngo\nalter table [dbo].[widget] alter column [label] varchar(20) not null;", "[dbo].[widget].[label]")]
    [InlineData("execute sp_rename @newname = N'gizmo', @objtype = N'USERDATATYPE', @objname = N'[dbo].[widget]';\ngo\nalter table [dbo].[gizmo] alter column [name] varchar(20) not null;", "[dbo].[gizmo].[name]")]
    [InlineData("execute sp_rename N'[dbo].[widget].[name]', N'label', 'column';\ngo\nalter table [dbo].[widget] alter column [label] varchar(20) not null;", "[dbo].[widget].[name]", "[dbo].[widget].[label]")]
    // A column renamed before its table, and two names that change places.
    [InlineData("execute sp_rename N'[dbo].[widget].[name]', N'label', N'COLUMN';\nexecute sp_rename N'[dbo].[widget]', N'gizmo';\nalter table [dbo].[gizmo] alter column [label] varchar(20) not null;", "[dbo].[widget].[name]", "[dbo].[gizmo].[label]")]
    [InlineData("execute sp_rename N'[dbo].[a]', N'c';\nexecute sp_rename N'[dbo].[b]', N'a';\nexecute sp_rename N'[dbo].[c]', N'b';\nalter table [dbo].[b] alter column [name] varchar(20) not null;", "[dbo].[a].[name]", "[dbo].[b].[name]")]
    // A rebuild, whose own renames give the new table the old one's name.
    [InlineData("execute sp_rename N'[dbo].[widget]', N'gizmo';\ngo\ncreate table [dbo].[tmp_ms_xx_gizmo] ([name] varchar(20) not null);\ndrop table [dbo].[gizmo];\nexecute sp_rename N'[dbo].[tmp_ms_xx_gizmo]', N'gizmo';", "[dbo].[widget].[name]", "[dbo].[gizmo].[name]")]
    public void A_written_column_is_looked_up_by_the_name_that_the_database_has(string script, params string[] expected)
    {
        var columns = ScriptColumns.Read(script, s_aliases);
        var character = Assert.Single(columns.Characters);
        var required = Assert.Single(columns.NotNullWrites);
        var type = Assert.Single(columns.Types);

        Assert.Equal(expected, character.InDatabase.Select(Format));
        Assert.Equal(expected, required.InDatabase.Select(Format));
        Assert.Equal(expected, type.InDatabase.Select(Format));
    }

    [Fact]
    public void A_column_of_an_alias_of_a_character_type_is_a_character_column()
    {
        var columns = ScriptColumns.Read("create table [dbo].[contact] ([mail] [dbo].[email] null, [amount] [dbo].[quantity] null, [name] [sysname] null, [place] [geography] null);", s_aliases);

        Assert.Equal(["mail", "name"], columns.Characters.Select(column => column.Column));
    }

    [Theory]
    // Every value of the first type is one of the second.
    [InlineData("varchar(20)", "varchar(21)", true)]
    [InlineData("varchar(20)", "varchar(max)", true)]
    [InlineData("nvarchar(20)", "varchar(60)", true)]
    [InlineData("[sys].[sysname]", "nvarchar(128)", true)]
    [InlineData("[dbo].[email]", "varchar(320)", true)]
    [InlineData("numeric", "decimal(18, 0)", true)]
    [InlineData("int", "decimal(12, 2)", true)]
    [InlineData("int", "varchar(11)", true)]
    [InlineData("tinyint", "smallint", true)]
    [InlineData("money", "decimal(19, 4)", true)]
    [InlineData("float(24)", "real", true)]
    [InlineData("real", "float", true)]
    [InlineData("date", "datetime2(0)", true)]
    [InlineData("datetime", "datetime2(3)", true)]
    [InlineData("time(3)", "time", true)]
    [InlineData("rowversion", "timestamp", true)]
    [InlineData("geography", "[sys].[geography]", true)]
    // Each of these cuts, rounds or refuses some value.
    [InlineData("varchar(21)", "varchar(20)", false)]
    [InlineData("varchar(max)", "varchar(8000)", false)]
    [InlineData("nvarchar(20)", "varchar(59)", false)]
    [InlineData("decimal(9, 4)", "decimal(9, 2)", false)]
    [InlineData("decimal(9, 2)", "decimal(9, 4)", false)]
    [InlineData("money", "decimal(19, 2)", false)]
    [InlineData("int", "decimal(9, 0)", false)]
    [InlineData("int", "varchar(10)", false)]
    [InlineData("bigint", "int", false)]
    [InlineData("int", "real", false)]
    [InlineData("float", "real", false)]
    [InlineData("datetime2", "date", false)]
    [InlineData("datetime2", "datetime", false)]
    [InlineData("datetime", "datetime2(0)", false)]
    [InlineData("datetimeoffset", "datetime2", false)]
    [InlineData("time", "time(0)", false)]
    [InlineData("binary(8)", "varbinary(4)", false)]
    [InlineData("varbinary(4)", "binary(8)", false)]
    [InlineData("uniqueidentifier", "char(35)", false)]
    [InlineData("varchar(20)", "int", false)]
    [InlineData("geography", "geometry", false)]
    public void A_type_holds_another_only_if_it_keeps_each_value(string from, string to, bool holds)
    {
        var types = ScriptColumns.Read($"alter table [dbo].[widget] alter column [a] {from};\ngo\nalter table [dbo].[widget] alter column [b] {to};", s_aliases).Types;

        Assert.Equal(holds, types[1].Type.Holds(types[0].Type));
    }

    [Fact]
    public async Task An_alias_type_without_a_scale_has_the_one_that_a_publish_gives_it()
    {
        using var directory = new TestDirectory();
        static string Alias(string name, string type, string facets) =>
            $"<Element Type=\"SqlUserDefinedDataType\" Name=\"[dbo].[{name}]\">{facets}<Relationship Name=\"Type\"><Entry><References ExternalSource=\"BuiltIns\" Name=\"[{type}]\" /></Entry></Relationship></Element>";
        var dacpac = await Dacpac.OpenAsync(
            await DacpacFile.WriteAsync(
                directory.FullName,
                Alias("at", "datetime2", "") + Alias("email", "varchar", "<Property Name=\"Length\" Value=\"320\" />") + Alias("body", "nvarchar", "<Property Name=\"IsMax\" Value=\"True\" />")),
            TestContext.Current.CancellationToken);

        var types = dacpac.AliasTypes();

        Assert.Equal(("datetime2(0)", "varchar(320)", "nvarchar(max)"), ($"{types["[dbo].[at]"]}", $"{types["[dbo].[EMAIL]"]}", $"{types["[dbo].[body]"]}"));
    }

    [Fact]
    public void A_type_is_read_from_the_script_where_a_table_that_exists_gets_it()
    {
        const string Script = """
            create table [dbo].[gizmo] ([size] int null);
            alter table [dbo].[widget] alter column [size] bigint null;
            alter table [dbo].[widget] alter column [note] add sparse;
            create table [dbo].[tmp_ms_xx_gadget] ([size] numeric(9, 2) null, [area] as [size] * [size]);
            """;

        Assert.Equal(
            ["[dbo].[widget] size bigint", "[dbo].[gadget] size decimal(9,2)"],
            ScriptColumns.Read(Script, s_aliases).Types.Select(write => $"{write.Object} {write.Column} {write.Type}"));
    }

    [Fact]
    public void A_file_table_has_no_columns_to_check()
    {
        const string Script = "create table [dbo].[docs] as filetable;\ngo\ncreate table [dbo].[widget] ([name] varchar(20) not null);";

        var columns = ScriptColumns.Read(Script, s_aliases);

        Assert.Equal("[dbo].[widget]", Assert.Single(columns.Characters).Object);
        Assert.Empty(columns.NotNullWrites);
    }

    [Theory]
    [InlineData("[version] timestamp")]
    [InlineData("[data] xml")]
    [InlineData("[data] xml(document [dbo].[schema])")]
    [InlineData("[data] vector(4)")]
    [InlineData("[data] json")]
    public void A_noncharacter_column_does_not_hide_the_next_character_column(string declaration)
    {
        var columns = ScriptColumns.Read($"create table dbo.widget ({declaration}, [name] varchar(20));", s_aliases);

        Assert.Equal("name", Assert.Single(columns.Characters).Column);
    }

    private static string Format(ColumnName name) => SqlModelName.Format([name.Schema, name.Table, name.Column]);
}
