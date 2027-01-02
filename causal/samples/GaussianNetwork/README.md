# Observe a variable or set it in a Gaussian network

Each variable here is a linear function of its parents plus a random error. The errors are independent and Gaussian,
with mean 0 and variance 1. The arrows and the numbers together fix the mean and covariance of all the variables, so
we can work out exactly what one variable tells us about another.

## Run the sample

From the repository root, run [GaussianNetwork.cs](GaussianNetwork.cs) or [GaussianNetwork.fsx](GaussianNetwork.fsx)
with the .NET SDK in `global.json`. Either command builds the local library as needed, even in a fresh checkout.

```shell
dotnet run --file causal/samples/GaussianNetwork/GaussianNetwork.cs -c Release --
dotnet fsi causal/samples/GaussianNetwork/GaussianNetwork.fsx
```

Both programs print the same tables.

## Does knowing M change what X tells us about Y?

The four networks use the errors `u`, `v` and `w` for X, M and Y.

| Network | Equations |
| --- | --- |
| Chain | `X = 1 + u`, `M = 2X − 1 + v`, `Y = 3M + 2 + w` |
| Fork | `M = 1 + v`, `X = 2M − 1 + u`, `Y = 3M + 2 + w` |
| Collider | `X = 1 + u`, `Y = 2 + w`, `M = 2X + 3Y − 1 + v` |
| Cancellation | `X = 1 + u`, `M = 2X − 1 + v`, `Y = 3M − 6X + 2 + w` |

```text
Network       Cov(X, Y)  Blocked  Cov(X, Y | M)  Blocked by M
------------  ---------  -------  -------------  ------------
Chain                 6  False                0  True
Fork                  6  False                0  True
Collider              0  True         -0.428571  False
Cancellation          0  False             -1.2  False
```

In a joint Gaussian distribution, a covariance of zero means that neither variable says anything about the other.
"Blocked" is the answer from the graph alone, before we give it any numbers.

- **Chain and fork.** X and Y vary together because of M. Once we know M, X adds nothing about Y.
- **Collider.** X and Y are independent causes of M. Once we know M, a high X leaves less for Y to explain, so the
  covariance becomes negative.
- **Cancellation.** X raises Y by 2 × 3 = 6 through M and lowers it by 6 directly. The sum is zero, although both paths
  are open. A blocked graph guarantees a zero covariance, but a zero covariance does not show that the graph is blocked.

## What happens to Y in the fork?

```text
Case           Mean of Y  Variance of Y
-------------  ---------  -------------
Know nothing           5             10
Observe X = 3        7.4            2.8
Set X to 3             5             10
```

X has mean 1, so observing 3 suggests that M is high too. The estimate of Y rises by 6/5 for each unit of X, from 5 to
7.4. When we set X to 3 ourselves, its value no longer depends on M. We learn nothing about M or Y. `Set` removes the
arrow from M to X and the error of X, and keeps every other equation. Both samples reject an unknown variable name.
Names are case sensitive.

In the chain X has no parents, so observing it and setting it give the same answer.

## What the covariance cannot tell you

Regress each variable on all the variables before it, in the order of the equations. The regressions return the
original numbers, with a slope of zero where the graph has no arrow. That works because we already know the order.

Take the fork and regress in the order X, M, Y instead. The result is a chain with exactly the same means and
covariances, and in that chain setting X to 3 moves the mean of Y to 7.4. If we only observe these three variables, no
amount of data can tell the two networks apart. The direction of the arrows has to come from somewhere else.

## Check the calculation

[Networks.cs](Networks.cs) and [Networks.fs](Networks.fs) reach the same answers in different ways.
In both, write the equations in order, with each parent before its children.

| Step | C# | F# |
| --- | --- | --- |
| Mean and covariance | Add one variable at a time, using the covariances of its parents | Write each variable as a sum of the errors |
| Condition on a variable | Subtract what it explains from the covariance | Invert a block of the precision matrix |
| Recover the equations | Solve one regression at a time | Read them all from one Cholesky factor |

The C# `Observe` and F# `observe` functions take several observations at once. Both call
[`GaussianConditioning.Joint`](../../../numerics/Gaussian-conditioning.md) from `Axiotypic.Numerics`.

An intervention fixes a variable, so the full covariance becomes singular. The F# `given` function then calls
`observe` instead of inverting that matrix. For example, after setting X to 3 in the fork, observing M at 4 leaves
X at 3 and gives Y a mean of 14 and variance 1. Both programs throw `InvalidOperationException` if you include the
fixed variable itself in the observations.

The [C# tests](../../test/Axiotypic.Causal.Tests/GaussianNetworkTests.cs) and
[F# tests](../../test/Axiotypic.Causal.FSharp.Tests/GaussianNetworkTests.fs) compare all of these with answers worked
out by hand, to an absolute tolerance of 1e−12. They also pass the last equation of a network to
`GaussianConditioning.Linear`, which needs only the slopes, the intercept and the variance of the error.

The last table draws each variable after its parents, 262,144 times, from a fixed seed. It divides the error in each
mean by the standard deviation of that variable, and the error in each covariance by the product of the two standard
deviations. It prints the largest of each. The tests require every error to stay below 0.02.

The sample covariance needs at least two draws. Give `LargestErrors` or `largestErrors` the same number of draws
for each variable. Use a network without fixed variables, since a standard deviation of zero makes the scaled error
undefined.
