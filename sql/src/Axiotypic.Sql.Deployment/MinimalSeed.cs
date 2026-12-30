// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// Gives each table that a publish changes a row, when it has none, and a row to each parent that its required foreign
/// keys need. Some statements fail only over rows, such as adding a NOT NULL column without a default. They then fail
/// in the check rather than in the first real database.
/// </summary>
/// <remarks>
/// A value comes from the column's default, NULL, the literals that CHECK constraints name, the settings' values for
/// the functions those constraints call, or a short list for the type. When a constraint fails, the next value of each
/// column it names is tried. A table that no generated row satisfies is left empty and reported, because that is no
/// fault in the change.
/// </remarks>
internal static partial class MinimalSeed
{
    private const int MaximumAttempts = 48;

    private static readonly string[] s_strings = ["en", "en-GB", "a@b.c", "https://example.org/", "zz-zz", "A1", "0", "{}", "[]", ""];

    private static readonly string[] s_jsonStrings = ["{}", "[]"];

    /// <summary>
    /// Seeds each local table in <paramref name="tables"/>, named as <c>[schema].[table]</c>. External and missing
    /// tables are left out of the result. The new model's CHECK expressions guide the choice of values. Each withheld
    /// table is left empty, and its reason completes a sentence that starts with the table's name. A column made
    /// NOT NULL is given NULL while it can be, so that a missing backfill shows.
    /// </summary>
    public static async Task<SeedResult> SeedAsync(
        SqlServerTarget target,
        IEnumerable<string> tables,
        ILookup<string, string> candidateChecks,
        IReadOnlyDictionary<string, string> withheld,
        IReadOnlySet<(string Table, string Column)> madeRequired,
        IReadOnlyDictionary<string, IReadOnlyList<string>> validationFunctions,
        CancellationToken cancellationToken)
    {
        var connection = await target.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            var catalog = await Catalog.ReadAsync(connection, cancellationToken).ConfigureAwait(false);
            var seeder = new Seeder(connection, catalog, candidateChecks, withheld, madeRequired, validationFunctions);
            var results = new List<SeededTable>();
            foreach (var name in tables.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                if (catalog.ByName.TryGetValue(name, out var table))
                {
                    results.Add(await seeder.SeedAsync(table, cancellationToken).ConfigureAwait(false));
                }
            }

            return new SeedResult(results, seeder.Inserted);
        }
    }

    /// <summary>What the seed did to each changed table, and every table it wrote a row to.</summary>
    internal sealed record SeedResult(IReadOnlyList<SeededTable> Tables, IReadOnlySet<string> Inserted);

    private sealed record Table(int Id, string Name, string? Unsupported)
    {
        public List<Column> Columns { get; } = [];

        public List<Check> Checks { get; } = [];

        public List<ForeignKey> ForeignKeys { get; } = [];
    }

    private sealed record Column(string Name, string Type, int MaxLength, bool Nullable, bool HasDefault, bool Generated);

    private sealed record Check(string Name, string Definition, IReadOnlyList<string> Columns);

    private sealed record ForeignKey(int ParentId, IReadOnlyList<string> ChildColumns, IReadOnlyList<string> ParentColumns, bool Required);

    /// <summary>A value to try: the column's default (left out of the insert), NULL, a parameter, or a SQL expression.</summary>
    private sealed record Value(object? Parameter = null, string? Expression = null, bool IsDefault = false)
    {
        public static readonly Value Default = new(IsDefault: true);
        public static readonly Value Null = new(Expression: "null");
    }

    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every query is a constant.")]
    private sealed class Catalog
    {
        public Dictionary<string, Table> ByName { get; } = new(StringComparer.Ordinal);

        public Dictionary<int, Table> ById { get; } = [];

        public static async Task<Catalog> ReadAsync(SqlConnection connection, CancellationToken cancellationToken)
        {
            var catalog = new Catalog();
            await ReadAsync(connection, """
                select t.object_id, quotename(s.name) + N'.' + quotename(t.name), t.temporal_type, t.is_edge
                from sys.tables t
                join sys.schemas s on s.schema_id = t.schema_id
                where t.is_ms_shipped = 0 and t.is_external = 0;
                """, reader =>
            {
                var unsupported = reader.GetByte(2) is 1 ? "is a temporal history table, which takes rows only from its current table"
                    : reader.GetBoolean(3) ? "is a graph edge table"
                    : null;
                var table = new Table(reader.GetInt32(0), reader.GetString(1), unsupported);
                catalog.ById[table.Id] = table;
                catalog.ByName[table.Name] = table;
            }, cancellationToken).ConfigureAwait(false);

            // The base type is joined loosely: a CLR system type (hierarchyid, geography) has no
            // sys.types row for its system_type_id.
            await ReadAsync(connection, """
                select c.object_id, c.name,
                       case when ut.is_user_defined = 1 then isnull(bt.name, ut.name) else ut.name end,
                       c.max_length, c.is_nullable, c.default_object_id,
                       case when c.is_identity = 1 or c.is_computed = 1 or c.generated_always_type <> 0 or c.graph_type is not null
                                 or ut.name = N'timestamp' then 1 else 0 end
                from sys.columns c
                join sys.tables t on t.object_id = c.object_id
                join sys.types ut on ut.user_type_id = c.user_type_id
                left join sys.types bt on bt.user_type_id = ut.system_type_id
                where t.is_ms_shipped = 0
                order by c.object_id, c.column_id;
                """, reader =>
            {
                if (catalog.ById.TryGetValue(reader.GetInt32(0), out var table))
                {
                    table.Columns.Add(new Column(
                        reader.GetString(1), reader.GetString(2), reader.GetInt16(3), reader.GetBoolean(4), reader.GetInt32(5) is not 0, reader.GetInt32(6) is 1));
                }
            }, cancellationToken).ConfigureAwait(false);

            await ReadAsync(connection, """
                select cc.parent_object_id, cc.name, cc.definition, col.name
                from sys.check_constraints cc
                left join sys.columns col on col.object_id = cc.parent_object_id and col.column_id = cc.parent_column_id
                where cc.is_disabled = 0;
                """, reader =>
            {
                if (catalog.ById.TryGetValue(reader.GetInt32(0), out var table))
                {
                    var definition = reader.GetString(2);
                    // A table-level constraint names its columns only in its definition.
                    IReadOnlyList<string> columns = reader.IsDBNull(3)
                        ? [.. table.Columns.Select(column => column.Name).Where(name => definition.Contains(SqlModelName.Bracket(name), StringComparison.Ordinal))]
                        : [reader.GetString(3)];
                    table.Checks.Add(new Check(reader.GetString(1), definition, columns));
                }
            }, cancellationToken).ConfigureAwait(false);

            var keys = new Dictionary<int, (int Child, int Parent, List<string> ChildColumns, List<string> ParentColumns, bool Required)>();
            await ReadAsync(connection, """
                select fk.object_id, fk.parent_object_id, fk.referenced_object_id, pc.name, rc.name, pc.is_nullable
                from sys.foreign_keys fk
                join sys.foreign_key_columns fkc on fkc.constraint_object_id = fk.object_id
                join sys.columns pc on pc.object_id = fkc.parent_object_id and pc.column_id = fkc.parent_column_id
                join sys.columns rc on rc.object_id = fkc.referenced_object_id and rc.column_id = fkc.referenced_column_id
                where fk.is_disabled = 0
                order by fk.object_id, fkc.constraint_column_id;
                """, reader =>
            {
                var id = reader.GetInt32(0);
                if (!keys.TryGetValue(id, out var key))
                {
                    key = (reader.GetInt32(1), reader.GetInt32(2), [], [], true);
                }

                key.ChildColumns.Add(reader.GetString(3));
                key.ParentColumns.Add(reader.GetString(4));
                // SQL Server checks no key with a NULL component, so a key is required only when
                // every child column is NOT NULL.
                keys[id] = key with { Required = key.Required && !reader.GetBoolean(5) };
            }, cancellationToken).ConfigureAwait(false);
            foreach (var key in keys.Values)
            {
                if (catalog.ById.TryGetValue(key.Child, out var table))
                {
                    table.ForeignKeys.Add(new ForeignKey(key.Parent, key.ChildColumns, key.ParentColumns, key.Required));
                }
            }

            return catalog;
        }

        private static async Task ReadAsync(SqlConnection connection, string sql, Action<SqlDataReader> read, CancellationToken cancellationToken)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    read(reader);
                }
            }
        }
    }

    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
        Justification = "Identifiers come from the catalog and are bracketed; values are parameters or generated expressions.")]
    private sealed class Seeder(
        SqlConnection connection,
        Catalog catalog,
        ILookup<string, string> candidateChecks,
        IReadOnlyDictionary<string, string> withheld,
        IReadOnlySet<(string Table, string Column)> madeRequired,
        IReadOnlyDictionary<string, IReadOnlyList<string>> validationFunctions)
    {
        /// <summary>Every table the seed wrote a row to, as a changed table or as a parent.</summary>
        public HashSet<string> Inserted { get; } = new(StringComparer.Ordinal);

        public async Task<SeededTable> SeedAsync(Table table, CancellationToken cancellationToken)
        {
            if (await HasRowsAsync(table, cancellationToken).ConfigureAwait(false))
            {
                return Inserted.Contains(table.Name)
                    ? new SeededTable(table.Name, SeedOutcome.Seeded, "As the parent of another changed table.")
                    : new SeededTable(table.Name, SeedOutcome.Populated, "");
            }

            var parents = new List<string>();
            var error = await SeedEmptyAsync(table, [], parents, cancellationToken).ConfigureAwait(false);
            if (error is { })
            {
                return new SeededTable(table.Name, SeedOutcome.Unseeded, error);
            }

            return new SeededTable(table.Name, SeedOutcome.Seeded, parents.Count > 0 ? $"With a row in each parent: {string.Join(", ", parents)}." : "");
        }

        // The caller has already checked that the table is empty.
        private async Task<string?> SeedEmptyAsync(Table table, HashSet<int> path, List<string> seededParents, CancellationToken cancellationToken)
        {
            if (table.Unsupported is { } unsupported)
            {
                return $"{table.Name} {unsupported}.";
            }

            if (withheld.TryGetValue(table.Name, out var reason))
            {
                return $"{table.Name} {reason}";
            }

            if (!path.Add(table.Id))
            {
                return $"{table.Name} is on a cycle of required foreign keys.";
            }

            try
            {
                var fixedValues = new Dictionary<string, Value>(StringComparer.Ordinal);
                foreach (var key in table.ForeignKeys)
                {
                    if (!key.Required)
                    {
                        // A NULL component leaves the key unchecked.
                        foreach (var column in key.ChildColumns.Where(name => table.Columns.Single(column => column.Name == name).Nullable))
                        {
                            fixedValues[column] = Value.Null;
                        }

                        continue;
                    }

                    if (key.ParentId == table.Id)
                    {
                        return $"{table.Name} has a required foreign key to itself.";
                    }

                    var parent = catalog.ById[key.ParentId];
                    if (!await HasRowsAsync(parent, cancellationToken).ConfigureAwait(false))
                    {
                        if (await SeedEmptyAsync(parent, path, seededParents, cancellationToken).ConfigureAwait(false) is { } parentError)
                        {
                            return $"its parent {parentError}";
                        }

                        seededParents.Add(parent.Name);
                    }

                    var values = await ReadKeyAsync(parent, key.ParentColumns, cancellationToken).ConfigureAwait(false);
                    if (values is null)
                    {
                        return $"its parent {parent.Name} has no row with a value for every column of the referenced key.";
                    }

                    for (var index = 0; index < key.ChildColumns.Count; index++)
                    {
                        fixedValues[key.ChildColumns[index]] = values[index];
                    }
                }

                return await InsertAsync(table, fixedValues, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _ = path.Remove(table.Id);
            }
        }

        private async Task<string?> InsertAsync(Table table, Dictionary<string, Value> fixedValues, CancellationToken cancellationToken)
        {
            var columns = table.Columns.Where(column => !column.Generated).ToList();
            var expressions = table.Checks.Select(check => check.Definition).Concat(candidateChecks[table.Name]).ToList();
            var candidates = columns
                .Select(column => fixedValues.TryGetValue(column.Name, out var value) ? [value] : (IReadOnlyList<Value>)Candidates(column, madeRequired.Contains((table.Name, column.Name)), Hints.For(column.Name, expressions, validationFunctions)))
                .ToList();
            if (columns.Zip(candidates).FirstOrDefault(pair => pair.Second.Count is 0) is { First: { } impossible })
            {
                return $"{table.Name}.{SqlModelName.Bracket(impossible.Name)} is {impossible.Type} NOT NULL with no default, which the seed cannot generate.";
            }

            var indices = new int[columns.Count];
            var lastError = "";
            for (var attempt = 0; attempt < MaximumAttempts; attempt++)
            {
                try
                {
                    await ExecuteInsertAsync(table, columns, candidates, indices, cancellationToken).ConfigureAwait(false);
                    _ = Inserted.Add(table.Name);
                    return null;
                }
                catch (SqlException exception) when (!cancellationToken.IsCancellationRequested)
                {
                    lastError = exception.Errors.Cast<SqlError>().FirstOrDefault()?.Message ?? exception.Message;
                    var culprits = Culprits(exception, table, columns);
                    if (culprits.Count is 0 || !Advance(indices, candidates, culprits))
                    {
                        return $"{table.Name}: {lastError}";
                    }
                }
            }

            return $"{table.Name}: no generated row satisfied it in {MaximumAttempts} attempts. The last error: {lastError}";
        }

        private async Task ExecuteInsertAsync(Table table, List<Column> columns, List<IReadOnlyList<Value>> candidates, int[] indices, CancellationToken cancellationToken)
        {
            using var command = connection.CreateCommand();
            command.CommandTimeout = 60;
            var names = new List<string>();
            var values = new List<string>();
            for (var index = 0; index < columns.Count; index++)
            {
                var value = candidates[index][indices[index]];
                if (value.IsDefault)
                {
                    continue;
                }

                names.Add(SqlModelName.Bracket(columns[index].Name));
                if (value.Expression is { } expression)
                {
                    values.Add(expression);
                    continue;
                }

                var parameter = command.Parameters.AddWithValue($"@p{index}", value.Parameter ?? DBNull.Value);
                if (value.Parameter is DateTime)
                {
                    // datetime would round a datetime2 key read from a parent.
                    parameter.SqlDbType = SqlDbType.DateTime2;
                }

                values.Add(parameter.ParameterName);
            }

            command.CommandText = names.Count is 0
                ? $"insert into {table.Name} default values;"
                : $"insert into {table.Name} ({string.Join(", ", names)}) values ({string.Join(", ", values)});";
            _ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private async Task<bool> HasRowsAsync(Table table, CancellationToken cancellationToken)
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"select case when exists (select 1 from {table.Name}) then 1 else 0 end;";
            return (int)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))! is 1;
        }

        // A unique key can contain NULL, but a required foreign key cannot use such a row.
        private async Task<IReadOnlyList<Value>?> ReadKeyAsync(Table table, IReadOnlyList<string> columns, CancellationToken cancellationToken)
        {
            using var command = connection.CreateCommand();
            var names = columns.Select(SqlModelName.Bracket).ToArray();
            var complete = string.Join(" and ", names.Select(name => $"{name} is not null"));
            command.CommandText = $"select top (1) {string.Join(", ", names)} from {table.Name} where {complete};";
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
                    ? [.. Enumerable.Range(0, columns.Count).Select(index => new Value(reader.GetValue(index)))]
                    : null;
            }
        }
    }

    // The columns an insert error names: through the CHECK constraint it names, or directly.
    private static List<int> Culprits(SqlException exception, Table table, List<Column> columns)
    {
        var names = new List<string>();
        foreach (SqlError error in exception.Errors)
        {
            if (error.Number is 547 && CheckConstraintMessage().Match(error.Message) is { Success: true } check)
            {
                names.AddRange(table.Checks.Where(constraint => constraint.Name == check.Groups["name"].Value).SelectMany(constraint => constraint.Columns));
            }
            else if (error.Number is 515 or 2628 && ColumnMessage().Match(error.Message) is { Success: true } column)
            {
                names.Add(column.Groups["name"].Value);
            }
        }

        return [.. columns.Select((column, index) => (column, index)).Where(pair => names.Contains(pair.column.Name, StringComparer.Ordinal)).Select(pair => pair.index)];
    }

    // Move to the next combination of values for the columns named by the error.
    private static bool Advance(int[] indices, List<IReadOnlyList<Value>> candidates, List<int> culprits)
    {
        foreach (var index in culprits)
        {
            if (indices[index] + 1 < candidates[index].Count)
            {
                indices[index]++;
                return true;
            }

            indices[index] = 0;
        }

        return false;
    }

    private static List<Value> Candidates(Column column, bool nullFirst, Hints hints)
    {
        var candidates = new List<Value>();
        if (column.HasDefault)
        {
            candidates.Add(Value.Default);
        }

        if (column.Nullable)
        {
            candidates.Insert(nullFirst ? 0 : candidates.Count, Value.Null);
        }

        candidates.AddRange(Typed(column, hints));
        return candidates;
    }

    private static IEnumerable<Value> Typed(Column column, Hints hints)
    {
        switch (column.Type)
        {
            case "char" or "nchar" or "varchar" or "nvarchar" or "sysname" or "text" or "ntext":
                return Strings(column, hints).Select(text => new Value(text));
            case "tinyint" or "smallint" or "int" or "bigint":
                // Try a high key before the low ones that a deployment script may insert.
                var (minimum, maximum, high) = column.Type switch
                {
                    "tinyint" => (0m, 255m, 250m),
                    "smallint" => (-32768m, 32767m, 32001m),
                    "int" => (-2147483648m, 2147483647m, 999900001m),
                    _ => (-9223372036854775808m, 9223372036854775807m, 999900000001m),
                };
                return hints.Numbers.Select(decimal.Truncate)
                    .Concat(hints.LowerBounds.Select(bound => bound.Strict ? Next(decimal.Floor(bound.Value)) : decimal.Ceiling(bound.Value)))
                    .Concat([high, 1m, 0m])
                    .Where(number => number >= minimum && number <= maximum)
                    .Distinct()
                    .Select(number => new Value(column.Type switch
                    {
                        "tinyint" => (object)(byte)number,
                        "smallint" => (short)number,
                        "int" => (int)number,
                        _ => (long)number,
                    }));
            case "decimal" or "numeric" or "money" or "smallmoney" or "float" or "real":
                return hints.Numbers
                    .Concat(hints.LowerBounds.Select(bound => bound.Strict ? Next(bound.Value) : bound.Value))
                    .Concat([0m, 1m])
                    .Distinct()
                    .Select(number => new Value(number));
            case "bit":
                return hints.Numbers.Where(number => number is 0 or 1).Concat([1m, 0m]).Distinct().Select(number => new Value(number is 1));
            case "date" or "datetime" or "datetime2" or "smalldatetime":
                return [new Value(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified)), new Value(new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Unspecified))];
            case "datetimeoffset":
                return [new Value(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)), new Value(new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero))];
            case "time":
                return [new Value(TimeSpan.Zero), new Value(TimeSpan.FromHours(1))];
            case "uniqueidentifier":
                return [new Value(Guid.Parse("ffffffff-ffff-4fff-bfff-fffffffffff1"))];
            case "binary":
                return [new Value(new byte[Math.Max(1, column.MaxLength)])];
            case "varbinary" or "image":
                return [new Value(new byte[] { 0 })];
            case "xml":
                return [new Value("<z />")];
            case "json":
                return [new Value(Expression: "cast(N'{}' as json)"), new Value(Expression: "cast(N'[]' as json)")];
            case "vector":
                var dimensions = Math.Max(1, (column.MaxLength - 8) / 4);
                return [new Value(Expression: $"cast(N'[{string.Join(',', Enumerable.Repeat("0", dimensions))}]' as vector({dimensions.ToString(CultureInfo.InvariantCulture)}))")];
            case "hierarchyid":
                return [new Value(Expression: "cast(N'/1/' as hierarchyid)"), new Value(Expression: "hierarchyid::GetRoot()")];
            case "geography":
                return [new Value(Expression: "geography::Point(0, 0, 4326)")];
            case "geometry":
                return [new Value(Expression: "geometry::Point(0, 0, 0)")];
            case "sql_variant":
                return [new Value(1)];
            default:
                return [];
        }
    }

    // The largest decimal has no next value, and is then tried as it is.
    private static decimal Next(decimal value) => value > decimal.MaxValue - 1 ? value : value + 1;

    private static IEnumerable<string> Strings(Column column, Hints hints)
    {
        var unicode = column.Type is "nchar" or "nvarchar" or "sysname" or "ntext";
        var fixedLength = column.Type is "char" or "nchar";
        var capacity = column.Type is "text" or "ntext" || column.MaxLength < 0 ? 4000 : unicode ? column.MaxLength / 2 : column.MaxLength;
        var width = Math.Min(capacity, Math.Max(3, hints.MinimumLength));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in hints.Strings.Concat([new string('z', width), new string('Z', width)]).Concat(s_strings))
        {
            // A fixed-length column pads with spaces. An equal literal passes over those, and a `like` ending in a class
            // does not, so a value is tried as it is and then filled to the column's width.
            foreach (var fitted in fixedLength && value.Length is > 0 && value.Length < capacity ? (string[])[value, value.PadRight(capacity, value[^1])] : [value])
            {
                var fits = fitted.Length <= capacity && (unicode || column.MaxLength < 0 || Encoding.UTF8.GetByteCount(fitted) <= column.MaxLength);
                if (fits && seen.Add(fitted))
                {
                    yield return fitted;
                }
            }
        }
    }

    [GeneratedRegex("CHECK constraint \"(?<name>[^\"]+)\"", RegexOptions.CultureInvariant)]
    private static partial Regex CheckConstraintMessage();

    [GeneratedRegex("column '(?<name>[^']+)'", RegexOptions.CultureInvariant)]
    private static partial Regex ColumnMessage();

    /// <summary>
    /// What a column's CHECK expressions say about the values it takes: literals it is compared
    /// equal to or listed in, lower bounds, a minimum length, <c>like</c> patterns and validation
    /// functions. It reads the text loosely, and passes over a number too large to hold, because a hint
    /// only orders the values tried.
    /// </summary>
    private sealed partial record Hints(List<string> Strings, List<decimal> Numbers, List<(decimal Value, bool Strict)> LowerBounds, int MinimumLength)
    {
        private const string Literal = @"N?'(?:[^']|'')*'|[-+]?\d+(?:\.\d+)?";

        public static Hints For(string column, IEnumerable<string> expressions, IReadOnlyDictionary<string, IReadOnlyList<string>> validationFunctions)
        {
            var hints = new Hints([], [], [], 0);
            var reference = ColumnReference(column);
            foreach (var expression in expressions.Where(expression => Regex.IsMatch(expression, reference, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
            {
                foreach (Match match in Regex.Matches(expression,
                    $@"{reference}\s*=\s*\(*\s*(?<v>{Literal})|(?<v>{Literal})\s*\)*\s*=\s*{reference}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                {
                    hints.Add(match.Groups["v"].Value);
                }

                foreach (Match match in Regex.Matches(expression, $@"{reference}\s+in\s*\((?<list>[^)]*)\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                {
                    foreach (Match literal in Regex.Matches(match.Groups["list"].Value, Literal, RegexOptions.CultureInvariant))
                    {
                        hints.Add(literal.Value);
                    }
                }

                foreach (Match match in Regex.Matches(expression,
                    $@"{reference}\s*(?<op>>=|>)\s*\(*\s*(?<v>[-+]?\d+(?:\.\d+)?)|(?<v>[-+]?\d+(?:\.\d+)?)\s*\)*\s*(?<op><=|<)\s*{reference}",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                {
                    if (decimal.TryParse(match.Groups["v"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var bound))
                    {
                        hints.LowerBounds.Add((bound, match.Groups["op"].Value.Length is 1));
                    }
                }

                foreach (Match match in Regex.Matches(expression,
                    $@"len\s*\(\s*{reference}\s*\)\s*(?<op>>=|>)\s*\(*\s*(?<v>\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                {
                    // No column is longer than this, so a longer minimum is never met.
                    if (int.TryParse(match.Groups["v"].Value, CultureInfo.InvariantCulture, out var length) && length < int.MaxValue)
                    {
                        hints = hints with { MinimumLength = Math.Max(hints.MinimumLength, length + (match.Groups["op"].Value.Length is 1 ? 1 : 0)) };
                    }
                }

                foreach (Match match in Regex.Matches(expression, $@"{reference}\s+like\s+N?'(?<p>(?:[^']|'')*)'", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                {
                    if (FromLikePattern(match.Groups["p"].Value.Replace("''", "'", StringComparison.Ordinal)) is { } simplest)
                    {
                        hints.Strings.Add(simplest);
                    }
                }

                foreach (Match match in Regex.Matches(expression, $@"\[?(?<f>[A-Za-z_]\w*)\]?\s*\(\s*{reference}\s*\)", RegexOptions.CultureInvariant))
                {
                    var function = match.Groups["f"].Value;
                    if (function.Equals("isjson", StringComparison.OrdinalIgnoreCase))
                    {
                        hints.Strings.AddRange(s_jsonStrings);
                    }

                    // The settings may hold a dictionary that is case-sensitive.
                    hints.Strings.AddRange(validationFunctions.Where(pair => pair.Key.Equals(function, StringComparison.OrdinalIgnoreCase)).SelectMany(pair => pair.Value));
                }
            }

            return hints;
        }

        private void Add(string literal)
        {
            if (literal.EndsWith('\'', StringComparison.Ordinal))
            {
                Strings.Add(literal[(literal.IndexOf('\'', StringComparison.Ordinal) + 1)..^1].Replace("''", "'", StringComparison.Ordinal));
            }
            // A float column can be compared with a number that no decimal holds.
            else if (decimal.TryParse(literal, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            {
                Numbers.Add(number);
                Strings.Add(number.ToString(CultureInfo.InvariantCulture));
            }
        }

        // The column bracketed, as SQL Server stores an expression, or bare, as a model may write it.
        private static string ColumnReference(string column)
        {
            var bracketed = Regex.Escape(SqlModelName.Bracket(column));
            return IdentifierPattern().IsMatch(column)
                ? $@"(?:{bracketed}|(?<![\w@#$\[.]){Regex.Escape(column)}(?![\w@#$\]]))"
                : bracketed;
        }

        // A `like` pattern's simplest match: a class gives its first character, `_` a letter, `%` nothing.
        private static string? FromLikePattern(string pattern)
        {
            var text = new StringBuilder();
            for (var index = 0; index < pattern.Length; index++)
            {
                switch (pattern[index])
                {
                    case '%':
                        break;
                    case '_':
                        _ = text.Append('z');
                        break;
                    case '[':
                        var close = pattern.IndexOf(']', index + 1, StringComparison.Ordinal);
                        if (close < 0 || close == index + 1 || pattern[index + 1] is '^')
                        {
                            return null;
                        }

                        _ = text.Append(pattern[index + 1]);
                        index = close;
                        break;
                    default:
                        _ = text.Append(pattern[index]);
                        break;
                }
            }

            return text.ToString();
        }

        [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*\z", RegexOptions.CultureInvariant)]
        private static partial Regex IdentifierPattern();
    }
}
