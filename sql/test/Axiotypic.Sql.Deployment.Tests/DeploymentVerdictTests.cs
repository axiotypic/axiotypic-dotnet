// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Axiotypic.Sql.Deployment.Tests;

public sealed class DeploymentVerdictTests
{
    [Fact]
    public void A_saved_report_keeps_its_field_names()
    {
        const string Json = """
            {
              "schemaVersion": 1, "command": "report", "database": "shop", "environment": "test",
              "target": { "server": "local", "databaseName": "Shop_Test" },
              "outcome": "permitted", "sqlpackageVersion": "1.0",
              "release": {
                "repository": "example/shop", "release": "v2", "commit": "abc", "bundleFormat": "v1",
                "dacpac": { "file": "shop.dacpac", "sha256": "abc", "version": null },
                "prior": { "order": "newer", "release": "v1", "message": "Newer than v1" }
              },
              "report": {
                "dacpac": { "file": "shop.dacpac", "sha256": "abc", "version": null },
                "profile": "test", "profileSha256": "def", "propertyOverrides": [],
                "allowDestructive": true, "allowDataLoss": true, "usesDeployScriptPath": true,
                "operations": [{ "name": "Alter", "destructive": true, "items": [] }],
                "alerts": [],
                "dataLoss": [{ "classification": "TypeChange", "authorizable": true, "declaredRetirement": false, "text": "Type change" }],
                "collation": { "database": "a", "model": "a", "columns": [], "error": null }
              }
            }
            """;

        var verdict = JsonSerializer.Deserialize(Json, DeploymentVerdict.JsonTypeInfo)!;

        Assert.Equal("shop", verdict.DatabaseId);
        Assert.Equal("Shop_Test", verdict.Target.DatabaseName);
        Assert.Equal("1.0", verdict.SqlPackageVersion);
        Assert.Equal("v2", verdict.Release!.Tag);
        Assert.Equal("v1", verdict.Release.Prior!.Tag);
        Assert.True(Assert.Single(verdict.Report!.Operations).IsDestructive);
        Assert.True(Assert.Single(verdict.Report.DataLoss).CanBeAuthorized);
        var saved = JsonNode.Parse(verdict.ToJson())!.AsObject();
        Assert.Equal("shop", (string?)saved["database"]);
        Assert.Equal("1.0", (string?)saved["sqlpackageVersion"]);
        Assert.Equal("v2", (string?)saved["release"]!["release"]);
        Assert.Equal("v1", (string?)saved["release"]!["prior"]!["release"]);
        Assert.True((bool)saved["report"]!["operations"]![0]!["destructive"]!);
        Assert.True((bool)saved["report"]!["dataLoss"]![0]!["authorizable"]!);
        Assert.False(saved.ContainsKey("isPermitted"));
        Assert.False(saved.ContainsKey("verdictWriteError"));
    }

    [Fact]
    public void A_saved_status_keeps_the_release_field()
    {
        const string Json = """
            {
              "target": { "server": "local", "databaseName": "Shop_Test" },
              "hasReleaseJournal": true, "hasStepJournal": true, "steps": [],
              "releases": [{ "repository": "example/shop", "release": "v1", "commit": "abc",
                "dacpacSha256": "def", "appliedAt": "2026-10-22T12:00:00Z", "runUrl": null }]
            }
            """;

        var status = JsonSerializer.Deserialize(Json, DatabaseStatus.JsonTypeInfo)!;

        Assert.Equal("v1", Assert.Single(status.Releases).Tag);
        Assert.Equal("v1", (string?)JsonNode.Parse(status.ToJson())!["releases"]![0]!["release"]);
    }

    [Fact]
    public void A_refused_upgrade_reports_the_stage_unless_it_repeats_the_gates()
    {
        const string Json = """
            {
              "command": "upgrade-check", "database": "shop", "environment": "test", "outcome": "refused",
              "target": { "server": "local", "databaseName": "shop-upgrade-check" },
              "upgradeCheck": {
                "variant": "upgrade",
                "stages": [{ "name": "report", "outcome": "refused", "message": "Drop" }],
                "seed": [{ "table": "t", "outcome": "seeded", "message": "One row" }]
              }
            }
            """;
        var verdict = JsonSerializer.Deserialize(Json, DeploymentVerdict.JsonTypeInfo)!;
        Assert.Equal("t", Assert.Single(verdict.UpgradeCheck!.SeedingResults).Table);
        Assert.Equal("t", (string?)JsonNode.Parse(verdict.ToJson())!["upgradeCheck"]!["seed"]![0]!["table"]);
        Assert.False(verdict.IsPermitted);
        Assert.Equal(["report: Drop"], verdict.GetRefusalReasons());

        verdict = verdict with { Gates = [GateResult.Pass("bundle"), GateResult.Refuse("dataLoss", "Drop")] };
        Assert.Equal(["dataLoss: Drop"], verdict.GetRefusalReasons());
        var error = Assert.Throws<SqlDeploymentException>(verdict.EnsurePermitted);
        Assert.Contains("dataLoss: Drop", error.Message, StringComparison.Ordinal);
        Assert.Same(verdict, error.Verdict);
    }

    [Fact]
    public void A_verdict_write_error_does_not_change_whether_a_publish_succeeded()
    {
        var verdict = new DeploymentVerdict
        {
            Command = "publish",
            DatabaseId = "shop",
            Environment = "test",
            Target = new VerdictTarget("local", "Shop_Test"),
            Outcome = DeploymentOutcome.Permitted,
            VerdictWriteError = "No space",
        };
        Assert.True(verdict.IsPermitted);
        Assert.Empty(verdict.GetRefusalReasons());
        verdict.EnsurePermitted();
        Assert.Equal("No space", JsonSerializer.Deserialize(verdict.ToJson(), DeploymentVerdict.JsonTypeInfo)!.VerdictWriteError);

        var failed = verdict with { Outcome = DeploymentOutcome.Failed, Failure = "Check the journal." };
        Assert.False(failed.IsPermitted);
        Assert.Empty(failed.GetRefusalReasons());
        var error = Assert.Throws<SqlDeploymentException>(failed.EnsurePermitted);
        Assert.Contains("Check the journal.", error.Message, StringComparison.Ordinal);
        Assert.Same(failed, error.Verdict);
    }
}
