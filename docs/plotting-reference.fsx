// Run with dotnet fsi --warnaserror+ --exec docs/plotting-reference.fsx after a Release build.
#I "../numerics/test/Axiotypic.Statistics.FSharp.Tests/bin/Release/net11.0"
#r "System.Numerics.Tensors.dll"
#r "Axiotypic.Collections.dll"
#r "Axiotypic.Numerics.dll"
#r "Axiotypic.DataFrames.dll"
#r "Axiotypic.Statistics.dll"
#r "Axiotypic.Statistics.FSharp.dll"

open System
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.FSharp

let check label condition =
    if not condition then failwith label
    printfn "%s" label

let x = [| 0; 1; 10 |]
let y = [| 10.; -7.; 22. |]
let fit = LinearRegression.Fit(ReadOnlySpan<int>(x), ReadOnlySpan<double>(y))
check
    "Fitted endpoints at x = 0 and 10 are 1 and 21"
    (abs (fit.Predict(0.) - 1.) < 1e-12 && abs (fit.Predict(10.) - 21.) < 1e-12)
check
    "Middle observation is 30 units into a 300-unit linear plot"
    (300. * float (x[1] - x[0]) / float (x[2] - x[0]) = 30.)

let sample = Series.Create(y)
check "Linear quartiles" (sample.Quantiles<double>() = [| 1.5; 10.; 16. |])
let stages = CategorySet.CreateOrdered(ReadOnlySpan<int>([| 40; 10; 70 |]))
let answers = Series.Create([| 70; 40; 70 |], "stage", stages)
check "Counts in declared order include the unused level" (answers.CategoryCounts() = [| 1; 0; 2 |])

let times = [| 1M<s>; 1.0000000000000001M<s> |]
let mean: decimal<s> = Measured.meanDecimal times
check
    "Measured mean remains distinct from both endpoints"
    (mean = 1.00000000000000005M<s> && float (times[0] / 1M<s>) = float (times[1] / 1M<s>))
