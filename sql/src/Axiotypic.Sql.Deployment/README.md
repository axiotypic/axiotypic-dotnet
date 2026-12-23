# Axiotypic.Sql.Deployment

Review and publish SQL Server DACPACs. The library runs sqlpackage, reads the report and script that it
generates, and refuses a deployment that would lose data, move a database backward or differ from what was
reviewed. It records each release in the target database.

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
DeploymentVerdict publish = await deployer.PublishAsync(new PublishRequest
{
    Database = "shop",
    Environment = "production",
    Target = target,
    Release = release,
    ReviewedDirectory = "review",
    OutputDirectory = "publish",
});
```

A verdict's `Outcome` is `Permitted`, `Refused` or `Failed`. The same verdict is in `verdict.json` in the output
directory. Each run first deletes the verdict, script and report that an earlier one left there.

`ReportAsync` only reads the database. Give it a `DacpacPath` instead of a `Release` to see what an unreleased DACPAC
would do. Such a report cannot be published.

A publish repeats the report and stops unless the new script is the reviewed one. It then publishes, confirms that
the database matches the DACPAC, and writes the journal row.

## What is refused

| Gate | Refuses |
| --- | --- |
| `bundle` | A bundle made for another repository, tag or commit, or a DACPAC whose SHA-256 is not the manifest's. |
| `release` | A release older than the last one that the journal names, one that cannot be ordered against it, the same release from another file, or a database that another repository has published since. |
| `collation` | A character column written without `COLLATE` when the database's collation differs from the model's. A column of an alias type over a character type cannot have one, so give it the underlying type. |
| `destructive` | A dropped object or a table rebuild, unless the request allows destructive changes. |
| `dataLoss` | A column made `NOT NULL` and a new column type that cannot hold every value of the old one, such as `date` for `datetime`, unless the request allows data loss. A dropped table, a dropped column and a change to a code page that cannot hold every character are refused even then. |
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

Each DACPAC is named for its database's id, here `shop.dacpac`. Take the commit in a `ReleaseRequest` from your own
repository, not from the bundle, or the check proves nothing.

## Once-only steps

A once-only step is a data change that runs in one publish and never again. Its row in the journal commits with its
changes. `SqlProjectFiles.CreateStep` generates the file around the statements you write. It indents them, so it
refuses a string literal that runs over a line break. They run in a transaction, which `return` would leave open, so
it refuses that too. A step that commits or rolls back that transaction fails. Include the file from the pre- or
post-deployment script with `:r`, directly or through another script, and declare the variable that it journals the
DACPAC's version from:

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

`CheckUpgradeAsync` publishes the previous release's DACPAC to a throwaway database, puts a row in each table that the
new one changes, and publishes the new one over it. It then checks that the steps ran once, that no journal row was
removed or changed, that nothing differs from the model, and that a second publish changes nothing. It compares the
values in every table, apart from `text`, `ntext`, computed columns that are not stored and those in `ignoredColumns`.

> **Warning:** it drops and recreates the database named for the id and `-upgrade-check`, such as
> `shop-upgrade-check`. Run it on a development server.

It leaves that database in place for you to look at. Put `<step>.seed.sql` and `<step>.assert.sql` beside a step to
test what it does. A generated row cannot stand for every row that a real database holds.

Checks on one machine take turns to install on a server. `upgradeCheck.serverLock` names the lock.

## Settings

Every setting has a default. `SqlDeploymentSettings.LoadAsync` reads them from JSON. An unknown name fails, and a
relative path starts at the file's directory. A program's name without a directory, such as `dotnet`, is found on the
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

Once `environments` names any environment, no other is accepted. The built-in publish profile drops nothing that the
model leaves out. A profile that names a target or sets `CreateNewDatabase` is refused. So is a `BlockOnPossibleDataLoss`
among the sqlpackage properties, because each request decides that.

If a check constraint calls a function of yours, list values that satisfy it under `upgradeCheck.validationFunctions`,
so that the upgrade check can generate a row.

## Limits

- SQL Server and Azure SQL Database only, through sqlpackage. The tests run on SQL Server 2025.
- It publishes to an existing database. It creates none, other than the upgrade check's.
- It deploys the logins and permissions that the project declares, but not its users or role members. Another profile can
  change that.
- A sequence that restarts and a shorter history retention are reported as altered objects, and no gate refuses them.
- A connection string that signs in with Microsoft Entra (`Authentication=Active Directory ...`) is refused unless the
  application references `Microsoft.Data.SqlClient.Extensions.Azure`. An access token and the Azure CLI's account need
  no such package.
- It locks nothing. Two publishes of one database at once are for your pipeline to prevent.
