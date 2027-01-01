#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Causal.Regression/Axiotypic.Causal.Regression.csproj
#:include ../TutoringStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Regression;
using Axiotypic.Content;

var result = TutoringStudy.Compare().FitLogistic();

using var page = new ConsoleContentWriter(Console.Out);
page.Write(result);
