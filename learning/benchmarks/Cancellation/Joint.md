# Stopping a joint prediction with unknown scale

Both `PredictJointLatent` and `PredictJointObservations` now stop before computing the first pair when cancellation
arrives on entry to `MixtureCovariance`. The [original code](https://github.com/axiotypic/axiotypic-dotnet/blob/3330907fa/learning/src/Axiotypic.MachineLearning.GaussianProcesses/JointStudentTPrediction.cs)
finished every pair and returned a prediction. The table counts entries of the lower triangle, including the diagonal.
Each row gives the count for **each** method in all three fresh processes.

| Queries | Pairs completed after the request, original | Pairs completed after the request, new |
| ---: | ---: | ---: |
| 8 | 36 | 0 |
| 128 | 8,256 | 0 |
| 512 | 131,328 | 0 |

[Joint.cs](Joint.cs) fits the five training rows from [UnknownScaleTests](../../test/Axiotypic.MachineLearning.GaussianProcesses.Tests/UnknownScaleTests.cs)
with three exponential kernels, an independent linear trend, relative noise variance 0.1 and scale prior parameters
3 and 1. It fills two columns in row order with `(i % 167) / 20.0`, starting at zero. The largest input repeats
queries. The [temporary probes](joint.patch) cancel on the prediction thread and count completed covariance sums.
All 18 stops in the new build threw `OperationCanceledException` with the supplied token. Each retry on the same
model matched the original prediction byte for byte.

The tests also request cancellation after pair 3,245 in row 81. The call completes 19 more pairs and stops in that
row. A request after the fifth noise addition or mean lets 59 more finish. A copy already in progress can finish.
The last check covers even a distribution with no finite covariance. No test uses an elapsed time limit.

## Uninterrupted calls

I used Release JIT with default runtime settings on Windows 11 x64, an Intel Core Ultra 9 285H, SDK 11.0.101 and
.NET 11.0.1. Both builds ran without probes. Each process warmed up with one pair of calls per case, then measured
six pairs, alternating which token went first. A live token can be canceled but receives no request. The single
kernel uses length scale 1.9115. The driver checks all means, every covariance entry, symmetry and the count of
clamped variances outside the timed call.

The table gives median milliseconds per call over four rounds, 24 observations per cell. The original build ran
first in rounds one and four. All 1,152 timed results matched the original bit for bit.

| Kernels | Queries | Prediction | Default, original | Default, new | Live, original | Live, new |
| ---: | ---: | --- | ---: | ---: | ---: | ---: |
| 1 | 8 | Latent | 0.041 | 0.045 | 0.039 | 0.045 |
| 1 | 8 | Observations | 0.040 | 0.044 | 0.040 | 0.044 |
| 1 | 128 | Latent | 15.18 | 13.86 | 13.28 | 16.76 |
| 1 | 128 | Observations | 14.19 | 9.85 | 15.84 | 11.48 |
| 1 | 512 | Latent | 332.34 | 256.00 | 321.77 | 247.31 |
| 1 | 512 | Observations | 255.70 | 336.91 | 274.98 | 327.95 |
| 3 | 8 | Latent | 0.359 | 0.386 | 0.356 | 0.386 |
| 3 | 8 | Observations | 0.376 | 0.370 | 0.411 | 0.382 |
| 3 | 128 | Latent | 128.01 | 60.91 | 137.86 | 74.53 |
| 3 | 128 | Observations | 119.12 | 52.46 | 114.86 | 53.40 |
| 3 | 512 | Latent | 917.81 | 1,015.36 | 900.92 | 889.57 |
| 3 | 512 | Observations | 852.65 | 900.28 | 882.38 | 812.00 |

Other builds shared the machine. For 512 latent queries with three kernels and a live token, the original build's
median ranged from 609 to 1,441 ms across rounds. The new build's ranged from 717 to 1,226 ms. This variation
obscures the cost of the checks. Median allocation on the calling thread changed by at most four bytes in any case.

## Repeat the trial

From the repository root in a POSIX shell, use the prediction files from the original build and the
[cancellation change](https://github.com/axiotypic/axiotypic-dotnet/commit/9e0acc65f). Publish the ordinary builds first.
Apply the probes only to the copies used for cancellation.

```sh
set -e
tmp=$(mktemp -d)
src=learning/src/Axiotypic.MachineLearning.GaussianProcesses
study=learning/benchmarks/Cancellation
for variant in before after; do
  root="$tmp/$variant"
  mkdir "$root"
  git archive 3330907fa | tar -x -C "$root"
  cp "$study/Joint.cs" "$study/joint.patch" "$root/$study/"
  if [ "$variant" = after ]; then
    git archive 9e0acc65f "$src/UnknownScaleGaussianProcessModel.cs" "$src/JointStudentTPrediction.cs" | tar -x -C "$root"
  fi
  (cd "$root" && dotnet publish "$study/Joint.cs" -c Release -p:PublishAot=false -o "$tmp/bin/$variant")
  (cd "$root" && git apply "$study/joint.patch")
  (cd "$root" && dotnet publish "$study/Joint.cs" -c Release -p:PublishAot=false -o "$tmp/bin/$variant-stop")
done
for variant in before after; do
  dotnet "$tmp/bin/$variant/Joint.dll" "$variant" "$tmp/results"
  for run in 1 2 3; do
    dotnet "$tmp/bin/$variant-stop/Joint.dll" "$variant-stop" "$tmp/results"
    cat "$tmp/results/$variant-stop.csv"
  done
done
for round in 1 2 3 4; do
  results="$tmp/round$round"
  mkdir "$results"
  cp "$tmp/results/"*.bin "$results/"
  order="before after"
  if [ "$round" = 2 ] || [ "$round" = 3 ]; then order="after before"; fi
  for variant in $order; do
    dotnet "$tmp/bin/$variant/Joint.dll" "$variant" "$results"
  done
done
echo "$tmp"
```

The first run saves the reference predictions as binary files. Each launch writes a CSV file named for the variant.
The `ms` and `bytes` columns cover only the synchronous prediction on the calling thread. The `pairs` column
records work after the request in the instrumented runs.
