// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Csv;
using Axiotypic.DataFrames.Import;
using Microsoft.Data.Sqlite;

internal static class Sources
{
    // Bind in the same load context as the import library under test. Only delegates cross contexts.
    public static (Func<object> Read, Action<object> Check) Create(string path, string type, int batch,
        int[] ids, string[] names, byte[] csv, SqliteConnection db)
    {
        if (path == "report")
        {
            return Report(ids);
        }

        if (type == "mixed")
        {
            var id = Col.Named<long>("id");
            var hours = Col.Named<double>("hours");
            var site = Col.Named<string>("site");
            var mapping = FrameRows.For<int>().Column(id, i => (long)i).Column(hours, i => i + 0.5)
                .Column(site, i => names[i % names.Length]);
            return Bind(FrameSchema.Create(id, hours, site), mapping, CsvOptions.Invariant, (frame, offset) =>
            {
                Verify(frame, id, offset, i => (long)i);
                Verify(frame, hours, offset, i => i + 0.5);
                Verify(frame, site, offset, i => names[i % names.Length]);
            });
        }

        return type switch
        {
            "bool" => Single<bool>(i => i % 2 == 0),
            "int" => Single<int>(i => i),
            "long" => Single<long>(i => i),
            "double" => Single<double>(i => i + 0.5),
            "decimal" => Single<decimal>(i => i + 0.25m),
            "optional" => Single<NaValue<decimal>>(i => i % 10 == 0 ? NaValue<decimal>.Na : i + 0.25m),
            "text" or "converted" => Single<string>(i => names[i % names.Length]),
            _ => throw new ArgumentException("Unknown column type.", nameof(type)),
        };

        (Func<object>, Action<object>) Single<T>(Func<int, T> value) where T : IEquatable<T>
        {
            var column = Col.Named<T>("v");
            var schema = type == "converted"
                ? FrameSchema.Create(Col.Named<string>("v").Import().ConvertFrom<string>(static s => s))
                : FrameSchema.Create(column);
            var options = type == "optional"
                ? CsvOptions.Invariant.WithMissingTokens(column, "")
                : CsvOptions.Invariant;
            return Bind(schema, FrameRows.For<int>().Column(column, value), options,
                (frame, offset) => Verify(frame, column, offset, value));
        }

        (Func<object>, Action<object>) Bind(FrameSchema schema, FrameMapping<int> mapping, CsvOptions options,
            Action<ReadOnlyDataFrame, int> verify)
        {
            Func<object> read = path switch
            {
                "csv" => ReadCsv,
                "sqlite" => ReadDatabase,
                "array" => () => mapping.Read(ids),
                "iterator" => () => mapping.Read(Stream(ids)),
                "async" => ReadAsyncSource,
                _ => throw new ArgumentException("Unknown import path.", nameof(path)),
            };
            return (read, Check);

            object ReadCsv()
            {
                using var input = new MemoryStream(csv, writable: false);
                return batch == 0 ? CsvFrames.ReadFrame(input, schema, options)
                    : Collect(CsvFrames.ReadBatchesAsync(input, schema, batch, options, CancellationToken.None));
            }

            object ReadDatabase()
            {
                using var command = db.CreateCommand();
                switch (type)
                {
                    case "long":
                        command.CommandText = "select id as v from visits order by id limit $rows";
                        break;
                    case "double":
                        command.CommandText = "select hours as v from visits order by id limit $rows";
                        break;
                    case "text":
                        command.CommandText = "select site as v from visits order by id limit $rows";
                        break;
                    default:
                        command.CommandText = "select id, hours, site from visits order by id limit $rows";
                        break;
                }

                command.Parameters.AddWithValue("$rows", ids.Length);
                using var reader = command.ExecuteReader();
                return batch == 0 ? reader.ReadFrame(schema)
                    : Collect(reader.ReadBatchesAsync(schema, batch, CancellationToken.None));
            }

            object ReadAsyncSource()
            {
                var source = ids.ToAsyncEnumerable();
                if (batch != 0)
                {
                    return Collect(mapping.ReadBatchesAsync(source, batch, CancellationToken.None));
                }

                var pending = mapping.ReadAsync(source, CancellationToken.None);
                Require(pending.IsCompleted);
                return pending.GetAwaiter().GetResult();
            }

            void Check(object result)
            {
                if (batch == 0)
                {
                    var frame = (ReadOnlyDataFrame)result;
                    Require(frame.RowCount == ids.Length);
                    verify(frame, 0);
                    return;
                }

                int offset = 0;
                foreach (var frame in (ReadOnlyDataFrame[])result)
                {
                    Require(frame.RowCount == Math.Min(batch, ids.Length - offset));
                    verify(frame, offset);
                    offset += frame.RowCount;
                }

                Require(offset == ids.Length);
            }
        }
    }

    // Hide the count without changing the values or the backing storage.
    private static IEnumerable<int> Stream(int[] ids)
    {
        foreach (int id in ids)
        {
            yield return id;
        }
    }

    // In-memory sources must complete synchronously for the thread allocation counter to cover the full read.
    private static ReadOnlyDataFrame[] Collect(IAsyncEnumerable<ReadOnlyDataFrame> batches)
    {
        var pending = batches.ToArrayAsync();
        if (!pending.IsCompleted)
        {
            throw new InvalidOperationException("Batch reading must complete on the measuring thread.");
        }

        return pending.GetAwaiter().GetResult();
    }

    private static (Func<object>, Action<object>) Report(int[] ids)
    {
        var column = Col.Named<int>("v");
        var mapping = FrameRows.For<int>().NullableColumn(column.Import(), i => i % 10 == 0 ? null : i);
        return (() => mapping.ReadWithReport(ids), CheckReport);

        void CheckReport(object result)
        {
            var report = (FrameImportResult)result;
            var values = report.Frame.Column(column).AsReadOnlySpan();
            int accepted = 0;
            foreach (int i in ids)
            {
                if (i % 10 != 0)
                {
                    Require(report.SourceIndices[accepted] == i && values[accepted] == i);
                    accepted++;
                }
            }

            Require(report.RecordCount == ids.Length && report.AcceptedCount == accepted
                && report.CountsByReason[FrameImportReason.Missing] == ids.Length - accepted);
        }
    }

    private static void Verify<T>(ReadOnlyDataFrame frame, ColumnRef<T> column, int offset, Func<int, T> expected)
        where T : IEquatable<T>
    {
        var values = frame.Column(column).AsReadOnlySpan();
        for (int i = 0; i < values.Length; i++)
        {
            Require(values[i].Equals(expected(offset + i)));
        }
    }

    private static void Require(bool valid)
    {
        if (!valid)
        {
            throw new InvalidOperationException("Unexpected value, row count, diagnostic or asynchronous completion.");
        }
    }
}
