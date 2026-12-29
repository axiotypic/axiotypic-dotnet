# Finite count references

The tests use constructed counts and analytic values for the [C01–C03 checks](../../../../docs/categorical-models-checks.md#c01).
The inputs are in the C# tests and need no external generator. No observations were transcribed from a book.

## Independent calculations

- **C01, Examples 1.1.0–5 and §§1.1–1.2.** Sum the rows and columns of a constructed three-by-three table.
  Factor each cell in both directions and check the odds for a conditional probability of 0.3. A binary
  three-way table gives independence before conditioning and dependence in each stratum. For a separate
  four-trial law, count all 256 ordered draws from four equally likely tickets to obtain masses and moments.
- **C02, §§1.3–1.5 and Examples 1.4.1–2.** Compare the covariance under one fixed total of 50 with two
  independent totals of 30 and 20. Divide the joint Poisson probability by the probability of the total
  for rates 2 and 3 and a total of 7. For 3 of 7 the result is 0.290304. Bisect the score inequality on
  either side of the sample proportion using the 97.5th percentile of the standard normal. Check the Wald
  and transformed logit limits separately, including their behavior at the two endpoints.
- **C03, §1.6, §§9.3–4 and §13.5.** Sum the negative binomial probabilities for a gamma rate with shape 2
  and rate 1 through count 96. The omitted second moment is below 10⁻²². Use the five exact weights
  15, 20, 18, 12, 5 for four trials mixed over a beta probability with shapes 2 and 3. Enumerate all
  15 compositions of four under a uniform Dirichlet law. Check shared and independent lognormal rates
  from their first two raw moments. For counts 10, 20, 30 conditional on their sum, the Pearson statistic
  is 10 and the approximate upper tail on two degrees of freedom is exp(−5).

## Error bounds and replay

Compare integer counts, support and replay exactly. Use absolute error at most 10⁻¹² on small normalized
masses. Other deterministic comparisons allow at most 10⁻¹⁰ plus 10⁻⁸ times the absolute reference value.
Individual tests use tighter bounds where possible.

Both simulations compare sample means over 16,384 draws with analytic means. For each mean the bound is
four times the square root of the analytic variance divided by the draw count, with the division inside
the square root. For the product law use Philox seed 314159, operation `NumericsMultinomial`, run 17 and
job 0. For the gamma mixture use Philox seed 637, stream 0 for rates and stream 1 for counts.

## Outstanding source comparisons

C01 still needs an independent comparison with the original joint observations. C02 still needs the source
counts, conventions and printed interval limits checked together. C03 still needs a comparison with the
original dispersion and mixture examples. These comparisons require cleared inputs and independent review
under the [reference data policy](../../../../docs/categorical-models-checks.md#reference-data-policy).
