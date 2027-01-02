// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#:project ../../commandline/src/Axiotypic.Processes/Axiotypic.Processes.csproj
#:property PublishAot=false
#:property EnforceCodeStyleInBuild=false
#:property RunAnalyzers=false
#:property NoWarn=$(NoWarn);CA1031;CA1305;CA1849;CA2007;CA5394;CS1591;IDE0005;CA1303;CA1416;CA1050;CA1852

using System.Diagnostics;
using System.IO.Pipes;

// Temporary, for #2459. Usage: ReadSpeed <test program> <repeats>
if (args[0] is "hog")
{
    while (true)
    {
        Thread.SpinWait(1000);
    }
}

const int Total = 16 * 1024 * 1024;
var program = args[0];
var repeats = int.Parse(args[1]);
var cores = Environment.ProcessorCount;
Console.WriteLine($"{System.Runtime.InteropServices.RuntimeInformation.OSDescription} {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture} cores={cores} {Environment.Version}");
(string Name, int Pipe, int Read, bool IsBlocking)[] ways =
[
    ("now", 0, 32 * 1024, false),
    ("read-64K", 0, 64 * 1024, false),
    ("thread-64K", 0, 64 * 1024, true),
    ("pipe-64K", 64 * 1024, 64 * 1024, false),
    ("pipe-256K", 256 * 1024, 256 * 1024, false),
    ("pipe-1M", 1024 * 1024, 256 * 1024, false),
];
foreach (var load in (double[])[double.Parse(args[2])])
{
    List<Process> hogs = [];
    for (var i = 0; i < (int)(load * cores); i++)
    {
        hogs.Add(Process.Start(Environment.ProcessPath!, ["hog"]));
    }

    try
    {
        var times = ways.ToDictionary(way => way.Name, _ => new List<(long Ms, int Reads, double Wait)>());
        for (var repeat = 0; repeat < repeats; repeat++)
        {
            foreach (var way in ways)
            {
                times[way.Name].Add(await ReadAsync(way.Pipe, way.Read, way.IsBlocking));
            }
        }

        foreach (var (name, runs) in times)
        {
            Console.WriteLine($"RESULT {hogs.Count,3} {name,-10} median {runs.Select(run => run.Ms).Order().ElementAt(runs.Count / 2),6} max {runs.Max(run => run.Ms),6} ms  slow(>1s) {runs.Count(run => run.Ms > 1000)}/{runs.Count}  reads {runs.Min(run => run.Reads)}-{runs.Max(run => run.Reads)}  worst median wait {runs.Max(run => run.Wait):F1} ms  all {string.Join(' ', runs.Select(run => run.Ms))}");
        }
    }
    finally
    {
        foreach (var hog in hogs)
        {
            hog.Kill();
            hog.Dispose();
        }
    }
}

// Ends after 15 seconds, and then gives the time that the rest would take at the same pace.
async Task<(long Ms, int Reads, double Wait)> ReadAsync(int pipeSize, int size, bool isBlocking)
{
    var start = new ProcessStartInfo(program, [$"no-line-end:{Total}"]);
    Stream stream;
    Process process;
    if (pipeSize is 0)
    {
        start.RedirectStandardOutput = true;
        process = Process.Start(start)!;
        stream = process.StandardOutput.BaseStream;
    }
    else
    {
        var name = $"axiotypic-{Guid.NewGuid():N}";
        var server = new NamedPipeServerStream(
            name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance, pipeSize, 0);
        using var writer = File.OpenHandle($@"\\.\pipe\{name}", FileMode.Open, FileAccess.Write, FileShare.Read);
        await server.WaitForConnectionAsync();
        start.StandardOutputHandle = writer;
        process = Process.Start(start)!;
        stream = server;
    }

    using var _ = process;
    await using var __ = stream;
    var buffer = new byte[size];
    var (reads, bytes) = (0, 0L);
    List<double> waits = [];
    Stopwatch? watch = null;
    bool Add(int count, long from)
    {
        // The first read waits for the program to start.
        watch ??= Stopwatch.StartNew();
        reads++;
        bytes += count;
        waits.Add(Stopwatch.GetElapsedTime(from).TotalMilliseconds);
        return count > 0 && watch.ElapsedMilliseconds < 15_000;
    }

    if (isBlocking)
    {
        var thread = new Thread(() =>
        {
            long from;
            do
            {
                from = Stopwatch.GetTimestamp();
            }
            while (Add(stream.Read(buffer, 0, size), from));
        });
        thread.Start();
        thread.Join();
    }
    else
    {
        long from;
        int count;
        do
        {
            from = Stopwatch.GetTimestamp();
            count = await stream.ReadAsync(buffer).ConfigureAwait(false);
        }
        while (Add(count, from));
    }

    var elapsed = watch!.ElapsedMilliseconds;
    try
    {
        process.Kill();
    }
    catch (InvalidOperationException)
    {
    }

    waits.Sort();
    return (bytes < Total ? elapsed * Total / Math.Max(1, bytes) : elapsed, reads, waits[waits.Count / 2]);
}
