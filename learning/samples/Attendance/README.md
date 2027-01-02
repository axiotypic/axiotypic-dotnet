# Predict a score from attendance

Case 005 visited site A. We know the score was 6, but we have no record of the hours. What score would we
predict using only the first four visits to learn the rule?

| Case | Site | Hours | Score |
| --- | --- | ---: | ---: |
| 001 | A | 0 | 5 |
| 002 | B | 2 | 8 |
| 003 | B | 0 | 6 |
| 004 | A | 2 | 7 |
| 005 | A | missing | 6 |

## Run the sample

Run the [C# file-based app](Attendance.cs) or the [F# script](Attendance.fsx) from the repository root
with the SDK in `global.json`. Both commands build the local libraries as needed.

```shell
dotnet run --file learning/samples/Attendance/Attendance.cs -c Release --
dotnet fsi learning/samples/Attendance/Attendance.fsx
```

Both print the same lines.

```text
The predicted score for case 005 is 6.25.
The root mean squared error is 0.25.
The predicted score for two hours at site B is 7.55.
```

## Check the predictions

The [C#](../AttendanceStudy.cs) and [F#](../AttendanceStudy.fs) helpers supply the five visits.
The split gives the first four rows the value −1, which keeps them in training. The last row gets 0, the
number of the only test fold. The feature plan learns a mean of 1 hour and a population standard deviation
of 1 hour from the training rows. It fills the missing duration with 1, then subtracts the mean and divides
by the standard deviation. This gives case 005 a value of zero. The second feature is 1 for B and 0 for A.

Ridge regression adds a penalty to the sum of squared errors to limit the size of the two slopes. With
penalty 1 and an unpenalized intercept, the [calculation by hand](../../../docs/data-frames-plan.md#stage-3-fit-and-reuse-a-model)
gives an intercept of 6.25 and an effect of 0.5 for site B. The hours slope is 4 / (4 + 1) = 0.8.
The four visits contribute 4 to the sum of squared standardized hours. The penalty adds 1 to the denominator.

Both features are zero for case 005, so its prediction equals the intercept. With only one test row the
root mean squared error is the absolute difference between 6.25 and 6. That single difference tells us little
about accuracy on future visits.

The last call fits the same rule on the first four visits and predicts a new visit without a score column.
Two hours at site B gives 1 for each feature, so the prediction is 6.25 + 0.8 + 0.5 = 7.55.
