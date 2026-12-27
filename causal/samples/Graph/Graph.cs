#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Causal/Axiotypic.Causal.csproj
#:include Survey.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Samples;

Console.WriteLine(Survey.Explain());
