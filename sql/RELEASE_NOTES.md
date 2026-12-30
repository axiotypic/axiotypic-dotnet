# SQL release notes

## Next release

### Confirm an upgrade check

When standard input and standard error are both connected to a terminal, `axiotypic-sql upgrade-check` now asks
before it drops and recreates a database. The question names the server and the database, including the configured
suffix. Answer `y` or `yes` to proceed, or pass `--yes` to skip the question. Declining or pressing Ctrl+C at the
question exits with code 2 before the tool contacts the server.

Scripts that redirect standard input or standard error still run without a question, even without `--yes`.
Use a development server. See the [upgrade check example](src/Axiotypic.Sql.Deployment.Tool/README.md#commands).

### SQL project and deployment checks

- `report` requires either a DACPAC or a complete release before it clears the output directory. Blank options
  cannot supply either source.
- Project checks honor item removals outside MSBuild targets. Rename checks distinguish columns from indexes and
  tables from user-defined types that share a name.
- A once-only step cannot share a batch with another step id or declare its hash twice.
- The publisher rejects generated columns that a journal insert must write. Release manifests reject
  duplicate step ids within a database and invalid step sides.
- Upgrade checks skip external tables and use complete parent keys when seeding required foreign keys.

### EF Core model comparison

Excluding a relationship from migrations no longer makes an unrelated SQL foreign key on the same columns fail the
comparison. Conflicting delete actions on the same relationship are reported in either declaration order.
The DACPAC reader rejects duplicate primary keys, empty or repeated key columns, incomplete foreign key pairs,
unknown delete actions and invalid Boolean flags.
