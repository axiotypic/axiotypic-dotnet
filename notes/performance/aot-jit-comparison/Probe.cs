#!/usr/bin/env -S dotnet --
#:property IsPackable=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

// A file-based app can disable dynamic code while still running on CoreCLR.
Console.WriteLine($"{RuntimeInformation.FrameworkDescription} "
    + $"compiledDynamicCode={RuntimeFeature.IsDynamicCodeCompiled} "
    + $"dynamicCode={RuntimeFeature.IsDynamicCodeSupported} vector256={Vector256.IsHardwareAccelerated}");
using var self = Process.GetCurrentProcess();
foreach (ProcessModule module in self.Modules)
{
    if (module.ModuleName is "coreclr.dll" or "clrjit.dll")
    {
        Console.WriteLine(module.ModuleName);
    }
}
