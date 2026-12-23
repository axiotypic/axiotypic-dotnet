# Axiotypic.Sql.Deployment.Tool

Review and publish SQL Server DACPACs from the command line. The tool refuses a deployment that would lose data, move
a database backward or differ from what was reviewed, and it records each release in the database. The
[`Axiotypic.Sql.Deployment`](https://github.com/axiotypic/axiotypic-dotnet/blob/main/sql/src/Axiotypic.Sql.Deployment/README.md)
library describes each refusal, the journal, release bundles and the settings file.

Install the package from the Axiotypic feed on feedz.io. The command is `axiotypic-sql`. It needs the .NET 11 runtime
and [sqlpackage](https://learn.microsoft.com/sql/tools/sqlpackage/sqlpackage-download) on the path.

## Commands

See what a DACPAC would do to a database, without changing it:

```shell
axiotypic-sql report --database shop --environment production --dacpac shop.dacpac \
  --server sql.example.com --database-name shop --azure-cli
```

Report on a release, read the output directory, then publish exactly that:

```shell
axiotypic-sql report --database shop --environment production --output review \
  --bundle bundle --repository example/shop --release v1.4.0 --commit "$COMMIT" \
  --server sql.example.com --database-name shop --azure-cli

axiotypic-sql publish --database shop --environment production --reviewed review --output publish \
  --bundle bundle --repository example/shop --release v1.4.0 --commit "$COMMIT" \
  --server sql.example.com --database-name shop --azure-cli
```

Check that a DACPAC can be published over the release before it:

```shell
axiotypic-sql upgrade-check --database shop --environment production \
  --previous previous/shop.dacpac --dacpac shop.dacpac --steps src/Shop.Database/deploy-steps \
  --server localhost --connection-string-env SHOP_SQL
```

> **Warning:** `upgrade-check` drops and recreates the database named for the id and `-upgrade-check`, here
> `shop-upgrade-check`. Run it on a development server.

List the releases and once-only steps that a database has applied:

```shell
axiotypic-sql status --server sql.example.com --database-name shop --azure-cli
```

`axiotypic-sql <command> --help` describes every option.

## Sign in

Give one of these with each command. A secret is always read from an environment variable that you name, so it is
never on the command line.

| Option | Signs in with |
| --- | --- |
| `--connection-string-env <name>` | The credentials and options of a connection string. Its server, database and failover partner are not used. One that signs in with Microsoft Entra is refused, so use another option for that. |
| `--access-token-env <name>` | A Microsoft Entra access token. |
| `--azure-cli` | The Azure CLI's current account. |

## Exit codes

| Code | Meaning |
| --- | --- |
| 0 | Permitted, or published and recorded. |
| 1 | Refused. The output and `verdict.json` say which check refused it and why. |
| 2 | Failed. The check could not finish, or a publish stopped. The verdict says how far it got. |

`report`, `publish` and `upgrade-check` end with a summary. Each gate, stage and note has one line there, and control
characters in a name are shown as escapes such as `\n`. A failure goes to standard error and starts with `Failure:`. The
output of sqlpackage comes before the summary and stays as it is. A pipeline should read the exit code or `verdict.json`,
not the text.

## Settings

`--settings <file>` reads the library's
[JSON settings](https://github.com/axiotypic/axiotypic-dotnet/blob/main/sql/src/Axiotypic.Sql.Deployment/README.md#settings):
journal table names, environments and their profiles, bundle formats, and how to start sqlpackage.
