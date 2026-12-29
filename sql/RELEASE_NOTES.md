# SQL release notes

## Next release

### Confirm an upgrade check

When standard input and standard error are both connected to a terminal, `axiotypic-sql upgrade-check` now asks
before it drops and recreates a database. The question names the server and the database, including the configured
suffix. Answer `y` or `yes` to proceed, or pass `--yes` to skip the question. Declining or pressing Ctrl+C at the
question exits with code 2 before the tool contacts the server.

Scripts that redirect standard input or standard error still run without a question, even without `--yes`.
Use a development server. See the [upgrade check example](src/Axiotypic.Sql.Deployment.Tool/README.md#commands).
