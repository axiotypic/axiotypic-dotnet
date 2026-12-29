#!/usr/bin/env -S dotnet --
#:include ../HunterData.cs
#:property IsPackable=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian;

var directory = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
var checksum = HunterData.Verify(File.ReadAllText(Path.Combine(directory, "hunters.csv")));
Console.WriteLine($"C45 readings agree for 38 hunters and 1302 trips. SHA-256 {checksum}");
