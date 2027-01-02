# An embedded Laplace approximation for models with many hidden values

**Recommendation for [#2130](https://github.com/axiotypic/axiotypic-dotnet/issues/2130): stop.** Add no embedded Laplace
method to the library. Use `ApproximateGaussianProcess` for curves, and NUTS on all the values for groups.

Some models have a few settings and many hidden values, such as a curve behind counts or an effect for each group. NUTS
normally samples both. The embedded method samples only the settings. At each position it finds the most probable hidden
values, fits a normal distribution there and uses it to average the hidden values out.

The [trial](bayesian-embedded-laplace/README.md) built this outside the library and fitted 12 models. It set its limits
and its rule for the recommendation before the first comparison. Two details of the accuracy rule came after the first
timings and before any accuracy run. [The rules](bayesian-embedded-laplace/README.md#the-rules) name them.

## Reasons

- **No real model needs it.** The trial used three real datasets. NUTS on all the values was neither slow nor unreliable
  on any of them, by the rules of the trial. The slowest needed about 30 seconds to reach 400 effective draws. No issue
  in this repository asks for the method.
- **It missed the speed limit on every model.** The limit was three times the speed of the fastest alternative. The best
  result was 2.3 times, for groups with two answers each.
- **For curves behind counts, waves are faster.** `ApproximateGaussianProcess` replaces the curve with a weighted sum of
  waves. It was 1.6 times as fast as the embedded method at 20 points, 8 to 12 times with about 100 and 66 times with
  300. It also met both accuracy limits with up to 111 points. At 300 points its largest gap was 0.05 posterior standard
  deviations, but simulation error leaves that result inconclusive. With normal errors, `ObserveGaussianProcess` is
  exact and faster than both.
- **For small groups, it gives wrong answers.** With two answers per group, its estimate of the standard deviation
  between groups was more than one posterior standard deviation too low. With ten, it was still 0.3 too low. These are
  the groups where it gained the most speed.

The method did have two strengths. It met both accuracy limits on every curve, and all 60 of its timed fits passed
`CheckSampling`. At the default settings, 24 of 30 fits with waves failed that check, usually because of one to four
divergences. A target acceptance of 0.99 fixes this. Then 29 of 30 passed, and with about 100 points or more they were
still at least 4 times as fast as the embedded method.

## What would change it

Reopen this question if someone brings a real model where all of these hold:

- NUTS takes more than a minute to reach 400 effective draws of every setting, or fails `CheckSampling`, in each of its
  forms. A higher target acceptance does not help.
- The hidden values form a curve that waves cannot replace, or each group has hundreds of answers. The trial
  supports the accuracy of the method only there. With 30 answers per group, it still missed the limit.
- The likelihood has one peak for the hidden values, as Poisson, negative binomial and binomial data do.

One known model is close. The [growth model](../bayesian/benchmarks/ManyGroups/README.md) with about 1,000 parameters
took NUTS about 90 seconds. It has beta-binomial counts, and a level and a slope for each group that vary together. The
trial covers neither. That study found other causes for the slow fits, and the changes it led to come first.

The trial did not test two other ideas. One is to average out the weights of the waves instead of the curve itself.
There are far fewer weights than points, so this could make the method faster. The other is [numerical
integration](../site/guides/regression/mixed-models-of-counts.qmd#counts-with-few-observations-per-group) for each
group. This could correct the errors in small groups, but it adds work to each step.

## Related decisions

- [A Laplace approximation for all parameters](bayesian-laplace.md) was a different method. It replaced NUTS. The
  recommendation there was also to stop.
- `MixedModelMethod.Laplace` in the regression library uses the same approximation to find one best estimate. This trial
  does not change it. The guide linked above already warns about small groups.
