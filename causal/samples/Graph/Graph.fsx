#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#r "../../src/Axiotypic.Causal/bin/Release/net11.0/Axiotypic.Causal.dll"
#load "Survey.fs"

open Axiotypic.Causal.Samples

printfn "%s" (Survey.explain ())
