// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.Data.SqlClient;

namespace Axiotypic.Sql.Deployment;

/// <summary>A table's row count and order-independent checksums, overall and per compared column.</summary>
internal sealed record TableDigest(long Rows, string Checksum, IReadOnlyDictionary<string, string> Columns);

/// <summary>The step journal's rows by step id, with every column as text, and whether the table exists.</summary>
internal sealed record StepJournal(bool Exists, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>> Rows);

/// <summary>Reads the step journal. The steps' own wrappers write it, and <see cref="SkippedSteps"/> for those they skip.</summary>
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
    Justification = "Only the journal's names reach the text, and the settings hold them to regular identifiers.")]
internal sealed class StepJournalReader(JournalSettings settings)
{
    public async Task<StepJournal> ReadAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        var rows = new Dictionary<string, IReadOnlyDictionary<string, string?>>(StringComparer.Ordinal);
        if (!await ExistsAsync(connection, cancellationToken).ConfigureAwait(false))
        {
            return new StepJournal(false, rows);
        }

        using var command = connection.CreateCommand();
        command.CommandText = $"select * from {settings.Steps};";
        var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        await using (reader.ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var row = new Dictionary<string, string?>(StringComparer.Ordinal);
                for (var index = 0; index < reader.FieldCount; index++)
                {
                    row[reader.GetName(index)] = await reader.IsDBNullAsync(index, cancellationToken).ConfigureAwait(false) ? null : DataDigest.Format(reader.GetValue(index));
                }

                rows[row["step_id"]!] = row;
            }
        }

        return new StepJournal(true, rows);
    }

    public async Task<(bool Exists, IReadOnlyList<AppliedStep> Steps)> ReadStatusAsync(SqlServerTarget target, CancellationToken cancellationToken)
    {
        var connection = await target.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            if (!await ExistsAsync(connection, cancellationToken).ConfigureAwait(false))
            {
                return (false, []);
            }

            using var command = connection.CreateCommand();
            command.CommandText = $"select step_id, side, applied_at, applied_by, dacpac_version, script_hash from {settings.Steps} order by applied_at desc, step_id;";
            var steps = new List<AppliedStep>();
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    steps.Add(new AppliedStep(
                        reader.GetString(0), reader.GetString(1).Trim() is "pre" ? StepSide.Pre : StepSide.Post, reader.GetDateTimeOffset(2), reader.GetString(3),
                        reader.GetString(4), reader.GetString(5)));
                }
            }

            return (true, steps);
        }
    }

    private async Task<bool> ExistsAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"select case when object_id(N'{settings.Steps}', N'U') is null then 0 else 1 end;";
        return (int)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))! is 1;
    }
}

/// <summary>
/// What a repeated publish must leave unchanged: the row count and checksums of each table, and the step journal.
/// </summary>
/// <remarks>
/// Each checksum adds up part of a hash of each row, so rows that change alike do not cancel out. They leave out
/// generated columns, row versions, <c>text</c>, <c>ntext</c> and the columns the settings name, such as the time a row
/// was updated. A computed column that is not persisted is left out too, because its value can depend on the time that
/// it is read. Temporal history tables and external tables are also skipped.
/// </remarks>
internal sealed record DataDigest(IReadOnlyDictionary<string, TableDigest> Tables, StepJournal Journal)
{
    private const string TablesSql = """
        select s.name, t.name, t.object_id
        from sys.tables t
        join sys.schemas s on s.schema_id = t.schema_id
        where t.is_ms_shipped = 0 and t.temporal_type <> 1 and t.is_external = 0
        order by s.name, t.name;
        """;

    private const string ColumnsSql = """
        select c.object_id, c.name,
               case when ut.name in ('json', 'vector') then 1 else 0 end
        from sys.columns c
        join sys.types ut on ut.user_type_id = c.user_type_id
        left join sys.types bt on bt.user_type_id = ut.system_type_id
        where (case when ut.is_user_defined = 1 then isnull(bt.name, ut.name) else ut.name end)
              not in ('text', 'ntext', 'timestamp')
          and c.generated_always_type = 0
          and c.graph_type is null
          and not exists (select 1 from sys.computed_columns cc where cc.object_id = c.object_id and cc.column_id = c.column_id and cc.is_persisted = 0)
        order by c.object_id, c.column_id;
        """;

    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
        Justification = "Identifiers come from the catalog and are bracketed.")]
    public static async Task<DataDigest> ReadAsync(SqlServerTarget target, SqlDeploymentSettings settings, CancellationToken cancellationToken)
    {
        var connection = await target.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            var tables = new List<(string Name, int Id)>();
            var columns = new Dictionary<int, List<(string Name, bool FromText)>>();
            using (var command = connection.CreateCommand())
            {
                command.CommandText = TablesSql;
                var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                await using (reader.ConfigureAwait(false))
                {
                    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        tables.Add(($"{SqlModelName.Bracket(reader.GetString(0))}.{SqlModelName.Bracket(reader.GetString(1))}", reader.GetInt32(2)));
                        columns[reader.GetInt32(2)] = [];
                    }
                }

                command.CommandText = ColumnsSql;
                reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                await using (reader.ConfigureAwait(false))
                {
                    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        if (columns.TryGetValue(reader.GetInt32(0), out var list) &&
                            !settings.UpgradeCheck.IgnoredColumns.Contains(reader.GetString(1), StringComparer.Ordinal))
                        {
                            list.Add((reader.GetString(1), reader.GetInt32(2) is 1));
                        }
                    }
                }
            }

            var digests = new Dictionary<string, TableDigest>(StringComparer.Ordinal);
            foreach (var (name, id) in tables)
            {
                var compared = columns[id];
                using var command = connection.CreateCommand();
                command.CommandTimeout = 300;
                command.CommandText = compared.Count is 0 ? $"select count_big(*), '' from {name};" : ChecksumSql(name, compared);
                var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                await using (reader.ConfigureAwait(false))
                {
                    _ = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                    var perColumn = new Dictionary<string, string>(StringComparer.Ordinal);
                    for (var index = 0; index < compared.Count; index++)
                    {
                        perColumn[compared[index].Name] = reader.GetString(index + 2);
                    }

                    digests[name] = new TableDigest(reader.GetInt64(0), reader.GetString(1), perColumn);
                }
            }

            return new DataDigest(digests, await new StepJournalReader(settings.Journal).ReadAsync(connection, cancellationToken).ConfigureAwait(false));
        }
    }

    // The row count, the checksum of whole rows and then of each column. A row's hash is of its columns' hashes, each of
    // one length, with a single byte for NULL. A column's own checksum passes over NULL.
    private static string ChecksumSql(string table, List<(string Name, bool FromText)> columns)
    {
        // Text, because a sum over many rows is longer than a decimal of .NET's.
        static string Sum(string hash) => $"convert(varchar(40), isnull(sum(convert(decimal(38, 0), convert(bigint, substring({hash}, 1, 8)))), 0))";
        static string Hash(string value) => $"hashbytes('SHA2_256', {value})";
        var numbers = Enumerable.Range(0, columns.Count).Select(index => $"h.[{index.ToString(CultureInfo.InvariantCulture)}]").ToList();
        var hashes = columns.Select(column =>
        {
            var value = $"t.{SqlModelName.Bracket(column.Name)}";
            return Hash($"convert(varbinary(max), {(column.FromText ? $"convert(nvarchar(max), {value})" : value)})");
        });
        return $"""
            select count_big(*), {Sum(Hash($"convert(varbinary(max), 0x) + {string.Join(" + ", numbers.Select(number => $"isnull({number}, 0x00)"))}"))}, {string.Join(", ", numbers.Select(Sum))}
            from {table} t
            cross apply (values ({string.Join(", ", hashes)})) h ({string.Join(", ", numbers.Select(number => number[2..]))});
            """;
    }

    /// <summary>
    /// Each table whose rows differ between two digests, and how. The step journal is compared row by row instead, so
    /// its table is left out. Names compare ordinally, because two tables can differ only in case.
    /// </summary>
    public static IReadOnlyList<string> Differences(DataDigest before, DataDigest after, JournalSettings journal)
    {
        var differences = new List<string>();
        foreach (var table in before.Tables.Keys.Union(after.Tables.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            if (table == journal.Steps)
            {
                continue;
            }

            var had = before.Tables.GetValueOrDefault(table);
            var has = after.Tables.GetValueOrDefault(table);
            if (had is null)
            {
                differences.Add($"`{table}` appeared ({has!.Rows} row(s))");
            }
            else if (has is null)
            {
                differences.Add($"`{table}` disappeared (had {had.Rows} row(s))");
            }
            else if (had.Rows != has.Rows)
            {
                differences.Add($"`{table}` row count {had.Rows} -> {has.Rows}");
            }
            else if (had.Checksum != has.Checksum)
            {
                var changed = has.Columns.Keys.Where(column => had.Columns.TryGetValue(column, out var value) && value != has.Columns[column]).ToList();
                differences.Add($"`{table}` values changed over {has.Rows} row(s){(changed.Count > 0 ? $" in column(s) {string.Join(", ", changed)}" : "")}");
            }
        }

        return differences;
    }

    /// <summary>A value as invariant text, so a row compares the same whatever the machine's culture.</summary>
    public static string Format(object value) => value switch
    {
        byte[] bytes => "0x" + Convert.ToHexString(bytes),
        DateTime dateTime => dateTime.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset dateTimeOffset => dateTimeOffset.ToString("O", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };
}
