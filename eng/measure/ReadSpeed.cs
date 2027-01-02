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

// What the library does now. Usage: ReadSpeed <test program> <repeats> <busy programs for each processor>
const int Total = 16 * 1024 * 1024;
const int Limit = 60;
var command = new ProcessCommand(args[0], [$"no-line-end:{Total}"]) { Timeout = TimeSpan.FromSeconds(Limit), GracePeriod = TimeSpan.Zero };
var repeats = int.Parse(args[1]);
var cores = Environment.ProcessorCount;
var runner = new ProcessRunner();
(string Name, Func<Task> Run)[] ways =
[
    ("RunAsync", () => runner.RunAsync(command)),
    ("RunForEachLineAsync", () => runner.RunForEachLineAsync(command, (_, _) => ValueTask.CompletedTask)),
    ("RunForBytesAsync", () => runner.RunForBytesAsync(command)),
    ("(start only)", () => runner.RunAsync(new ProcessCommand(args[0], ["exit:0"]))),
];
Console.WriteLine($"{System.Runtime.InteropServices.RuntimeInformation.OSDescription} {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture} cores={cores} {Environment.Version}");
List<Process> hogs = [];
for (var i = 0; i < (int)(double.Parse(args[2]) * cores); i++)
{
    hogs.Add(Process.Start(Environment.ProcessPath!, ["hog"]));
}

try
{
    var times = ways.ToDictionary(way => way.Name, _ => new List<long>());
    for (var repeat = 0; repeat < repeats; repeat++)
    {
        foreach (var way in ways)
        {
            var watch = Stopwatch.StartNew();
            try
            {
                await way.Run();
            }
            catch (ProcessTimeoutException)
            {
            }

            times[way.Name].Add(watch.ElapsedMilliseconds);
        }
    }

    foreach (var (name, all) in times)
    {
        Console.WriteLine($"RESULT {hogs.Count,3} {name,-20} median {all.Order().ElementAt(all.Count / 2),6} max {all.Max(),6} ms  over 5 s {all.Count(ms => ms > 5000)}/{all.Count}  all {string.Join(' ', all)}");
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
