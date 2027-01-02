#!/usr/bin/env -S dotnet fsi
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#load "../../../eng/samples/Sample.fs"
#load "../BuildRegression.fs"
#load "../References.fsx"

#r "Axiotypic.Statistics.Regression.dll"
#r "Axiotypic.Causal.Regression.dll"

#load "../TutoringStudy.fs"

open System
open Axiotypic.Causal.Regression
open Axiotypic.Content

let result = (TutoringStudy.compareTutoring ()).FitLogistic()

do
    use page = new ConsoleContentWriter(Console.Out)
    page.Write result
