// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tests;

public sealed class StepDeclarationTests
{
    [Fact]
    public async Task The_hash_reader_refuses_two_batches_with_the_same_step_id()
    {
        using var directory = new TestDirectory();
        var steps = new SqlProjectFiles(new SqlDeploymentSettings());
        var script = steps.CreateStep("20270104_fill_notes", StepSide.Pre, "print 1;")
            + steps.CreateStep("20270104_fill_notes", StepSide.Pre, "print 2;");
        var path = await DacpacFile.WriteAsync(directory.FullName, "", ("predeploy.sql", script));
        var dacpac = await Dacpac.OpenAsync(path, TestContext.Current.CancellationToken);

        var error = Assert.Throws<SqlDeploymentException>(() => OnceOnlySteps.PreStepHashes(dacpac));

        Assert.Contains("declares the step id '20270104_fill_notes' more than once", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_hash_belongs_to_its_own_batch_even_when_the_ids_sort_in_another_order()
    {
        using var directory = new TestDirectory();
        var first = new string('a', 64);
        var second = new string('b', 64);
        var script = $"""
            declare @step_id varchar(128) = '20270105_second';
            declare @step_hash char(64) = '{second}';
            go
            declare @step_hash char(64) = '{first}';
            declare @step_id varchar(128) = '20270104_first';
            go
            return;
            """;
        var path = await DacpacFile.WriteAsync(directory.FullName, "", ("predeploy.sql", script));
        var dacpac = await Dacpac.OpenAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal([("20270104_first", StepSide.Pre), ("20270105_second", StepSide.Pre)], OnceOnlySteps.InDacpac(dacpac));
        Assert.Equal([("20270104_first", first), ("20270105_second", second)], OnceOnlySteps.PreStepHashes(dacpac));
    }
}
