# Trial of an embedded Laplace approximation

## The rules, fixed before the first comparison

The two limits are those that [issue 2130](https://github.com/axiotypic/axiotypic-dotnet/issues/2130) proposes. The rest
fills in what the issue leaves open.

- **Speed.** Take the setting with the fewest effective draws, by bulk effective sample size. Divide that number by the
  time to sample, plus the time to draw the hidden values. Take the median over five seeds at the default settings of
  the sampler. The embedded form must reach at least three times the value of the fastest alternative. An alternative
  counts even if some of its fits fail `CheckSampling`, and the report says so.
- **Accuracy.** Each posterior mean of a setting lies within 0.1 posterior standard deviations of a long run of NUTS on
  all the values, and each posterior standard deviation within 10%. For simulated groups, all five datasets of a size
  must meet both. The reference uses a target acceptance of 0.99, because the default of 0.9 gives divergences for some
  curves. The result is inconclusive if the reference fails `CheckSampling`, or if a gap is within two simulation errors
  of its limit. These two rules were added after the first timings and before any accuracy run.
- **A slow or unreliable model.** This applies to the real data. NUTS on all the values is slow if its faster form needs
  more than 60 seconds to reach 400 effective draws of every setting, which is the least that `CheckSampling` accepts
  from four chains. It is unreliable if at least three of five fits fail `CheckSampling` in each form.
- **Recommendation.** Add the method if a real model is slow or unreliable, and the embedded form meets both limits on
  it and on most of the other models. Narrow it if that holds for only one kind of model. Otherwise stop.

The hidden values have no limit. The report gives the gaps in their means and in their 5% and 95% quantiles.
