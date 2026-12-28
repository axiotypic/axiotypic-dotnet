#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:include Replication.cs
#:include ReplicationResults.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using NutsMemory;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
var study = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
try
{
    switch (args)
    {
        case ["run" or "smoke", var output]:
            Replication.Run(study, output, args[0] == "smoke");
            break;
        case ["compare", var measurements, var destination]:
            ReplicationResults.Compare(Path.Combine(study, "ownership.csv"), measurements, destination);
            break;
        default:
            Console.Error.WriteLine("""
                dotnet run --file notes/performance/nuts-memory/Replicate.cs -c Release --
                  smoke <new-directory>                      Check all four builds on one model and seed.
                  run <new-directory>                        Time 480 fits and compare with the original run.
                  compare <ownership.csv> <new-directory>    Compare a saved full run without sampling.
                """);
            return args is ["--help"] ? 0 : 1;
    }
}
catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException
    or UnauthorizedAccessException or System.ComponentModel.Win32Exception or ArgumentException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

return 0;
