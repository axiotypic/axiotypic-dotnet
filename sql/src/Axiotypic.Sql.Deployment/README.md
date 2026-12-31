# Axiotypic.Sql.Deployment

Review and publish SQL Server DACPACs. The library checks sqlpackage's report and script for data loss, compares
the release with the target's journal and checks the script against the one you reviewed. It records each
confirmed publish in the target database.

It targets .NET 11 and needs [sqlpackage](https://learn.microsoft.com/sql/tools/sqlpackage/sqlpackage-download)
on the path, or in a .NET tool manifest. It never starts a program from the current directory. To run the library from
a command line, use the [`Axiotypic.Sql.Deployment.Tool`](https://github.com/axiotypic/axiotypic-dotnet/blob/main/sql/src/Axiotypic.Sql.Deployment.Tool/README.md)
package.

## Report, review, publish

The database id identifies a project in a release bundle. The database name identifies the target on the server.
For example, `shop.dacpac` can deploy to `Shop_Staging`. Use the same inputs in both jobs below.

```csharp
using Axiotypic.Sql.Deployment;

var deployer = new SqlDeployer();
var target = new SqlServerTarget("sql.example.com", "Shop_Staging", SqlSignIn.FromAzureCli());
var release = new ReleaseRequest
{
    BundleDirectory = "bundle",
    Repository = "example/shop",
    Tag = "v1.4.0",
    Commit = "0123456789abcdef0123456789abcdef01234567",
};
```

### Produce a report

Run this job first. It only reads the database. Save the review directory even when a check refuses the change.

```csharp
var request = ReportRequest.ForRelease("shop", "staging", target, release, "review");
var report = await deployer.ReportAsync(request);
Console.WriteLine(report.ToJson());
return report.Outcome switch
{
    DeploymentOutcome.Permitted => 0,
    DeploymentOutcome.Refused => 1,
    _ => 2,
};
```

A permitted report means that the checks passed. Have someone review `review/publish-script.sql` and
`review/verdict.json`. Protect those files against changes. Require approval before the publish job can start.

### Publish the approved release

Give this job the approved directory and the same bundle. Choose a separate output directory. The publisher
repeats the report with the profile it will use to publish. The scripts must match apart from CRLF versus LF
and the order of consecutive module refreshes.

```csharp
var verdict = await deployer.PublishAsync(new PublishRequest
{
    DatabaseId = "shop",
    Environment = "staging",
    Target = target,
    Release = release,
    ReviewedDirectory = "review",
    OutputDirectory = "publish",
});

if (verdict.VerdictWriteError is { } warning)
{
    Console.Error.WriteLine(warning);
}

Console.WriteLine(verdict.ToJson());
verdict.EnsurePermitted();
```

After publishing, the library checks for remaining operations and missing step records before it writes the
release row. A permitted publish means it recorded that row. If the database returns from another repository,
set `ReleaseRequest.ReturnedFrom` for both jobs. The approved report must show a return from that repository.

### Preview a single DACPAC

Use `ReportRequest.ForDacpac` to see what an unreleased DACPAC would do. A preview cannot authorize a publish.
For example, in F# you can stop the job on a refusal or a failure.

```fsharp
open Axiotypic.Sql.Deployment

let preview (target: SqlServerTarget) =
    task {
        let request = ReportRequest.ForDacpac("shop", "staging", target, "shop.dacpac", "preview")
        let! verdict = SqlDeployer().ReportAsync(request)
        verdict.EnsurePermitted()
        return verdict
    }
```

## Read a verdict

Use `IsPermitted` for a yes or no answer. Use `Outcome` when you need to distinguish a refusal from a failure.
For a refusal, `GetRefusalReasons()` lists the gates or upgrade stages that refused the change and why.
For a failure, read `Failure`. If you prefer an exception, `EnsurePermitted()` throws a `SqlDeploymentException`
for either outcome. Its `Verdict` holds the full result, including the publish phase.

```csharp
await using var file = File.OpenRead("review/verdict.json");
var saved = await System.Text.Json.JsonSerializer.DeserializeAsync(file, DeploymentVerdict.JsonTypeInfo);
if (saved is { IsPermitted: false })
{
    foreach (var reason in saved.GetRefusalReasons())
    {
        Console.Error.WriteLine(reason);
    }

    if (saved.Failure is { } failure)
    {
        Console.Error.WriteLine(failure);
    }
}
```

The deployer rejects invalid requests with `ArgumentException` and unknown configured environments with
`SqlDeploymentException`. It checks the request and any prior cancellation before it replaces files in the output
directory. Use a separate directory for every run you want to keep.

Once a run starts, a report or upgrade check can throw on cancellation or if it cannot save its verdict. A publish
returns a verdict even in those cases. Check `VerdictWriteError` before relying on the file. A write error alone
does not mean that the publish failed. Read the [publish phase](#after-a-publish-that-was-canceled-or-failed)
before you retry.

## After a publish that was canceled or failed

Canceling a publish does not undo the changes that it has already made. Read `Publish?.Phase` before you try again.
When the outcome is `Failed`, `Failure` gives the cause and the next step. When it is `Refused`, the messages in
`Gates` give the reason.

| Phase | The database | What to do |
| --- | --- | --- |
| None, because `Publish` is null | Not changed. The publish stopped early, such as while it checked the release. | Correct the cause and publish again. |
| `Checking` | Not changed. | Correct the cause and publish again. If a gate refused, take a new report first. |
| `Publishing` | Can hold part of the change, or all of it. | If `Failure` says that sqlpackage may still be running, check that it has ended. Read `publish.log` and inspect the database. Then take a new report of the same release and publish it again. |
| `Recording` | sqlpackage finished, but `journal-row.sql` could not be written. | Take a report. If it has no operations, add the release's row to the journal. |
| `Confirming` | sqlpackage finished, but nothing has confirmed the result. | Take a report. If it has no operations, run `journal-row.sql`. |
| `Mismatched` | Differs from the DACPAC, or lacks the record of a step. | Read `confirm-report.xml` and `publish.log` before you record anything. |
| `Journaling` | Matches the DACPAC, but the release's row was not confirmed. | Check that the row is not there, then run `journal-row.sql`. |
| `Recorded` | Matches the DACPAC and has the release's row. | Nothing. The outcome is `Permitted`. |

Once sqlpackage has finished, `PublishAsync` confirms and records the publish even if you cancel it. So the outcome
can be `Permitted` after a cancellation. A phase after `Publishing` with a `Failed` outcome means that a later step
failed, not that it was canceled.

## What is refused

| Gate | Refuses |
| --- | --- |
| `bundle` | A bundle made for another repository, tag or commit, or a DACPAC whose SHA-256 is not the manifest's. |
| `release` | An older or unordered release, a retry with a different recorded DACPAC hash, or a return from another repository that the request does not name. |
| `collation` | A character column written without `COLLATE` when the database's collation differs from the model's. A column of an alias type over a character type cannot have one, so give it the underlying type. |
| `destructive` | A dropped object or a table rebuild, unless the request allows destructive changes. |
| `dataLoss` | A column made `NOT NULL`, a type that cannot hold every old value or a declared column retirement, unless the request allows data loss. Even then it refuses a dropped table, an undeclared column drop, a lossy code page change or an unclassified warning. |
| `refactorLog` | A malformed refactor log or a pending rename that the publish would ignore, such as a role that still has its old name and lacks its new one. |
| `stepJournal` | A pre-deployment step on a database that has rows and no step journal, because the step could not be recorded. |
| `reviewedScript` | A publish whose script is not the reviewed one. |

`dataLoss` recognizes a table or column that the same release renames or moves.

A renamed column without a refactor log is reported as a dropped column, so `dataLoss` refuses it. A renamed table
without one looks like a new table beside the old. The built-in profile never drops the old one, and the upgrade
check refuses the change.

To drop a column on purpose, declare it in the pre-deployment script and name the post-deployment step that completes
the change. The report then permits the drop when data loss is allowed:

```sql
-- column-retirement: {"column":"[dbo].[customer].[fax]","step":"20270104_retire_customer_fax"}
```

## The journal

The SQL project declares two tables, so a publish creates them. A DACPAC with a once-only step and no table to record
it in is refused. `JournalSettings.CreateModelScripts` returns the files to add to the project:

```csharp
foreach (var (name, sql) in new JournalSettings().CreateModelScripts())
{
    File.WriteAllText(Path.Combine("src/Shop.Database/deploy", name), sql);
}
```

`deploy.applied_schema` records the repository, release tag, commit, DACPAC's SHA-256, time and run URL for each
confirmed publish. `deploy.applied_step` records each once-only step. Columns written by the publisher or a step
must accept explicit values. Extra columns can be nullable, have a default, or be generated by SQL Server.
`GetStatusAsync` reads both tables, newest first. The latest entry in `Releases` identifies the last recorded
publish. The database may have changed since then, for example if a later publish stopped before it wrote its row.

If a publish lands and its row cannot be written, the verdict says so and `journal-row.sql` has the statement to run. A
later publish to the same directory renames that file and keeps it.

## Release bundles

A bundle is a directory with a DACPAC for each database and a manifest, `schemas.json`:

```csharp
var settings = new BundleSettings();
var manifest = await BundleManifest.CreateAsync("bundle", settings, "example/shop", "1.4.0", commit,
    new Dictionary<string, string> { ["shop"] = "src/Shop.Database/Shop.Database.sqlproj" });
await manifest.WriteAsync("bundle", settings);
```

Each DACPAC is named for its database's id, here `shop.dacpac`. Give the manifest a different file name, even on a
case-insensitive file system. The release tag must fit the journal's 256 ASCII characters. Take the commit in a
`ReleaseRequest` from your repository. The checks detect a mix-up between
releases. Anyone who can replace both the manifest and the DACPAC can also copy the expected commit into the manifest.

## Once-only steps

A once-only step is a data change that runs in one publish and never again. Its row in the journal commits with its
changes. `SqlProjectFiles.CreateStep` generates the file around the statements you write. It indents them, so it
refuses a string literal that runs over a line break. They run in a transaction, which `return` would leave open, so
it refuses that too. A step that commits or rolls back that transaction fails. Give each step a unique id. Include its
file exactly once from the matching pre- or post-deployment script with `:r`, directly or through another script.
Declare the variable that supplies the DACPAC's version to the journal.

```xml
<ItemGroup>
  <None Include="deploy-steps/post/20270104_backfill_notes.sql" />
  <PostDeploy Include="PostDeployment.sql" />
  <SqlCmdVariable Include="DacVersion">
    <DefaultValue>0.0.0.0</DefaultValue>
  </SqlCmdVariable>
</ItemGroup>
```

In the post-deployment script, steps go last, after every other statement. A statement that has to follow a step, such as
one that cannot run in the step's transaction, goes in a file of its own in `deploy-steps`, outside `pre` and `post`.

A pre-deployment step runs before the publish that creates the journal, so it cannot be recorded then. On a database
that has rows, publish a release that adds the journal first, and the step in a release after it. An empty database has
nothing for a pre-deployment step to change, so the step is skipped. `PublishAsync` records it as soon as the journal is
there. If you publish with sqlpackage yourself, nothing records it, and the next publish runs it.

`SqlProjectFiles.CheckAsync` checks the generated wrappers, script includes, step fixtures and refactor log. It reads
explicit project items in order, including wildcards, `Exclude` and `Remove`. It does not evaluate MSBuild properties,
conditions, targets or imports. Pass the built DACPAC to check its model and refactor log too.

## Check an upgrade

`CheckUpgradeAsync` installs the previous DACPAC in a throwaway database, tries to seed each changed local table
and publishes the new DACPAC. It checks the step journal and compares the result with the model. The verdict reports
seeding before step fixtures run. Omit the previous DACPAC to test a fresh install.

The check publishes again and compares row counts and checksums. It skips external tables and temporal history
tables. Checksums omit generated and graph columns, row versions, `text`, `ntext`, computed columns that are not
stored and the names in `ignoredColumns`.

> **Warning:** it drops and recreates the database named for the id and `-upgrade-check`, such as
> `shop-upgrade-check`. Run it on a development server.

It leaves that database in place for you to look at. Put `<step>.seed.sql` and `<step>.assert.sql` beside a step to
test what it does. A generated row cannot stand for every row that a real database holds.

An application lock serializes checks of the same database. `upgradeCheck.serverLock` names a mutex that coordinates
installs from the same machine. Setting `upgradeCheck.enableContainedAuthentication` to `true` can enable contained
database authentication for the whole server. The check leaves it enabled.

## Settings

Every setting has a default. `SqlDeploymentSettings.LoadAsync` reads them from JSON. Unknown or repeated names fail.
Relative paths start at the file's directory. A program's name without a directory, such as `dotnet`, is found on the
path.

```json
{
  "journal": { "schema": "deploy", "releaseTable": "applied_schema", "stepTable": "applied_step" },
  "environments": {
    "staging": {},
    "production": { "publishProfile": "profiles/production.publish.xml" }
  },
  "bundle": { "formats": [{ "name": "axiotypic-schema-bundle/1" }], "tagPrefix": "v" },
  "sqlPackage": { "fileName": "dotnet", "arguments": ["tool", "run", "sqlpackage", "--"] },
  "upgradeCheck": { "ignoredColumns": ["updated_at"] }
}
```

Once `environments` names any environment, no other is accepted. Environment names are case-sensitive.
The built-in profile keeps extra tables but can drop columns from tables in the model. The deployer refuses
profiles that name a target or enable `CreateNewDatabase`.
Leave `BlockOnPossibleDataLoss` out of the sqlpackage properties. Each request controls the allowance.
The deployer copies the settings and their collections when you construct it. Create another deployer to change them.

`EnvironmentSettings.PublishProfile` (`publishProfile` in JSON) applies to the report you review and to the publish.
`EnvironmentSettings.UpgradeComparisonProfile` (`reportProfile` in JSON) controls the comparison in an upgrade check.

If a check constraint calls a function of yours, list values that satisfy it under `upgradeCheck.validationFunctions`
so that the upgrade check can generate a row. The check ignores case when it matches function names.

## Read or write query results

For data analysis, use
[`Axiotypic.DataFrames.Import`](https://github.com/axiotypic/axiotypic-dotnet/blob/main/numerics/src/Axiotypic.DataFrames.Import/README.md).
Start with `DbCommand.ExecuteReaderAsync` and a schema for the columns you want.

| Python or R | .NET |
| --- | --- |
| `pandas.read_sql_query` or `DBI::dbGetQuery` | Call `reader.ReadFrameAsync(schema, ct)` to read one frame. |
| `chunksize` or repeated `DBI::dbFetch` calls | Loop over `reader.ReadBatchesAsync(schema, 1024, ct)` to read up to 1,024 rows at a time. |

To load a frame into a SQL Server table, pass the reader from `frame.AsDataReader()` to `SqlBulkCopy`.

## Trust and limits

Use trusted settings, profiles, tools, bundles and fixtures. They can run code or SQL. Protect the review directory
against changes after approval. Keep credentials out of properties and scripts. The library redacts known sign-in
secrets, but logs, scripts and verdicts can contain SQL text, property values and data from the database.

- SQL Server and Azure SQL Database only, through sqlpackage. The tests run on SQL Server 2025.
- It publishes to an existing database. It creates none, other than the upgrade check's.
- It deploys the logins and permissions that the project declares, but not its users or role members. Another profile can
  change that.
- A sequence that restarts and a shorter history retention are reported as altered objects, and no gate refuses them.
- A connection string that signs in with Microsoft Entra (`Authentication=Active Directory ...`) is refused unless the
  application references `Microsoft.Data.SqlClient.Extensions.Azure`. An access token and the Azure CLI's account need
  no such package.
- Each DACPAC part read by the library must have a unique, correctly cased name and be at most 256 MiB uncompressed.
  The model and metadata must have no document type declaration.
- Serialize publishes to the same database in your pipeline. sqlpackage plans again when it publishes.
- Review deployment scripts yourself. The gates cannot predict the effects of arbitrary SQL or dynamic statements.
