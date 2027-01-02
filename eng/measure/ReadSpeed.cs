// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#:project ../../commandline/src/Axiotypic.Processes/Axiotypic.Processes.csproj
#:property PublishAot=false
#:property EnforceCodeStyleInBuild=false
#:property RunAnalyzers=false
#:property NoWarn=$(NoWarn);CA1031;CA1305;CA1849;CA2007;CA5394;CS1591;IDE0005;CA1303;CA1416;CA1050;CA1852

using System.Diagnostics;
using Axiotypic.Processes;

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
Console.WriteLine("hogs way          ms      reads  median-bytes  max-bytes  sync-reads  wait-ms:p50 p90 p99 max");
foreach (var load in (double[])[0, 1, 2, 4])
{
    List<Process> hogs = [];
    for (var i = 0; i < (int)(load * cores); i++)
    {
        hogs.Add(Process.Start(Environment.ProcessPath!, ["hog"]));
    }

    try
    {
        for (var repeat = 0; repeat < repeats; repeat++)
        {
            foreach (var size in (int[])[4096, 16384, 32768, 65536, 262144])
            {
                await RawAsync(hogs.Count, size, isBlocking: false);
            }

            await RawAsync(hogs.Count, 65536, isBlocking: true);
            var watch = Stopwatch.StartNew();
            await new ProcessRunner().RunForEachLineAsync(new ProcessCommand(program, [$"no-line-end:{Total}"]), (_, _) => ValueTask.CompletedTask);
            Console.WriteLine($"{hogs.Count,4} lines      {watch.ElapsedMilliseconds,6}");
            watch.Restart();
            await new ProcessRunner().RunForBytesAsync(new ProcessCommand(program, [$"no-line-end:{Total}"]));
            Console.WriteLine($"{hogs.Count,4} bytes      {watch.ElapsedMilliseconds,6}");
            watch.Restart();
            await new ProcessRunner().RunAsync(new ProcessCommand(program, [$"no-line-end:{Total}"]));
            Console.WriteLine($"{hogs.Count,4} text       {watch.ElapsedMilliseconds,6}");
            watch.Restart();
            await new ProcessRunner().RunAsync(new ProcessCommand(program, ["exit:0"]));
            Console.WriteLine($"{hogs.Count,4} start-only {watch.ElapsedMilliseconds,6}");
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

async Task RawAsync(int hogCount, int size, bool isBlocking)
{
    using var process = Process.Start(new ProcessStartInfo(program, [$"no-line-end:{Total}"]) { RedirectStandardOutput = true })!;
    var stream = process.StandardOutput.BaseStream;
    var (sizes, waits, sync) = (new List<int>(), new List<double>(), 0);
    var buffer = new byte[size];
    Stopwatch? watch = null;

    void Add(int count, long start)
    {
        // The first read waits for the program to start.
        watch ??= Stopwatch.StartNew();
        sizes.Add(count);
        waits.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }

    if (isBlocking)
    {
        var thread = new Thread(() =>
        {
            while (true)
            {
                var start = Stopwatch.GetTimestamp();
                var count = stream.Read(buffer, 0, size);
                if (count is 0)
                {
                    return;
                }

                Add(count, start);
            }
        });
        thread.Start();
        thread.Join();
    }
    else
    {
        while (true)
        {
            var start = Stopwatch.GetTimestamp();
            var reading = stream.ReadAsync(buffer);
            var isSync = reading.IsCompleted;
            var count = await reading.ConfigureAwait(false);
            if (count is 0)
            {
                break;
            }

            sync += isSync ? 1 : 0;
            Add(count, start);
        }
    }

    var elapsed = watch!.ElapsedMilliseconds;
    waits.RemoveAt(0);
    sizes.Sort();
    waits.Sort();
    double At(double part) => waits.Count is 0 ? 0 : waits[(int)(part * (waits.Count - 1))];
    Console.WriteLine($"{hogCount,4} {(isBlocking ? "blk" : "raw")}-{size,-6} {elapsed,6} {sizes.Count,10} {sizes[sizes.Count / 2],13} {sizes[^1],10} {sync,11}  {At(.5):F2} {At(.9):F2} {At(.99):F2} {At(1):F1}");
}
