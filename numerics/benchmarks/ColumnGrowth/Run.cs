#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../../src/Axiotypic.DataFrames.Csv/Axiotypic.DataFrames.Csv.csproj
#:package Microsoft.Data.Sqlite
#:include Sources.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using Axiotypic.DataFrames.Csv;
using Axiotypic.DataFrames.Import;
using Microsoft.Data.Sqlite;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Length is not (5 or 6) || args[1] is not ("isolated" or "repeated" or "current" or "blocks"))
{
    throw new ArgumentException("Supply the alternative import DLL, mode, group, pairs, run and optional baseline DLL.");
}

bool isolated = args[1] == "isolated";
bool separate = args[1] is "current" or "blocks";
string mode = separate ? "separate" : args[1];
var cases = Cases(args[2]).ToArray();
int pairs = int.Parse(args[3], CultureInfo.InvariantCulture);
int run = int.Parse(args[4], CultureInfo.InvariantCulture);
ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pairs);
string current = args.Length == 6 ? Path.GetFullPath(args[5]) : typeof(FrameRows).Assembly.Location;
string blocks = Path.GetFullPath(args[0]);
string currentCsv = Reader(current, typeof(CsvFrames).Assembly.Location);
string blocksCsv = Reader(blocks, currentCsv);
if (File.ReadAllBytes(current).AsSpan().SequenceEqual(File.ReadAllBytes(blocks))
    && File.ReadAllBytes(currentCsv).AsSpan().SequenceEqual(File.ReadAllBytes(blocksCsv)))
{
    throw new ArgumentException("Expected different builds of the import library or CSV reader.");
}

// Each version loads its own import and CSV assemblies. Paired reads share the runtime and SQLite driver.
bool reverse = run % 2 == 0;
bool blocksFirst = separate ? args[1] == "blocks" : reverse;
var first = blocksFirst ? Load(blocks, blocksCsv) : Load(current, currentCsv);
var second = separate ? null : blocksFirst ? Load(current, currentCsv) : Load(blocks, blocksCsv);
using var db = new SqliteConnection("Data Source=:memory:");
if (cases.Any(c => c.Path == "sqlite"))
{
    Populate(db, cases.Max(c => c.Rows));
}

string[] names = [.. Enumerable.Range(0, 1_000).Select(i => $"site{i:D3}")];
using var process = Process.GetCurrentProcess();
Console.Out.WriteLine("run,mode,path,type,rows,batch,pair,version,ms,allocated,kept,pause_ms,cpu_ms");
foreach (var (path, type, rows, batch) in reverse ? cases.Reverse() : cases)
{
    int[] ids = Enumerable.Range(0, rows).ToArray();
    byte[] csv = path == "csv" ? Encode(type, ids, names) : [];
    var a = first(path, type, batch, ids, names, csv, db);
    var b = second is null ? a : second(path, type, batch, ids, names, csv, db);
    int warmups = separate ? 12 : 4;
    for (int pair = -warmups; pair < pairs; pair++)
    {
        for (int slot = 0; slot < (separate ? 1 : 2); slot++)
        {
            bool useFirst = separate || (pair & 1) == slot;
            var (read, check) = useFirst ? a : b;
            var (ms, allocated, kept, pause, cpu) = Measure(process, read, check, isolated);
            if (pair >= 0)
            {
                string version = useFirst == blocksFirst ? "blocks" : "current";
                Console.Out.WriteLine($"{run},{mode},{path},{type},{rows},{batch},{pair},{version},"
                    + $"{ms:F5},{allocated},{kept},{pause:F5},{cpu:F5}");
            }
        }
    }
}

static string Reader(string path, string fallback)
{
    string csv = Path.Combine(Path.GetDirectoryName(path)!, "Axiotypic.DataFrames.Csv.dll");
    return File.Exists(csv) ? csv : fallback;
}

static Factory Load(string path, string csv)
{
    var context = new AssemblyLoadContext(path);
    context.LoadFromAssemblyPath(path);
    context.LoadFromAssemblyPath(csv);
    var app = context.LoadFromAssemblyPath(typeof(Sources).Assembly.Location);
    var factory = app.GetType(nameof(Sources), throwOnError: true)!.GetMethod(nameof(Sources.Create))!;
    return factory.CreateDelegate<Factory>();
}

// The previous result must be unreachable before the next measurement. Verify outside both timers.
[MethodImpl(MethodImplOptions.NoInlining)]
static (double Ms, long Allocated, long? Kept, double Pause, double Cpu) Measure(
    Process process, Func<object> read, Action<object> check, bool isolated)
{
    long live = isolated ? GC.GetTotalMemory(forceFullCollection: true) : 0;
    var cpu = process.TotalProcessorTime;
    var paused = GC.GetTotalPauseDuration();
    long before = GC.GetAllocatedBytesForCurrentThread();
    long start = Stopwatch.GetTimestamp();
    object result = read();
    var elapsed = Stopwatch.GetElapsedTime(start);
    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    var pause = GC.GetTotalPauseDuration() - paused;
    var used = process.TotalProcessorTime - cpu;
    long? kept = isolated ? GC.GetTotalMemory(forceFullCollection: true) - live : null;
    check(result);
    GC.KeepAlive(result);
    return (elapsed.TotalMilliseconds, allocated, kept, pause.TotalMilliseconds, used.TotalMilliseconds);
}

static IEnumerable<(string Path, string Type, int Rows, int Batch)> Cases(string group)
{
    if (group == "mixed")
    {
        yield return ("csv", "mixed", 1_000_000, 0);
        yield break;
    }

    if (group == "csv")
    {
        foreach (var item in Cases("large").Where(item => item.Path == "csv"))
        {
            yield return item;
        }

        yield break;
    }

    if (group == "sizes")
    {
        foreach (int size in new[] { 100_000, 524_288, 524_289, 750_000, 1_048_576 })
        {
            yield return ("csv", "mixed", size, 0);
        }

        yield break;
    }

    if (group == "focus")
    {
        foreach (var item in Cases("large"))
        {
            if (item is ("iterator", "int" or "double" or "decimal" or "optional" or "text" or "mixed", _, 0)
                or ("csv", "decimal" or "mixed" or "converted", _, 0)
                or ("array", "int", _, 0) or ("sqlite", "text", _, 0))
            {
                yield return item;
            }
        }

        yield break;
    }

    if (group == "edges")
    {
        int[] sizes = [4_096, 16_384, 16_385, 32_768, 65_535, 65_536, 65_537, 131_072, 1_048_576, 1_048_577];
        foreach (int size in sizes)
        {
            yield return ("iterator", "int", size, 0);
            yield return ("iterator", "decimal", size, 0);
            yield return ("csv", "double", size, 0);
        }

        yield break;
    }

    int rows = group switch
    {
        "large" => 1_000_000,
        "medium" => 100_000,
        "check" => 32_771,
        _ => throw new ArgumentException("Use large, medium, edges, focus, mixed, sizes, csv or check.", nameof(group)),
    };

    foreach (string type in new[] { "bool", "int", "double", "decimal", "optional", "text", "mixed" })
    {
        yield return ("csv", type, rows, 0);
        yield return ("iterator", type, rows, 0);
    }

    yield return ("csv", "converted", rows, 0);
    yield return ("array", "int", rows, 0);
    yield return ("array", "mixed", rows, 0);
    yield return ("report", "int", rows, 0);
    yield return ("async", "int", rows, 0);
    foreach (int batch in new[] { 4_096, 65_536 })
    {
        yield return ("async", "int", rows, batch);
        yield return ("csv", "double", rows, batch);
    }

    foreach (string type in new[] { "long", "double", "text", "mixed" })
    {
        yield return ("sqlite", type, rows, 0);
    }

    yield return ("sqlite", "long", rows, 65_536);
}

static byte[] Encode(string type, int[] ids, string[] names)
{
    var text = new StringBuilder(type == "mixed" ? "id,hours,site\n" : "v\n");
    foreach (int i in ids)
    {
        string site = names[i % names.Length];
        switch (type)
        {
            case "bool": text.Append(i % 2 == 0); break;
            case "int": text.Append(i); break;
            case "double": text.Append(i).Append(".5"); break;
            case "decimal": text.Append(i).Append(".25"); break;
            case "optional":
                if (i % 10 != 0)
                {
                    text.Append(i).Append(".25");
                }

                break;
            case "mixed": text.Append(i).Append(',').Append(i).Append(".5,").Append(site); break;
            default: text.Append(site); break;
        }

        text.Append('\n');
    }

    return Encoding.UTF8.GetBytes(text.ToString());
}

static void Populate(SqliteConnection db, int rows)
{
    db.Open();
    using var command = db.CreateCommand();
    command.CommandText = """
        create table visits (id integer primary key, hours real, site text) strict;
        with recursive ids(i) as (select 0 union all select i + 1 from ids where i + 1 < $rows)
        insert into visits select i, i + 0.5, printf('site%03d', i % 1000) from ids;
        """;
    command.Parameters.AddWithValue("$rows", rows);
    command.ExecuteNonQuery();
}

internal delegate (Func<object> Read, Action<object> Check) Factory(string path, string type, int batch,
    int[] ids, string[] names, byte[] csv, SqliteConnection db);
