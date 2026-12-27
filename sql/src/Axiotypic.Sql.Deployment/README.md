# Axiotypic.Sql.Deployment

Review and publish SQL Server DACPACs. The library checks sqlpackage's report and script for data loss, compares
the release with the target's journal and checks the script against the one you reviewed. It records each
confirmed publish in the target database.

It targets .NET 11 and needs [sqlpackage](https://learn.microsoft.com/sql/tools/sqlpackage/sqlpackage-download)
on the path, or in a .NET tool manifest. It never starts a program from the current directory. To run the library from
a command line, use the [`Axiotypic.Sql.Deployment.Tool`](https://github.com/axiotypic/axiotypic-dotnet/blob/main/sql/src/Axiotypic.Sql.Deployment.Tool/README.md)
package.

## Report, review, publish

```csharp
using Axiotypic.Sql.Deployment;

var deployer = new SqlDeployer(new SqlDeploymentSettings(), Console.Out);
var target = new SqlServerTarget("sql.example.com", "shop", SqlSignIn.FromAzureCli());
var release = new ReleaseRequest
{
    BundleDirectory = "bundle",
    Repository = "example/shop",
    Tag = "v1.4.0",
    Commit = "0123456789abcdef0123456789abcdef01234567",
};

DeploymentVerdict report = await deployer.ReportAsync(new ReportRequest
{
    Database = "shop",
    Environment = "production",
    Target = target,
    Release = release,
    OutputDirectory = "review",
});

// Someone reads review/publish-script.sql and review/verdict.json. Then:
DeploymentVerdict verdict = await deployer.PublishAsync(new PublishRequest
{
    Database = "shop",
    Environment = "production",
    Target = target,
    Release = release,
    ReviewedDirectory = "review",
    OutputDirectory = "publish",
});

Console.WriteLine($"Outcome: {verdict.Outcome}. Phase: {verdict.Publish?.Phase.ToString() ?? "none"}.");
if (verdict.Outcome is not DeploymentOutcome.Permitted)
{
    Console.WriteLine(verdict.Publish?.Phase is null or PublishPhase.Checking
        ? "The publish did not change the database."
        : "Inspect the database before you publish again.");
}
```

A verdict's `Outcome` is `Permitted`, `Refused` or `Failed`. Use a separate output directory for each run you want
to keep. A run replaces its earlier files there, including `verdict.json`. A canceled report or upgrade check can
throw. A publish that is canceled while it checks or runs returns a failed verdict, and `Publish?.Phase` says
[how far it got](#after-a-publish-that-was-canceled-or-failed). Even if it cannot save the verdict, `PublishAsync` still
returns it.

`ReportAsync` only reads the database. Give it a `DacpacPath` instead of a `Release` to see what an unreleased DACPAC
would do. Such a report cannot be published.

A publish repeats the report under the same profile it will use to publish. The scripts must match apart from
CRLF versus LF and the order of consecutive module refreshes. After publishing, the library checks for remaining
operations and missing step records before writing the release row.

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
| `release` | A release older than the last one that the journal names, one that cannot be ordered against it, the same release from another file, or a database that another repository has published since. |
| `collation` | A character column written without `COLLATE` when the database's collation differs from the model's. A column of an alias type over a character type cannot have one, so give it the underlying type. |
| `destructive` | A dropped object or a table rebuild, unless the request allows destructive changes. |
| `dataLoss` | A column made `NOT NULL`, a type that cannot hold every old value or a declared column retirement, unless the request allows data loss. Even then it refuses a dropped table, an undeclared column drop, a lossy code page change or an unclassified warning. |
| `refactorLog` | A rename in the refactor log that a publish would silently ignore. That includes one whose new name the model does not have, and any rename of a role, a schema, a user, a statistic, a table type's column, an XML schema collection, a full-text catalog or a database trigger. |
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

`deploy.applied_schema` has a row for each publish: the repository, release tag, commit, the DACPAC's SHA-256, the
time and the run's URL. `deploy.applied_step` has a row for each once-only step. You can add columns of your own to
the first table when they are nullable or have a default. `GetStatusAsync` reads both tables.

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

`SqlProjectFiles.CheckAsync` finds a step that was edited outside its body, is not included or runs too early, and a
refactor log that the build would ignore. Run it in a test or before a build.

## Check an upgrade

`CheckUpgradeAsync` publishes the previous release's DACPAC to a throwaway database, tries to seed each changed
table and publishes the new DACPAC over it. Check the verdict for tables it could not seed. It checks the step
journal and compares the result with the model. For a new database, omit the previous DACPAC to test a fresh install.

The check publishes again and compares row counts and checksums. It skips temporal history tables, generated and
graph columns, row versions, `text`, `ntext`, computed columns that are not stored and the names in `ignoredColumns`.

> **Warning:** it drops and recreates the database named for the id and `-upgrade-check`, such as
> `shop-upgrade-check`. Run it on a development server.

It leaves that database in place for you to look at. Put `<step>.seed.sql` and `<step>.assert.sql` beside a step to
test what it does. A generated row cannot stand for every row that a real database holds.

An application lock serializes checks of the same database. `upgradeCheck.serverLock` names a local mutex for
installs on one server. Setting `upgradeCheck.enableContainedAuthentication` to `true` can enable contained database
authentication for the whole server. The check leaves it enabled.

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

Once `environments` names any environment, no other is accepted. The built-in profile keeps extra tables but can
drop columns from tables in the model. A profile that names a target or enables `CreateNewDatabase` is refused.
Leave `BlockOnPossibleDataLoss` out of the sqlpackage properties. Each request controls the allowance.
`SqlDeployer` copies the sqlpackage arguments and properties when you construct it. Create another deployer to change them.

If a check constraint calls a function of yours, list values that satisfy it under `upgradeCheck.validationFunctions`,
so that the upgrade check can generate a row.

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
