// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>What the gates read out of a publish script, as sqlpackage writes one.</summary>
public sealed class PublishScriptTests
{
    private static readonly Dictionary<string, string> s_aliases = new(StringComparer.OrdinalIgnoreCase) { ["[dbo].[email]"] = "varchar", ["[dbo].[quantity]"] = "int" };

    [Theory]
    [InlineData("alter table [dbo].[gizmo] alter column [name] varchar(20) not null;", "[dbo].[gizmo].[name]")]
    [InlineData("execute sp_rename @objname = N'[dbo].[widget]', @newname = N'gizmo', @objtype = N'OBJECT';\ngo\nalter table [dbo].[gizmo] alter column [name] varchar(20) not null;", "[dbo].[widget].[name]", "[dbo].[gizmo].[name]")]
    [InlineData("execute sp_rename N'[dbo].[widget].[name]', N'label', N'COLUMN';\ngo\nalter table [dbo].[widget] alter column [label] varchar(20) not null;", "[dbo].[widget].[name]", "[dbo].[widget].[label]")]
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
        var character = Assert.Single(Collation.WrittenColumns(script, s_aliases));
        var required = Assert.Single(NullabilityChanges.NotNullWrites(script));

        Assert.Equal(expected, character.InDatabase.Select(Format));
        Assert.Equal(expected, required.InDatabase.Select(Format));
    }

    [Fact]
    public void A_column_of_an_alias_of_a_character_type_is_a_character_column()
    {
        var columns = Collation.WrittenColumns("create table [dbo].[contact] ([mail] [dbo].[email] null, [amount] [dbo].[quantity] null, [name] [sysname] null, [place] [geography] null);", s_aliases);

        Assert.Equal(["mail", "name"], columns.Select(column => column.Column));
    }

    [Fact]
    public void A_file_table_has_no_columns_to_check()
    {
        const string Script = "create table [dbo].[docs] as filetable;\ngo\ncreate table [dbo].[widget] ([name] varchar(20) not null);";

        Assert.Equal("[dbo].[widget]", Assert.Single(Collation.WrittenColumns(Script, s_aliases)).Object);
        Assert.Empty(NullabilityChanges.NotNullWrites(Script));
    }

    private static string Format(ColumnName name) => SqlModelName.Format([name.Schema, name.Table, name.Column]);
}
