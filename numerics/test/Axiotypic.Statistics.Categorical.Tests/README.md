# Count table references

These tests use original integer tables. They need no external data or software. Compare counts, totals, indices,
support and cross products exactly, with zero tolerance. Rows and cells are numbered from zero. In the tests a
case number identifies the method being exercised. Each comparison to original measurements remains separate.

| Method | Independent integer reference | Test |
| --- | --- | --- |
| C01 | Take the outer product of (2, 5, 3) and (3, 1, 6). Each margin is ten times its factor. At each cell, count times 100 equals the product of the two margins. | [TableProjectionTests](TableProjectionTests.cs) |
| C08 | Within two strata compare 8/10 with 21/30 and 12/30 with 3/10. The first group has the higher rate in each stratum. Pooling reverses the order to 20/40 versus 24/40. | [TableProjectionTests](TableProjectionTests.cs) |
| C09 | Use the synthetic profiles with severe counts (9, 29, 19, 37) and totals (55, 63, 51, 65). Independently subtract to recover the other four cells. The three pair margins each sum to 234. Check all six permutations. | [SamplingPlanTests](SamplingPlanTests.cs) and [TableProjectionTests](TableProjectionTests.cs) |
| C29 | In four binary dimensions exclude cells 3 and 11. The remaining 14 include legal zeros. Dropping the first dimension merges the two exclusions. Dropping the next one admits a legal contributor. | [SamplingPlanTests](SamplingPlanTests.cs) and [TableProjectionTests](TableProjectionTests.cs) |

[TableFrameTests](TableFrameTests.cs) compares row keys to dense positions independently of row order. The
[unequal-length example](TableProjectionTests.cs) uses strides 12, 4 and 1, then 6, 3 and 1 after moving the last
axis first.

## Class counts by profile

[CategoricalResponseSpecTests](CategoricalResponseSpecTests.cs) turns a table into one row of class counts per profile.
For C15 it uses an original table with axes R, S, O and A of sizes 2, 2, 3 and 6. A script outside the library drew the
72 counts between 0 and 40, set one RSA profile to zero, and summed over O. Compare all 24 profile totals exactly. The
counts do not come from Table 4.7, so they do not check the published fits.

## Symbolic models

[TableHierarchyTests](TableHierarchyTests.cs), [TableDesignTests](TableDesignTests.cs) and
[TableReductionTests](TableReductionTests.cs) use synthetic data. For these cases compare keys, terms, widths,
mappings, integer products and counts exactly. Match the log offset to the same binary64 transformation of 2.
The column-space check uses integer row operations on matrices whose entries are −1, 0 or 1. Check the rank of
each coding and of their concatenation against the same expected dimension. This is a test of the space spanned
by the candidate columns, independent of any numerical fitter.

| Method | Reference for compilation |
| --- | --- |
| C09 | The intercept, A, B, C, AB, AC and BC have positive-level totals 234, 116, 128, 94, 65, 56 and 66. Conditioning on AB protects four terms. |
| C11 | For four binary factors, partial sums of the binomial coefficients give widths 5, 11, 15 and 16. Check every signed product by parity. |
| C15 | For sizes 2, 2, 3 and 6, the RSA margin uses 24 columns. For all 15 rows in the [model grid](../../../docs/categorical-models-checks.md#worked-model-grids), compare the width with 72 minus the listed residual degrees of freedom. |
| C29 | In a 2 by 2 by 4 table, exclude positions 3 and 7. The last H level implies the second S level. Keep both equal active columns, giving 13 candidates, 14 active cells and exact rank 12. |
| C35 | Compare additive and saturated 3 by 4 spaces of dimensions 6 and 12, and all-pair and saturated 2 by 3 by 2 spaces of dimensions 10 and 12. Check the off-diagonal log offset in a triangular table after excluding an empty profile. |

For C15 with RSO and OA, cross each of the two outcome contrasts with the four RS indicators and the five
contrasts for A. Together with the 24 fixed profiles this gives 24 + 2 × (4 + 5) = 42 columns. Removing RSO
leaves 40. Removing SO and RO leaves 36, including the entire fixed RSA margin.

## Fixed scores

[ScoreTermsTests](ScoreTermsTests.cs) uses synthetic tables. Check ranks, degrees of freedom and design columns
exactly. For estimates, fitted counts, deviances and likelihoods allow 10⁻¹⁰ plus 10⁻⁸ times the absolute reference.
Require scaled errors at most 10⁻⁹ for both the ordinary margins and the score equations. The F# check uses absolute
10⁻⁹ for counts and 10⁻⁸ for the deviance difference.

- **C26, two axes.** Number rows and columns from zero. The means 16 × 2^((i−1)(j−1)) have the observed margins and
  the observed sum of ij times count. For independence take the product of the margins divided by 584. For separate
  row slopes start all means at one. Scale each column to its observed total. Within each row multiply cell j by
  exp(bj), bisecting b between −10 and 10 for 60 steps to match the observed mean of j. Scale the row to its total.
  Repeat until no cell changes by more than 10⁻¹². For column slopes transpose the counts first. The two deviances are
  7.423734626359 and 6.945133991342. In the layered example, swapping the counts in the second layer makes the pooled
  cross product balance at a common coefficient of zero, while the separate odds ratios are 9 and 1/9.
- **C26, age and opinion.** The four groups have identical totals for each opinion. Sum over groups and fit the three
  proportions within each age. Relative to the first opinion use two logits with intercepts and age minus 3.5. For
  degree two also use squared centered age minus 35/12. For the categorical fit take the observed proportions by age.
  Divide the resulting counts by four for each group. The deviances on the original 72 cells are 33.19604605248,
  33.07894484812 and 25.79639455107. Degree five spans the six age levels with the intercept.
- **C16, decided votes.** Use 40 trials for each of 24 profiles. Fit a binary logit with four group intercepts and
  either five age indicators or age minus 3.5. To tie the first two groups, use one intercept for both. Keep all
  trials and residuals separate. In the smaller example two groups share odds of 1/2 because their combined yes count
  is 30 out of 90. Their fitted yes counts are 10 and 20, including a group with no observed yes votes.

For both logit references start the coefficients at zero. For each coefficient in turn solve for zero weighted
residual sum by bisection on a change between −10 and 10, using the predictor as the weight. Stop when every change
in one pass is below 10⁻¹⁴. Compute G² as twice the sum of count times log(count/mean) over positive counts, using
binary64 throughout. The original cholesterol, opinion and voting data still need clearance and independent review.

## Structured scores and pooled layers

[StructuredScoreTests](StructuredScoreTests.cs) uses synthetic counts. Compare ranks, cell indices, group assignments
and degrees of freedom exactly. Use absolute error at most 10⁻¹⁰ plus 10⁻⁸ times the reference magnitude.
Require the scaled equation errors to be at most 10⁻⁹. The following independent calculations used binary64 arithmetic.

- C26 uses a 4 × 4 table with row totals 108, 104, 111 and 103. Start with a constant mean. In turn, scale each row and
  each column to its observed total. For each score column x, multiply the means by exp(tx), bisecting for t so the
  sum of x times the means equals the sum of x times the counts. Center the scores at 2.5. For the two alternatives,
  cross a centered score with the differences of levels two through four from the first level of the other axis.
  Repeat the cycle until every absolute discrepancy is below 2 × 10⁻¹². Adding the product updates gives 0.2241868470.
  The deviances are 7.982140639 for the product, 6.905840784 for row slopes and 7.645775385 for column slopes.
- With both main effects, adding 100,000 to both scores adds only main effects and a constant to the product.
  Two tables check that the same models stay nested. In the 3 × 3 table the slopes for scores (1, 0, 1) require
  identical profiles in columns one and three, which a product with scores (−1, 0, 1) need not give. In the 3 × 4
  table the counts are symmetric in the column scores, so the score statistic for the product is zero.
- In the last square of a table scored (0, 2000000, 2000001) on both axes, the product contrast is exactly 1.
  The two steps are both 1 even though the four terms in the contrast each exceed or equal 4 × 10¹².
- C26 also uses four groups, three opinions and six ages. For cell i from zero, start with 12 + ((17i + 5i²) mod 29).
  For age index a from zero add 0, 2a or 5 − a for Undecided, Yes or No. Sum over groups and repeat the scaling and
  bisection on the 3 × 6 margin with opinion contrasts and centered age. For the quadratic add squared centered age
  less 35/12. Split each fitted count among groups in proportion to their totals for that opinion. Degree five can
  interpolate any six values, so split the observed margin directly. The residual degrees of freedom are 53, 51 and 45.
- C16 discards Undecided from the same table. Solve the grouped binomial equations for Yes among the 24 profiles.
  Start with zero log odds. Cycle through a separate intercept per group and either five age indicators or age less
  3.5. For each coefficient bisect until the expected weighted Yes total matches the observed one. For the tie, give
  the two male groups a common intercept. Stop when all absolute discrepancies are below 10⁻¹². With and without the
  tie, retain the denominators of all profiles. The trend with the tie gives a Yes slope of 0.06364643207 and a
  deviance of 48.75410760 on 20 degrees of freedom.
- The three symmetric 2 × 2 layers have diagonal to off-diagonal ratios 24/12, 9/18 and 24/6. Their odds ratios are
  the squares of those ratios. Pooling the first and third gives 48/18 while their row totals stay at 36 and 30.
- Fixing the product coefficient at zero in the 3 × 3 table with equal margins gives 20 in each cell. The
  adjacent log odds ratio and its coefficient have the same standard error because both steps are one.
  Compare these standard errors to relative tolerance 10⁻¹⁰. The repeated-cell checks compare every weight exactly.

## Graphs and margins

[ModelGraphTests](ModelGraphTests.cs) and [CollapsePlanTests](CollapsePlanTests.cs) use constructed hierarchies and
integer tables. Compare sets, multiplicities, counts and cross products exactly. No floating-point tolerance applies.

- C08 uses success fractions 3/4 and 10/15 in one stratum, 2/6 and 1/4 in the other. Each odds ratio is 3/2.
  Pooling gives 5/10 and 11/19, with odds ratio 8/11. All three pair terms allow this reversal. With just AC
  and BC, C separates A and B. Fixing AB adds an edge and removes that separation.
- C20 checks all 1,024 labeled graphs on five vertices. Enumerate the 31 nonempty subsets. In a clique of size k,
  each vertex has k − 1 neighbors in the subset. Four or five vertices with two neighbors each form a cycle without
  a chord. Check each clique's intersection with the union of earlier ones. In `[ABC][ABD][ABE][FG][H]` both AB
  and the empty set occur twice.
- For C20 under `[RSO][OA]`, multiply the four RS weights (1, 3, 2, 4) by A weights (1, 2) for the first O level
  and (2, 1, 3, 2) by (3, 1) for the second. The OA odds ratio is 1/6 at each RS setting and in the margin.
  The odds of O at the first A level change from 1/6 in the first RS setting to 10/24 in the margin.

The [model criterion](https://doi.org/10.1093/biomet/70.3.567) concerns the whole restricted hierarchy. The
odds-ratio checks use direct cross products to test preservation of specific effects separately.

For a second check, take all 167 hierarchies on four binary axes that include the intercept. Give each nonempty
term a distinct prime weight. For each cell multiply the weights of the terms whose axes all have level one.
The log of this product is a sum of terms in the model. Sum the integer means over every choice of axes to drop.
For each effect compare products over the corners with an even and an odd number of ones. Their ratio must be
one at the reference levels for a missing term. For a preserved effect the ratio must agree before and after
pooling in every stratum. These tables give an example of a change for every failed guarantee in this check.

## Factorization, selection and influence

The examples here are synthetic. Use exact checks for cell order, ranks, degrees of freedom, accepted moves and
visit counts. For regular counts and probabilities use the tolerances below. Allow 10⁻⁸ absolute error in deviance
and Wald statistics, and 10⁻⁹ in chi-squared cutoffs. The rounded C25 references allow 5 × 10⁻¹¹ for leverage,
5 × 10⁻⁹ for the adjusted residual and standard error, and 5 × 10⁻¹⁰ for Cook distance.

| Case | Independent check |
| --- | --- |
| C20 | In [FactorizationTests](FactorizationTests.cs), three cliques share A and one component is separate. The first mean is 36 × 52 × 60 × 256 / (136² × 528). Perturbing one log offset breaks the product. |
| C21 | Multiply P(M) P(D) P(W given M) P(T given M,D) directly from counts by bit position. Compare the joint deviance with the sum on 1 + 2 + 4 df. |
| C22, C23 | In [SelectionTests](SelectionTests.cs), the AB diagonal has 18 in each cell and the other cells have 2. The main effects give 10 throughout. The signed AB contrast has variance 4/18 + 4/2. Only AB is needed. |
| C24 | Put 80 in opposite corners and 5 elsewhere. A single pair fits 42.5 at the corners and their two neighbors in the omitted direction. A cutoff between this deviance and independence leaves three minimal models. For the edge search each pair except SA has a factor of four on agreement. Removing SA makes RO the only chord. |
| C25 | In [InfluenceTests](InfluenceTests.cs), the constructed 72 cells have the highlighted count 24, margins 80 and 281, stratum total 1548 and total 2385. The first leverage is 80/1548 + 281/1548 − 80 × 281/1548². The 72 leverages sum to 27. |

For C25, treat each level of O as a table with four RS rows and six A columns. Let r and c be the row and column
totals for a cell with count k in a stratum of size n. Independence gives a mean m = rc/n and leverage
h = (r + c − m)/n. Fixing the grand total reduces the fitted count variance from mh by m²/2385. Check leverage
and Cook distance to 10⁻¹⁰ and residuals and variance to 10⁻⁹. For Cook distance, sum the squared one-step changes
divided by their respective fitted counts and divide by 27.

Group the other rows together and the other columns together. The indicator fits the four totals k, r − k,
c − k and n − r − c + k. Compare its likelihood ratio statistic with the deviance for independence in this
two by two table. Deletion predicts (r − k)(c − k)/(n − r − c + k) from the other three totals. Allow 10⁻⁸ for
the statistic and refitted counts. On a separate table, deleting 101 leaves three 100s. The predicted count is 100.
Allow 0.01 for the first-order count approximation and 0.0001 for coefficients.

Two smaller checks isolate rounding errors. Give each pair in (10, 10, 9, 11) its own mean. Deleting 11 lowers
the second mean by one, whatever the score units. Allow 10⁻⁹ for the changes and 10⁻¹⁰ on the log scale. For two
counts one either side of ten million, the indicator statistic is 2 × 10⁻⁷ to within 10⁻²⁰ by the log series.
Allow 10⁻¹² for rounding the fitted means even when a second profile adds over 800 million to both deviances.

For C20 and C21 allow absolute errors of 10⁻¹⁰ in each fitted count and probability, 10⁻¹² in the total probability
and fixed group shares, and 10⁻⁸ in each deviance. Compare degrees of freedom exactly.

- For C20 with `[RSO][OA]`, the first O level permits only the second A level. At the other O level multiply the
  four RS totals (10, 20, 30, 40) by 35/100 and 65/100. In a separate two-way table equal row offsets cancel
  from the cross product. Adding log(4) at one corner multiplies its odds ratio by four.
- For C21, let n(X) denote a count summed over every axis outside X. The three expected counts are
  n(M)n(D)/121, n(WM)n(MD)/n(M) and n(WMD)n(TMD)/n(MD). In each table sum twice the observed count times
  the log of its ratio to the expected count. The results are 0.23854129615945, 2.44469565466284 and
  9.61078668121735. Fitting T before W moves the last two contributions to W. Their six degrees of freedom
  stay together. Both orders give 12.29402363204 on seven degrees of freedom.

For C23 and C24, a second synthetic table has 72 cells. Given O, the counts factor into R, S and A weights.
The relative deviations from uniformity at either extreme of O are 1/2, 1/4 and 2/3. At the middle they vanish.
The three forward gains are 558.9181, 301.3909 and 72.7694 in decreasing order. After OA, require a further gain
of 55. RA contributes 86.0499, while RS and SA together contribute 33.3914. Even the model with every interaction
that omits the OA pair has deviance 457.1836, above the ceiling of 319.1603. Compute this last deviance by
fitting independence between O and A in each RS stratum. The three minimal pairs of edges are OA with RA,
OA with RO and OA with SO. Reversing the axis order must preserve the set.

[AdequateModelTests](AdequateModelTests.cs) checks the rest of C24 on two invented 2⁴ tables. A Python script, separate
from the library, fitted all 114 hierarchies that contain the main effects. It used iterative proportional fitting
until every margin agreed to a relative 10⁻¹⁵ or 20,000 cycles had passed. SciPy supplied the chi-squared quantiles.

- **Aitkin.** The script applies the definition without walking from model to model. At each order it lists the
  adequate subsets of each model kept so far, then the minimal ones among them. At .05 the uncorrected ceilings for
  orders 4, 3 and 2 are 3.84146, 10.30047 and 16.88794. They leave `[ABC][CD]` and `[ABD][ACD][BCD]`. Corrected for 1, 4
  and 6 terms they are 3.84146, 7.00142 and 11.27083, and leave `[ABC][ABD][CD]` and `[ABC][BCD]`. The test compares the
  deviance of every model visited and repeats both searches in all 24 axis orders.
- **Combined orders.** The four triples cannot all go in this table, so the last ceiling covers them and the six
  pairs on ten degrees of freedom. The rule comes from [Aitkin (1979)](https://doi.org/10.2307/2347193), §4.1. One test
  judges each pair removal without using the calculated ceilings. It measures the loss from the fit with every triple and
  takes the probability from the closed form for an even number of degrees of freedom. As a check on the rule, his nine
  terms at .05 give a joint probability of .370 and a critical value of 9.76.
- **Edges.** At .05 the first pass keeps AD, with probability .032, and deletes BC. Edwards–Kreiner then tests AD again
  and deletes it, which leaves the four-cycle `[AB][AC][BD][CD]`. Wermuth cannot delete AD until AB has gone, and
  ends at `[AC][BD][CD]`. The test compares every statistic and its degrees of freedom in each pass.
- **Falling ceilings.** With four degrees of freedom at one order and one at the next, the increase over the same
  baseline falls from 9.488 to 9.305 at .05. With ceilings of 10 and then 9, `[ABD][ACD][BCD]` has deviance 9.77. It
  must stay in the result and lose no pair.
- **Failures.** Every smaller visit budget, missing probabilities, a zero count and a starting model outside the graph
  family must each give the documented result.

Allow 10⁻⁸ for deviances, statistics and ceilings, and 10⁻¹⁴ for corrected probabilities. The closest tested deviance
is .072 from a ceiling, so these tolerances cannot change a decision.

For C22, [SelectionPathTests](SelectionPathTests.cs) repeats the same eight W, M, D counts at both levels of T.
Within each copy the WM margin is (44, 24, 24, 44). All main effects give 17 per cell. The pair model gives
(36, 8, 12, 12, 12, 12, 8, 36). It has the observed pair margins and the same WM odds ratio of 2 at each D.
Without WM, multiply the W and M totals within each D and divide by 68. Twice the sum of the counts times the
log ratio of the two fitted counts gives each change in deviance.

In the saturated model the observed WM odds ratios are 380/100 and 204/196. For the signed WM and WMD coefficients
take the sum and difference of their logs and divide by eight. Each unweighted sum of squares is 16 times the
squared coefficient. The variance is the sum of reciprocal counts over all 16 cells divided by 256. Divide the
squared coefficient by that variance for the Wald test. Allow 10⁻⁸ for sums of squares and 10⁻¹⁰ for the variance and Pearson
loss in the separate nine-level example.

For C23, allow only RS, RO, SO and OA above the main effects. Each pair in a tree contributes its own marginal
gain. For RS, the four counts are 432 times 1 ± 1/12, which gives a gain of 12.01392761. Once RO and SO are
present, RS adds nothing. Removing RO while RS remains therefore costs the RO gain less the RS gain. The same
holds for SO. Forward and alternating searches add OA, RO and SO at .10. Backward removes RS at .05. Counting
the start, forced terms and repeat visits gives 11, 29 and 16 visits respectively, with 11, 12 and 8 distinct fits.

[SelectionPathTests](SelectionPathTests.cs) also checks both ends of the probability scale. In a 129 × 2 table
the columns match, so removing the column effect costs zero. Removing the row effect changes four fitted counts
by one each. The deviance is 4 × (10,001 log(1.0001) + 9,999 log(0.9999)), about 0.0004 on 128 degrees of
freedom. Allow 10⁻¹⁰ for the deviance. Both removal probabilities round to one. At the other end, the counts
(802, 25, 25) give two degrees of freedom, so the probability is exp(−deviance/2). The next smaller `double`
must exclude the term on entry and allow its removal.

The matrix examples match the row and column totals of (4, 8, 6, 12), first with a repeated indicator and then
with signed columns. The C30 split nests three levels in four positions with one impossible pair. The C31 example
separates a sampling zero, a structural zero and a forced zero. In C32 the two opposite corners disappear together.

The [optional graph consumer](Examples/RecursiveGraph.cs) uses a separate Causal project reference. Run
`dotnet run --file numerics/test/Axiotypic.Statistics.Categorical.Tests/Examples/RecursiveGraph.cs --` from the
repository root. It checks that a cycle prevents the graph from being built. The valid graph puts the roots M
and D together, then adds W and T in order. The arrows specify the models. The fit cannot infer their directions.

The original C20 table, C21 mouse data, C22 design and C23–C25 opinion table still need cleared inputs and
independent review. For C20 compare every fitted count in Table 5.1. For C21 compare the three contributions
in Examples 5.4.1 to 5.4.5 and the published mouse deviance of 45.82682405 separately from the synthetic result.

## Regular fits

Run [LogLinearTests](LogLinearTests.cs), [TableBasisTests](TableBasisTests.cs),
[TableFitReferenceTests](TableFitReferenceTests.cs) and [TableFitFailureTests](TableFitFailureTests.cs) offline.
The numerical references below use constructed data. Compare counts, indices, rank and degrees of freedom exactly.
For means, probabilities, likelihoods, residuals and test statistics use absolute 10⁻¹⁰ plus relative 10⁻⁸ times
the reference magnitude. Require maximum scaled margin error at most 10⁻⁹ for each small regular fit. The F#
consumer compares event probabilities to 10⁻⁹.

| Case | Independent reference |
| --- | --- |
| C05 | Each row of the three by three table has total 20. Column totals 21, 18 and 21 give expected counts 7, 6 and 7 per row. Compute each signed residual, X² and G² directly, including the observed zero. |
| C09 | The [synthetic injury reference](../Axiotypic.Statistics.Regression.Tests/ReferenceValues/README.md#c09-synthetic-injury-table) gives the eight integer means and four event probabilities. Compare both codings, three sampling experiments, reordered axes, all pair totals and grouped logit. Evaluate the likelihood constants separately using sums of log integers. |
| C11 | Fit all main effects, all pairs and all triples on the constructed four-factor table below. Check the generating margins under both codings and residual degrees of freedom 11, 5 and 1. |
| C14 | On the same table fix the eight WMD totals and attach T to each generator of the [eleven models](../../../docs/categorical-models-checks.md#worked-model-grids). Compare each deviance with the margin solution and every high-event probability with grouped logit. |
| C29 | In the masked table above, change counts of five by alternating ±5 on a two by two by two subtable. Every pair total is unchanged. Each active mean is five, including the observed zeros. G² is 80 log(2) and X² is 40. Compare the full and reduced ranks and check an estimable sum of two aliased coefficients. |
| C38 | Counts 2, 4 and 9 over exposures 1, 2 and 3 give a rate of 2.5. Multiplying exposure by five subtracts log(5) from the intercept. Also check the active offset order after removing a structural cell and a zero-total profile. |

The C11 and C14 reference calculations used W, M, D and T in binary order, with T last. Profile totals are
34, 26, 39, 41, 32, 37, 29 and 38. High counts are 6, 10, 18, 11, 19, 21, 14 and 28. Subtract to obtain low counts.
The C11 fit reorders T first. To reproduce the stored reference deviances without the regression solver, start
each cell at one. For each generating margin multiply its cells by the observed total divided by the current
total. For C14 start each sweep with WMD. Cycle until the largest discrepancy before any update in a full sweep
is below 10⁻¹². Compute twice the sum of observed counts times the log ratio of observed to fitted counts using
binary64 arithmetic. The two all-triples descriptions give 9.03474260043636.

Two tests use a fixed total of 3 × 10⁹, above the Int32 range. The first fits two equal cells and compares the central
binomial mass. The second evaluates the likelihood when the fitted sum equals the total, and when it differs by
9 × 10⁻⁶ or 10⁻³ of the total in either direction. The expected values are −(N log s − s − log N!) for a total N and a
fitted sum s. Take log N! from the Stirling series to N⁻⁵, in 60-digit decimals.

The failure checks deliberately compare keys during binding to cancel an active fit without a timer. Another
check cancels between a successful count solve and reconstruction. A rejected solver result keeps its original
case and record. An empty result is a contract error. A loose rank decision must still satisfy the margins.
The workspace checks include the unreduced design and the solver buffers, then admit the exact estimated
byte count and reject a budget one byte smaller.

## Covariance under the sampling plan

[SamplingInferenceTests](SamplingInferenceTests.cs) use the same tolerances: absolute 10⁻¹⁰ plus relative 10⁻⁸ times the
reference magnitude. The covariance of any cell with a fixed total must be within 10⁻⁹ of zero. The expected values do
not use the design matrix or a Poisson covariance from the library.

| Case | Independent reference |
| --- | --- |
| C09 | One direction lies outside the model, with alternating signs s. The Poisson covariance of cells i and j is then δμᵢ − sᵢ sⱼ/Σ(1/μ), where δ is one if i = j and zero otherwise. Subtract μᵢ μⱼ/N for two cells in one fixed profile with total N. Check all 64 pairs for three plans, two codings and both scales. |
| C10 | With only the first margin fixed, each fitted pair total has the variance of a binomial count, and so the second margin still varies. |
| C15 | The log odds have the covariance from grouped logistic regression, with and without fixed profiles. |
| C25 | A constructed table of independence within two strata has the totals of the [worked example](../../../docs/categorical-models-checks.md#c25): 80, 281, 1548 and 2385. The leverage is 0.2238230208 and the standard error is 1.778180926. |
| C35 | The C29 table has one aliased column and every mean is five. Two directions lie outside the model. Their contrasts give a closed form that must hold under both codings. |
| C38 | A saturated fit has the covariance and likelihood of the observed multinomial counts. A second table has an offset and equals its fitted means. Its values come from the information matrix of the multinomial likelihood in exact fractions. A constant factor in the exposure changes nothing. |

For the last reference take the covariance S of one table of counts, which has blocks diag(μ) − μμᵀ/N. Let Z hold the
columns of the design that remain independent after the fixed totals. The covariance of the fitted counts is
S Z (Zᵀ S Z)⁻¹ Zᵀ S. The same calculation gives the closed forms for C09 and for the C29 table exactly.

One test has counts of 1 and 2 × 10⁹ under one fixed total. Both variances are 2 × 10⁹/(2 × 10⁹ + 1). Subtracting μ²/N
from the Poisson variance in binary64 misses the tolerance for the larger count, so this test protects the method.

## Estimates under the sampling plan

[TableEstimateTests](TableEstimateTests.cs) use the same tolerances and the same exact calculation. For a function with
derivatives g by the fitted counts, the variance is gᵀ S Z (Zᵀ S Z)⁻¹ Zᵀ S g.

| Case | Independent reference |
| --- | --- |
| C09 | The log odds ratios of severity are log 2 and log 3, with variances 27331/347392 and 0.0821818963 and covariance 0.0047324060 for every plan. The log odds ratio of the two fixed factors has variance 0.0760146927, or 0.0069674001 if the profile totals are fixed. |
| C10 | The four conditional probabilities have variances 5183/2714000, 23277/7447216, 1873/586224 and 8079/2714000 for every plan. Derivatives by the counts and by their logs must agree. The share of all counts in one cell depends on the plan. |
| C35 | An interaction coefficient equals its log odds ratio with treatment coding, and a quarter of it with sum coding. In a saturated table a log odds ratio has the sum of the four reciprocal counts as its variance. |
| C38 | In the C29 table, the difference between any two design rows is estimable and equals a difference of log means. Two coefficients are not estimable alone, but their sum is. The log mean includes the offset. A difference of design rows compares log rates when the offset is log exposure. |

A value that the plan or the model fixes must have a standard error of exactly zero. The result treats a standard error
below 10⁻¹⁰ of the terms that cancel in it as rounding. In tables of up to 960 cells with counts from 1 to 10⁸, rounding
reached 6 × 10⁻¹³ of those terms. One test checks both sides of the limit under a total of 2 × 10⁹, where a real
standard error is 2 × 10⁻⁵ of them.

These tests check the algebra. To check the theory, draw 40,000 tables from 25 times the C09 means under each of four
plans and fit each one. In one run with seeds from 1000, the 144 distinct entries of the four covariance matrices were
all within 2.9 Monte Carlo standard errors of the reported ones. The counts were large, so that run does not show how
well the covariance describes small tables. It is not part of the test suite.

## Comparisons of nested models

[TableComparisonTests](TableComparisonTests.cs) use the same tolerances. The smaller models have closed-form fitted
counts. A separate program in exact fractions gives the Pearson and score statistics from them. It solves the score
equations with the integer design and does not use the library.

| Case | Independent reference |
| --- | --- |
| C04 | For 309 of 500 against 319 of 600, the likelihood ratio is 8.3223195507 and the other two statistics are 3689455/444624, for every plan. |
| C08 | In a 2 × 3 × 2 table, the test of `[1][2][3]` against `[1][23]` equals the test of independence in the margin of factors 2 and 3. |
| C10 | In the C09 table, `[AB][AC]` against `[AB][AC][BC]` gives a likelihood ratio of 15.4662995358, a Pearson statistic of 453818/29925 and a score statistic of 2057913904238/135713288025. The difference between the residual Pearson statistics is 14.9424128767. |
| C11 | The three deviances of the synthetic four-factor table give likelihood ratios 28.44064630 and 1.90057019 on six and four degrees of freedom. Reversing the first axis and changing the coding leave both tests unchanged. |
| C14, C37 | The likelihood ratio and score tests equal those of the grouped logistic regression. |
| C35 | In the C29 table, the dependent column does not add a degree of freedom. Against the saturated model, the statistics equal the deviance and Pearson statistic of the smaller model. |

One test has counts near 5 × 10⁸ and a statistic of 4.5 × 10⁻⁹, from 60-digit arithmetic. A sum of count × log(ratio) over
the cells keeps no correct digit in binary64, so this test protects the method.

The chi-squared distribution is an approximation. To check it, draw 20,000 tables of 2 × 3 × 3 cells from a smaller
model that is true. In one run with 2,000 observations in each table, the three tests had p-values below 0.05 in 5.1%
to 5.2% of the tables. With 60 observations it was 6.4% for the likelihood ratio, 5.3% for Pearson and 5.1% for the
score, after leaving out 419 tables without two regular fits. That run is not part of the test suite.

## Linear restrictions

[TableRestrictionTests](TableRestrictionTests.cs) use the same tolerances. Arithmetic with 60 digits gives the references
from closed forms, or from one equation in one unknown for each cell or parameter. It does not use the library.

| Case | Independent reference |
| --- | --- |
| C06 | Symmetry has closed-form fitted counts, and its Pearson and score statistics are Bowker's statistic. Quasi-symmetry in a 3 × 3 table changes six cells by one amount, the root of a cubic. A 4 × 4 table has four equations and three degrees of freedom. |
| C22 | A saturated 2⁴ table with sum-to-zero coding has coefficients that are averages of 16 signed log counts, all with one variance. The tests cover one term, all five terms of order three and above, and four terms with a two-factor term. |
| C35 | Setting the columns of a term to zero gives the model without the term, for both codings, with an offset. In a table with two impossible cells, eight equations for odds ratios have six degrees of freedom and give the model of independence. |
| Nonzero targets | An odds ratio of 2 gives the same fit as independence with an offset of log 2 in one cell. Given probabilities for four cells give the usual goodness-of-fit statistics. |

One test has counts from 1 to 2 × 10⁹. Symmetry still has a closed form there, so the test checks the precision of each
statistic.

To check the chi-squared approximation, draw 20,000 tables of 4 × 4 cells from a model of quasi-symmetry. In one run with
2,000 observations in each table, the four tests with three degrees of freedom had p-values below 0.05 in 4.9% to 5.2% of
the tables. With 300 observations it was 4.5% for the likelihood ratio, 4.1% for Pearson and the score, and 2.4% for Wald,
after leaving out 1,203 tables without two regular fits. That run is not part of the test suite.

The tests for C06, C22 and C35 use synthetic tables. The marginal homogeneity test of C06 is not a linear equation for log
means, so it is not in this package.

## Model criteria

[ModelCriteriaTests](ModelCriteriaTests.cs) use the same tolerances. The table for C23 has the shape of the opinion table,
2 × 2 × 3 × 6, with synthetic counts. The four models have closed-form fitted counts. Arithmetic with 60 digits gives the
deviance, the log likelihood for each sampling plan and every criterion from them. It does not use the library.

| Case | Independent reference |
| --- | --- |
| C23 | `[R][S][O][A]`, `[RO][SO][OA]`, `[RSO][OA]` and `[RSO][ROA]` have 62, 48, 45 and 30 degrees of freedom. The first three have the degrees of freedom that the worked check reports. |
| C37 | With fixed totals and two outcomes, the AIC equals that of the same logistic regression with binomial counts. |
| Saturated model | The difference between two AICs equals the difference between the two values of deviance less twice the degrees of freedom, for every plan. |

The worked check for C23 reports an R² of .80, an adjusted R² of .72 and A − q of about −65.23 for `[RSO][OA]`. The
definitions here give .796, .719 and −65.234 from its deviances and degrees of freedom.

## Weighted least squares

[CategoricalWlsTests](CategoricalWlsTests.cs), [GskTransformTests](GskTransformTests.cs),
[EmpiricalLogitsTests](EmpiricalLogitsTests.cs), [OneStepTests](OneStepTests.cs) and [PrecisionTests](PrecisionTests.cs)
use the same tolerances. Arithmetic with 60 or 80 digits gives the references, from closed forms or from the weighted
normal equations. No reference comes from the library. The counts are synthetic.

| Case | Independent reference |
| --- | --- |
| C13, C38 | One step for eight binomial groups with three predictors, and for six counts with exposures. Newton's method with 50 digits gives the fit from which the step starts. The sum of squares is the Pearson statistic of that fit plus the Wald statistic of the term. A step from the smaller model gives its score statistic. |
| C36, observed counts | In a 2 × 2 × 2 table, `[12][3]` gives the four log odds of factor 3 one value. The sum of squares is that of the log odds around their weighted mean. The model of only the first two main effects has two degrees of freedom more. |
| C36, larger model | The last cell is empty. `[12][23]` has closed-form fitted counts. The sum of squares of `[12][3]` is then the squared difference between two log odds over its variance. |
| C36, functions | Distinct shares of the same fixed total N have covariance −pᵢ pⱼ/N. A model with two effects for four shares leaves one contrast, so its sum of squares is that contrast squared over its variance. The same holds for a line through three mean scores. |
| C37 | The four observed log odds of the C09 table, with weights N p (1 − p), leave one contrast. The table model `[AB][AC][BC]` gives the same sum of squares. |
| C38 | In a saturated fit, a log count has the variance 1/n − 1/N under a fixed total N, and a contrast has Σ c²/n. A constant factor in the exposure moves only the intercept. The C29 table of two impossible cells has a dependent column. |

The sum of squares for observed counts also equals the Wald statistic of the saturated fit. With a larger model it equals
the Wald statistic of that fit. These two checks use other parts of this library, so they come on top of the references.

These cases check that rounding does not change a conclusion:

- For n = 2⁶⁰, log((n + 1)/n) rounds to 1/n even though n and n + 1 round to the same double. Equal and opposite
  weights on a repeated cell must cancel before the remaining terms set the scale of the variance.
- A number up to 10¹² is added to every value of a predictor, in designs with an intercept, with an indicator for each
  group, and with a product of the predictor and a group. The normal equations with 80 digits give one sum of squares
  for all of them. The number changes only the coefficients of the constants. Other codes for the group, and the same
  number in every response or offset, must give the same sum of squares too.
- `Compare` must refuse two models that are not nested and accept two that are, for such predictors and for columns
  that nearly repeat each other. In one pair, only a change of 0.001 in one value keeps the larger model from
  containing the smaller one. In another, 2³⁸ times one column hides the column that the smaller model has. A column
  that differs by one part in 10¹³ must count as another column if the response is near 10¹², because the fitted values
  then move by many standard errors.
- Fixed totals of 2⁵³ + 1 and 2⁶⁰ + 3 leave one and three observations outside a cell. The variance of its log is 1/n −
  1/N in exact fractions, also in a table model with treatment or sum coding. A number up to 10¹² added to every score
  must not change a variance, and a constant score has a variance of exactly zero. If two totals enter one function, a
  constant score in one of them must not hide the variance from the other.
- [DoubleDoubleTests](DoubleDoubleTests.cs) compares the arithmetic with about 32 digits to exact integers.
- Added counts of 10⁻³⁰⁸ and more than 10³⁰⁸ give finite log odds. Predictors in units of 10⁻³⁰⁸ to 1.8 × 10³⁰⁸ give
  one fit.

These tests check the algebra. To check the chi-squared approximation, draw 20,000 tables of 2 × 2 × 2 cells from a true
model `[12][3]`. This is how often the p-value was below 0.05 in one run.

| Observations | Observed counts | Within `[12][23]` |
| --- | --- | --- |
| 76 | 2.6%, after leaving out 208 tables with a zero | 4.5% |
| 300 | 4.6% | 5.1% |
| 2,000 | 4.9% | 5.0% |

Then draw 20,000 sets of eight binomial rows whose log odds are a straight line with a slope of 0.7.

| Trials in each row | Observed log odds | After adding 0.5 | One step from a larger model | Mean slope after adding 0.5 |
| --- | --- | --- | --- | --- |
| 20 | 2.3%, after leaving out 570 sets | 1.8% | 5.1% | 0.642 |
| 60 | 4.1%, after leaving out 1 set | 3.6% | 4.9% | 0.680 |
| 500 | 4.8% | 4.8% | 4.9% | 0.698 |

With small counts, the methods that use the logs of observed counts reject a true model less often than 5%. That run is
not part of the test suite.

## Correlated functions

[GskFitTests](GskFitTests.cs) uses the same absolute and relative tolerances as the diagonal fits. These are synthetic
checks. The outstanding source comparisons below still apply.

| Case | Independent reference |
| --- | --- |
| C36, shared counts | Three independent Poisson counts of 100 give functions with derivatives 0.1 times the rows (1,0,0), (1,1,0), (0,0,1). Subtracting the first row from the second gives identity covariance. For function values (1,5,4) and predictor (0,1,2), the line has intercept 1/6, slope 7/3 and sum of squares 25/6. The two-sided normal tail at √(25/6) gives the probability. |
| C36, shared total | For shares (0.5,0.3,0.2) of 100, fit (t,t,1−2t). On differences that sum to zero the quadratic form is the sum of squared differences times 100 divided by the respective observed shares. Minimizing gives t = 15/38, variance 3/7600 and sum of squares 100/19. |
| C36, two strata | For groups of 100, the shares 0.3 and 0.6 have variances 0.0021 and 0.0024. Their weighted mean is 0.44 with variance 0.00112. Including the two complementary shares leaves one constraint and the same sum of squares of 20. |
| C38, fixed directions | The saturated difference of the first two shares has variance (0.8 − 0.2²)/100. Their individual indicator coefficients with an intercept are aliased. A common mean for all three is fixed at 1/3 with sum of squares 400/27. A design whose columns sum to zero cannot fit the total. |

Other checks duplicate a function, compare disjoint profiles with diagonal weights, refuse a zero variance and reject
a matrix with three pairwise correlations of −0.75. The variance of their sum would be negative.

## Fits from margins

[IpfTests](IpfTests.cs), [IpfFailureTests](IpfFailureTests.cs) and [MarginProblemTests](MarginProblemTests.cs) use the
same tolerances: absolute 10⁻¹⁰ plus relative 10⁻⁸ times the reference magnitude, and a maximum scaled margin error of
10⁻⁹. All the data are synthetic. The tests for C11, C12, C15 and C29 also compare every fitted count and the rank with
`LogLinear`, which has the cells. So does a table with an excluded total of zero.

| Case | Independent reference |
| --- | --- |
| C05 | The nine expected counts are those of the regular fit above. Independence takes one sweep. |
| C09 | The test gives the library only the 12 pair totals. The expected counts and event probabilities are those of the regular fit. The first sweep from a table of ones, in exact fractions, gives 995280/21787 for the first cell. The largest margin error after it is 3783285825/1578054197, in the total for a rollover without ejection. |
| C10 | From the fitted counts of two margin fits, the likelihood ratio is 15.4662995358 and the Pearson statistic is 453818/29925, as in the comparison of nested models. |
| C11 | The deviances and residual degrees of freedom for all main effects, pairs and triples are those of the regular fits. |
| C12 | A 3 × 2 × 3 table and a second one, made by adding ±4 and ±5 to subtables, have the same pair totals. Both give the same fitted counts. Their deviances are 36.5532599631 and 89.4575019141. |
| C15 | The [15 models](../../../docs/categorical-models-checks.md#worked-model-grids) of a constructed 2 × 2 × 3 × 6 table, with their residual degrees of freedom and deviances. |
| C29 | The table with two impossible cells has rank 12 from 13 columns. Two of the three pair margins exclude those cells, so a request without a mask must give the same fit. |
| Offsets | An additive model of six cells with exposures. Adding an effect that the model contains, up to 10⁶ on the log scale, must not change the counts. |
| Impossible cells | Independence in a 4 × 4 table without its diagonal has rank 7. The test covers the table with and without exposures. Offsets in the impossible cells must have no effect. |

For C12, C15, the offsets and the 4 × 4 tables, a separate program maximizes the Poisson likelihood by Newton's method
with 60 digits. It chooses independent columns of the integer design in exact fractions. The largest margin error at
each answer is below 10⁻⁵⁶. The counts for C15 are 4 + (⌊x/2¹⁶⌋ mod 57), where x starts at 20261229 and becomes
(1103515245x + 12345) mod 2³¹ before each cell. The total is 2,259.

In a 2 × 2 table with all row and column totals equal to two, an odds ratio of 1/4 gives diagonal counts of 2/3 and
other counts of 4/3. Adding 10²⁰ to both log offsets in one column leaves that odds ratio unchanged.

For a 2 × 3 table, a column with only one possible cell assigns it the entire column total. Subtract these counts from
the row totals. The remaining columns split in proportion to the remaining row totals. If any column needs to split,
both remaining row totals must be positive. Otherwise both must be zero. A common log offset in a column cancels.

To repeat the check, use grand totals from 3 through 8 and all positive integer row and column totals with that sum.
In each column allow just the top cell, just the bottom cell or both. Of the 8,694 cases, 2,674 have positive fits.
Repeat with 10²⁰ added to both log offsets in the middle column. Compare counts to absolute error 10⁻¹⁰.

The failure checks follow from the totals or the limits of the arithmetic.

- Two margins that disagree about one factor, about two factors or about the grand total. The result must name the first
  total that differs, and both values.
- A positive total whose cells are all impossible, or all belong to totals of zero.
- Pair totals that only a table with zeros in two opposite corners has. The scaled errors go below the tolerance of the
  test, but the result must not be a fit. The error falls in proportion to one over the number of sweeps. A table with
  one impossible cell has the same property.
- Three pair margins that agree in pairs, with no table behind them. Each of `a` and `c` differs from `b` in 2 of 20
  cases, so they can differ from each other in at most 4. The margin says 18.
- If only diagonal cells are possible, each row total must match the corresponding column total. Even a difference of
  one rules out a fit, regardless of the requested tolerance.
- A count of one next to a total of 3 × 10¹⁸. A double cannot hold that total to within one, so the fit is unresolved.
- A limit of one sweep, and offsets so far apart that their difference is not finite.

## Fits from design column totals

[MatrixIpfTests](MatrixIpfTests.cs) and [MatrixIpfFailureTests](MatrixIpfFailureTests.cs) use the same synthetic
references and tolerances as the margin tests. Compare fitted counts, probabilities and first-sweep errors to absolute
10⁻¹⁰ plus relative 10⁻⁸ times the reference magnitude. Require every scaled error of the last sweep to be at most
10⁻¹² with the default settings. Compare ranks and column positions exactly. The F# consumer checks counts to 10⁻⁹.

| Case | Independent reference |
| --- | --- |
| C09 | Use the 12 indicators for the three pair margins. Compare the first sweep to the fractions above and the fit to the eight integer means and four event probabilities. The history also agrees with grouped updates. |
| C12 | Multiply both completions above by the transposed design. Both give the 21 totals and the same 18 means from the 60-digit calculation. Transferring one count between two totals contradicts a shared margin. |
| C35 | Cross scores −1, 0, 1 with −1, 0, 1, 2. The means are four times two raised to the product of the scores, so every adjacent odds ratio is two. Add (1, −2, 1, 0) to the first row and subtract it from the second. This preserves both margins and the product total of 42. Check the means against Poisson scoring too, then reorder, repeat and rescale the score. |
| C35 | In a 2 × 3 × 2 table take the outer product of (1, 2), (1, 2, 3) and (2, 3). Add alternating ones to a binary subtable. Every pair margin stays the same. Indicators and sum contrasts give the original means and rank ten. |
| C35 | For 36 unordered pairs of independent ratings with probabilities 1/6, 2/6 and 3/6, double the off-diagonal products. The expected counts are 1, 4, 6, 4, 12 and 9. An equal pair contributes twice to one rating total. |

With just the column (−1, 1) and an offset along it, the means have product one. Their difference is the supplied
total, so the positive solution follows from a quadratic equation. With an intercept too, a score equal to the grand
total forces the first mean to zero. Even loose stopping tolerances must refuse this fit.

Additional checks use exact relations between the totals or the log counts.

- A sum of 62 and a difference of 56 give counts of 3 and 59. A sum of 34 and a difference of 32 give 1 and 33.
- If two contrasts have zero totals, their sum also has total zero. Adding the sum preserves the fit of three ones.
- When the first mean and the first plus three times the second both equal six, the second must be zero.
- Adding a multiple of a design column to the offset leaves the model unchanged. For the columns (1, 1, 0) and
  (1, 0, 1), totals of two and a shift of ±10²⁰ along the second column still give three ones. Doubling the second
  exposure and raising the first total to three give (1, 2, 1).
- A total of 10¹⁴ for one row cannot make 100 and 101 compatible totals for another row.
- With an intercept and equal offsets, starting counts must be equal even for offsets of 10¹⁴ or −10²⁰.
- Two contrasts require three equal means. The offsets sum to zero and each update preserves that sum of log means.
  The answer is three ones, although one count overflows after the first sweep.
- Exposures of 10 and 100,000 ones sum to 100,010. One sweep with an intercept or with a constant score of two must
  retain the starting means at the default tolerance.

## Maps of two-way tables

[CorrespondenceAnalysisTests](CorrespondenceAnalysisTests.cs) and [ResidualMapTests](ResidualMapTests.cs) use the same
tolerances. A map has no single answer: the signs of a dimension can be reversed, and dimensions with equal singular values
can be turned. The tests therefore compare products and sums that do not change, over all dimensions with one singular value.

[ExactMap](ExactMap.cs) builds tables from their own decomposition, without an SVD. Take integer vectors for the rows, all
of one length and at right angles to each other, and the same for the columns. If a and b are the first two, x and y a later
pair and σ its singular value, the count is proportional to ab(ab + Σ σxy). The masses are then proportional to a² and b²,
and the standard coordinates are x/a and y/b. So every number in the map is a fraction.

| Case | Independent reference |
| --- | --- |
| C49 | A 3 × 4 table of 1,575 observations has singular values 3/7 and 2/7, inertia 13/49 and a squared distance of 90/49 between its first and third rows. Two dimensions keep all the inertia. |
| C49, equal values | A 3 × 4 table of 675 has 1/3 twice. A 4 × 4 table of 1,875 has 2/3 and then 1/3 twice. |
| C49, rank | A 3 × 4 table of 900 has 1/4 and an exact zero. A table of products has no dimensions and an inertia of exactly zero. |
| C49, omitted dimensions | The squared error of the residual map is the sum of the omitted squared singular values. For the 4 × 4 table, the first singular value leaves 1875 × 2/9. |
| Guide | For 750 observations, the squared singular values are the roots of a quadratic with rational coefficients. Arithmetic with 50 digits gives them and the vectors. |

The tests also calculate the distances between profiles, and each point as a weighted average of the other side, from the
counts of the guide's table.

Four tests protect the precision. In one, a level differs from the average by one count in 2 × 10¹². In another, counts
near 10¹⁷ have a singular value of 5 × 10⁻¹⁸, from (ad − bc)/√(product of the margins). The third has the largest
possible total, 2⁶³ − 1. The fourth has singular values of 1/3 and 10⁻¹³, with the vectors (1, −1, 0)/√2 and
(1, 1, −2)/√6. The smaller value is close to the rounding of the residuals, but the weighted means stay at zero.

A singular value counts as zero at 10⁻¹³ of the largest. In 4,000 random tables with up to 29 rows and columns and a known
rank, rounding reached 3 × 10⁻¹⁶. That run is not part of the test suite.

## Maps of several factors

[MultipleCorrespondenceAnalysisTests](MultipleCorrespondenceAnalysisTests.cs) and
[CompleteIndicatorTests](CompleteIndicatorTests.cs) use the same tolerances. One method checks every number of a map
against the counts. A category point times its inertia is the average, over the factors, of the points that its two-way
tables give. Each row is at the average of its categories, and each category at the average of its rows. All distances
follow from the totals and the two-way tables. The inertias add up to (J − Q)/Q, so no dimension is missing.

| Case | Independent reference |
| --- | --- |
| C50 | Sixteen observations have three and four levels, with totals of 6, 6, 4 and 3, 5, 4, 4. The matrix is 16 × 7 with two ones in each row, and its cross-products have the two-way table and the totals. The squared singular values of that table are 19/80 and 1/9. Each one s² gives inertias of (1 + s)/2 and (1 − s)/2, and the extra level gives 1/2. The total is 2.5. |
| C50, two factors | The same relation holds for the four tables of [ExactMap](ExactMap.cs). The category points are then the points of the two-way map, with the factors on opposite sides for (1 − s)/2. |
| C50, pairs of factors | Three factors with two levels each have all combinations with an even number of ones, all with an odd number, or all eight. The pairs have equal tables, and every inertia is 1/3. A second pair of tables has related factors. |
| Repeated rows | For 91 observations of 24 combinations, the expanded and merged matrices give the same points. |

## Forced zeros

[SupportAnalysisTests](SupportAnalysisTests.cs), [IntegerSimplexTests](IntegerSimplexTests.cs) and
[FeasibilityProofTests](FeasibilityProofTests.cs) compare whole numbers, with zero tolerance. A cell is a forced zero
if every table with the same margins, and no negative numbers, has a zero there. [SupportProof](SupportProof.cs) adds
up each proof again from the public members of the result and the original margins.

| Case | Independent reference |
| --- | --- |
| C12 | Two 3 × 2 × 4 tables have different counts and the same margins of two factors. The fourth level of the last factor occurs with one combination of the others, so five cells are forced. Four sets of margins contradict each other, two of them although all totals of a single factor agree. One more has a positive total for impossible cells. |
| C31 | A 4 × 2 × 3 × 3 table with three empty combinations gives 63 cells and rank 33 for `[TSA][TR][AR]`. Two more empty combinations give 61 cells and rank 43 for `[TSA][TAR]`. A 3 × 2 × 3 × 2 table with all triples gives 24 cells and rank 24, and only four of its 12 forced zeros have an empty margin. Two sets of 53 cases with five binary predictors agree with grouped logistic regression on whether an estimate exists. |
| C32 | A 2 × 2 × 2 table with zeros in opposite corners has six cells and rank 6. The proof by hand is one weighted sum of three totals. With an observation in one corner there are eight cells and rank 7. |
| Every pattern of zeros | For four models with up to 12 cells, [FeasibilityReference](FeasibilityReference.cs) lists each smallest change that keeps all the margins. A cell with a zero can be positive exactly if one of these changes raises it and lowers only cells with a count. |
| Margins without a table | For 800 sets of 2 × 2 × 2 margins, the same file finds every corner of the set of solutions in fractions. It does not use a simplex method. |
| Fractions | In a 2⁴ table of five observations, no other table of counts has the same totals of two factors. A list of tables of counts would therefore call all 11 zeros forced. With fractions, every cell can be positive. |

Other tests replace the solver with one that returns false proofs, and require `Indeterminate` where nothing else
proves a cell. The limits of 256 cells and 128 equations are tested at the limit and one above it. So is the storage
budget, at the estimate and one byte below it. A small problem is stopped after every possible number of pivots. A
margin that is passed again, with its axes in any order, must leave the proof as it was. If one of its totals differs,
the proof of the contradiction must use both margins.

To check larger tables, compare with [HiGHS](https://highs.dev), a separate solver for linear programs, through SciPy
1.18.1. One run had 12,127 random problems with up to 256 cells. The two solvers gave the same cells for 11,491 of them
and both found a contradiction in 628. The other eight reached the limit of 128 equations. In 1,296 problems a forced
zero had no empty margin. A second run repeated some of the margins in 2,000 problems. It gave the same cells for 1,755
and a contradiction for 244, and one reached the limit. In another run, `LogLinear.Fit` returned a regular fit for all
4,910 tables without a forced zero, and `Separated` for all 5,617 tables with one. `Ipf.Fit` and the search can take the
same margins. In 3,000 random problems with up to 27 cells, it returned a fit for all 2,040 without a forced zero, and
none for the 495 with one or the 465 contradictions. In 277 of these problems, the mask of a margin excluded cells.
Those runs are not part of the test suite.

## Boundary fits

[BoundaryFitTests](BoundaryFitTests.cs) and [BoundaryFailureTests](BoundaryFailureTests.cs) fit tables with forced
zeros. Compare the forced zeros, the ranks, both degrees of freedom and every status exactly. For means, likelihoods and
statistics use absolute 10⁻¹⁰ plus relative 10⁻⁸, and require a scaled margin error of at most 10⁻⁹. All the data are
synthetic. The tests for C29 and C31, and the test of every pattern, also fit the margins with `Ipf`. The counts, ranks
and degrees of freedom must agree.

| Case | Independent reference |
| --- | --- |
| C29 | With the table of two impossible cells, the policy changes nothing. Its observed zeros keep a mean of five, with 2 degrees of freedom for all pairs and 7 for `[SA][H]`. A 2 × 3 × 2 × 3 table then has three impossible cells, six forced zeros and one observed zero with a mean of 20/26. The exact rank is 19 for its 33 active cells and 17 for the 27 with positive means. Each mean is a product of two totals over a third. The test copies the mask and the forced zeros to separate arrays, and each one restores its own part. |
| C31 | The tables are those of the support search. The nominal degrees of freedom are 36, 24 and 4. With the forced zeros left out they are 30, 18 and 0. The 61-cell model has a closed form. The 63-cell model has none, so its values come from 50-digit decimals, with and without an offset. For the 53 separated cases, compare every probability, the deviance and the likelihood with a logistic regression on the profiles where both outcomes can occur. |
| C32 | Six parameters fit six cells, so each mean is its own count and the deviance is zero. The nominal degrees of freedom are 1, and those without the two corners are 0. With one observation in a corner the fit is regular, with 1 degree of freedom. |
| Finite and divergent values | In the C32 table, the ratio of the two zero corners is (9 × 14 × 11) / (6 × 8 × 5) by hand. Put one observation in each corner and multiply the others by 10³ to 10⁶. The regular fits approach the finite values, and the divergent one moves by log(10) each time. |
| An empty column | A 2 × 120 table has one column without observations. Each mean is a row total times a column total over 200,000, and the smallest is 5 × 10⁻⁶. The ranks are 121 and 120. The fit from margins must take as many sweeps as the table without that column. |
| Rank tolerance | Six means of one and two forced zeros fit every margin for any rank from one. A tolerance of 0.1 or more loses the rank and must give `RankDeficient`. |
| Scores | A 3 × 2 table has an empty first row, and an association with scores fits the other four counts exactly. The log odds of the second column are log(3) and 0 in the other rows, so their slope is −log(3) and their value in the empty row is 2 log(3). Move the scores by 10⁶ and use both origins. In two other tables the scores force a zero that the margins allow, and there must be no fit. |
| Every pattern of zeros | For four models and 255 tables each, the log mean of a cell must be finite exactly if the search proved its support. |

The exact ranks come from Gaussian elimination in fractions on indicator columns, one for each total. The decimals come
from proportional fitting on the 63 cells until no total changes by more than 10⁻⁴⁰. The deviance is 97.441371113589614
without an offset and 140.60058530833396 with the log of 1 + (cell mod 5).

In a separate run, `LogLinear.Fit` and `Ipf.Fit` took the same 11,270 random tables of up to 120 cells, half of them with
impossible cells. Both gave a regular fit for 5,056 tables, a boundary fit for 6,055 and no fit for 159 with only zeros.
For a fitted count m, the two answers differed by at most 1.4 × 10⁻¹⁰ × (m + 0.01). That run is not part of the test suite.

## Split categories

[SplitCategoriesTests](SplitCategoriesTests.cs) uses the same tolerances. Counts, positions and support must match
exactly.

| Case | Independent reference |
| --- | --- |
| C30 | Four profiles with fixed totals have four answers. One answer stands alone, and three share a group. Under independence, both forms of the table have the means of row total times column total over the grand total, and 9 degrees of freedom. G² is 14.641828205841906. It splits into 1.0991340979879067 on 3 degrees of freedom for the groups and 13.542694107853999 on 6 within them. These values come from 50-digit decimals of the closed form. |
| Forced zeros | Leave one answer without observations, then a whole group. The parts must equal the deviances of regular fits to the smaller tables. |
| Large counts | Each count is 500,000,000 plus or minus a difference from 1 to 200,000,000. The deviance is 4n times the sum of c²ʲ / (j(2j − 1)), where c is the relative difference. All its terms are positive, so it loses no digits. |
| Any fit | The two parts add up for a model whose group totals no fit reproduces, for each axis in turn. |

## Paired comparisons

[PairedComparisonTests](PairedComparisonTests.cs) uses a synthetic C30 table. Check counts, positions, support,
rank and design entries exactly. For fitted values, odds, scores, deviance and log likelihood allow 10⁻¹⁰ plus
10⁻⁸ times the absolute reference. The F# example uses an absolute tolerance of 10⁻⁹.

Number seven items from 1 to 7. For each pair i and j, start with 2i and 2j wins. Transfer two wins from 2 to 1,
from 3 to 2 and from 1 to 3. Each pair total and each item's total wins stay the same. The original counts therefore
still solve the likelihood equations. The odds are i/j and the scores relative to item 1 are ln i. The 21 pairs
have 42 possible cells. Fixing the 21 totals and fitting six scores leaves 15 degrees of freedom.

For x wins in n contests, take the log of the binomial probability at p = i/(i + j), including the number of ways
to choose x of n. The sum is −34.801597315610685. Twice the sum of observed counts times the log of observed over
original counts, skipping zeros, gives a deviance of 8.99736231390093.

## Exact conditional tests

[TableReference](TableReference.cs) finds the tables with some fixed sums in another way. It shares out the observations
between the cells in every possible way, and keeps the results with the right sums. It has no limits for the cells and
drops nothing early. The weight of a table is N!/∏ nᵢ!, as a whole number.
[ExactConditionalTests](ExactConditionalTests.cs) and [ExactComparisonTests](ExactComparisonTests.cs) compare each list
of tables without tolerance, and each probability within 1e-12.

| Method | Independent reference |
| --- | --- |
| C46 | A 3 × 3 table with row and column totals of 1, 2 and 3 has 12 tables. The one with 1, 2 and 3 on its diagonal has a Pearson statistic of 12, and its p-value is 1/60. For each table of three sets of margins, sort all the tables by probability, by Pearson statistic and by deviance, with fractions and powers of whole numbers. For one table a separate Python script gives 11/75, 1/25 and 3/35. All 624 tables of 2 × 2 cells with counts from 0 to 4 agree with `FisherExact`. |
| C47 | A 2 × 2 × 2 table of ten observations has 9 tables under `[AC][BC]` and 28 under `[B][AC]`. Its probabilities are .36 and 1/7. With an offset of ln 3 in one cell and −ln 2 in another, multiply the weights by powers of 3 and 2 as whole numbers. Another 120 random tables in ten models include some with impossible cells. |
| C48 | With `[B][AC]` fixed, the number at the first level of B and C is 0 to 5. Its weights are the squares of the binomial coefficients of 5, so they are 1, 25, 100, 100, 25 and 1 of 252. The two extreme values have probability 2/252 together. Four single tables are as unlikely as the observed one, so the p-value of the tables is 4/252. For a common odds ratio, a trend and a contrast with negative weights, group every table by a dictionary of whole-number sums. |

C47 also asks for constraints that are equivalent, contradictory or too large to finish. The first use the same margin
twice, a margin of a margin, and sums with negative weights. The second include margins that only halves satisfy. A
script found those 16 cells, and `SupportAnalysis` finds the halves. For the last,
[ExactConditionalFailureTests](ExactConditionalFailureTests.cs) tries every limit on the states below the number needed.

## Joint response likelihoods

[ResponseFitTests](ResponseFitTests.cs), [OrdinalFitTests](OrdinalFitTests.cs) and
[RetrospectiveFitTests](RetrospectiveFitTests.cs) use synthetic observations. Compare counts, risk sets, ranks
and degrees of freedom exactly. For probabilities, logits, covariance, likelihood and deviance use absolute
10⁻¹⁰ plus relative 10⁻⁸ times the reference magnitude.

- Counts (2, 1) and (1, 2) at x = 0 and 1 give logits log 2 and −log 2. An empty profile at `double.MaxValue` has
  zero mass in each class and cannot change the common slope. Prediction there can still overflow.
- C15 uses the 15 models and 24 profiles from the margin checks above. Compare every fitted count, then
  change reference and compare the covariance of all Yes versus No contrasts. For C31 include separated
  classes and zero trials. C37 checks the two-class reduction against grouped logistic regression.
- The sparse C31 fit has 12 profiles, nine of them with one trial, and a different continuous predictor in each free
  class. A separate program maximizes the multinomial likelihood by Newton's method with 60 digits, starting at zero.
  It stops when the step is below 10⁻⁵⁰. The reference includes the covariance and two rows outside the training data.
- Counts (5, 2, 0) at x = 0 and (3, 4, 6) at x = 1 have no finite maximum, because the last class never occurs at
  x = 0. Changing the zero to one gives a finite fit that equals the observed proportions.
- For C37, counts (2, 3) and (3, 2) give independent logits with variance 1/2 + 1/3 each. At unit spacing
  their difference is the slope, so its variance stays 5/3 when both predictors increase by a million.
- Without an intercept, two successes at x = −1 and 1 give zero score and information 1/2 at slope zero.
  At x = 10¹³ and 1, a success in the first row and a billion failures in the second oppose each other.
  Compare both reference choices with grouped logistic regression on the scale of the larger predictor.
- [SeparationTests](SeparationTests.cs) checks which data have no finite maximum. In the worked cases, write the
  condition for each observed class: its logit must not fall below another, or its interval must not shrink at either
  end. Solve these by hand. For every pattern of zeros in three profiles, [SeparationReference](SeparationReference.cs)
  tries each direction on which all but one of the independent conditions are equalities. It uses whole numbers and no
  simplex method. Nearly separated rows with counts (10⁹, 1, 1) and (3, 4, 6) have logits equal to the logs of the
  observed odds.
- C16 uses the same table in Yes, No, Undecided order. For the six deviances, start at half the trial totals.
  Cycle through columns x, multiplying the odds by exp(b x). Choose b to match the observed sum of x times the event
  count. Repeat 700 sweeps. Use four group and five age indicators, then score age, tie the two groups at S = 1 or
  do both. The smaller decided model replaces the group indicators by additive effects. Evaluate the multinomial
  constant independently by summing logs of integers.
- C17 uses nested proportions 2/10 and 5/10. Their covariance is 0.2 × 0.5 / 10, giving 0.25 for the logits.
  In two further examples the observed cumulative odds follow the specified model exactly. They attain
  the maximum over all probability vectors and therefore the constrained maximum. The nonparallel slopes
  are −log(2) and −log(1.5), so the logits cross before x reaches six.
- The C17 check of the slope's sign uses `yesOrNo` in `ordered_logistic.json` of the Bayesian tests. That file has the
  threshold, slope and probabilities of a separate maximum likelihood fit to ten answers.
- Counts of about 10,000 per row check that rounding does not stop a fit near its maximum. A separate program maximizes
  the nominal, cumulative and adjacent likelihoods by Newton's method with 60 digits, and takes the derivatives by
  finite differences. The same program gives the C17 reference for a first step that goes too far.
- For the C17 boundary check the first odds are 2ˣ/4 and the second are 1. They coincide at x = 2.
  With parallel cuts a distance log(4) apart, the middle mass divided by the smaller outer mass tends
  to 4 − 1 in either tail. The derivative of the log ratio with respect to the gap tends to 4/3.
- With two rows and separate C17 slopes, each cut interpolates its two empirical logits. Check the fitted middle
  counts of 1 and 2 directly, since each outer count is a billion and an absolute probability check can miss the error.
- For two C17 cases with positive deviance, add t, −2t and t to the first counts at x = 0, 1 and 2, keeping
  each row total and the ratio of the other two counts fixed. Use t = 40 and 520. The second cut score stays
  zero and the first changes by the added count. Both the sum and the first moment of these changes vanish.
  The log likelihood is concave in the logits, so the original probabilities still maximize it.
- C18 fits 21 distinct profiles with totals 6, 10 and 5. A separate Poisson fit has 21 profile indicators
  and six class coefficients. Compare its fitted means, deviance, log density ratios and covariance at
  new rows. For fixed class sizes a and b subtract 1/a + 1/b from every entry of the log ratio covariance.
  In a binary sample inclusion probabilities of 1/4 and 1/2 change intercept odds from 3 to 1.5.
- For three C18 classes, dividing each count by its sampling fraction gives the population odds at two profiles. The
  model fits both exactly, so the line through the two log odds gives the population intercept.
- With only an intercept the C18 profile distributions coincide. Each log density ratio and its covariance
  row are exactly zero. With equal class proportions at x = ±1, the slope contributes uncertainty away from
  the mean but none at x = 0.
- For C18 allocation, identical counts in two classes give identical profile distributions. Excluding the other
  class and setting prior weights of 1 and 3 gives probabilities 1/4 and 3/4 even at extreme predictor values.

## Figures of residuals and dose curves

[ModelFigureTests](../../../plot/test/Axiotypic.Plot.Tests/ModelFigureTests.cs) in Plot check the numbers behind a
quantile plot of residuals (C25) and two dose curves (C19) before drawing them. Compare cell indices, grid positions
and titles exactly. Allow 10⁻⁹ for residuals. The probability below each normal quantile must match its midpoint to
10⁻¹⁴. For the curves allow 10⁻¹⁰ plus 10⁻⁸ times the reference.

- **C25, residuals.** Use the constructed 72 cells above. Independence in a stratum of size n gives the adjusted
  residual (k − m)/√(m(1 − r/n)(1 − c/n)) for a count k with margins r and c and mean m = rc/n. Order the cells by this
  value, and equal values by cell index. The distinct values are at least 2 × 10⁻⁴ apart. Of the 72 cells, 24 equal
  their means and take ranks 21 to 44.
- **C25, rounding.** The fit separates tied residuals by up to about 10⁻¹⁴. Round them to nine decimals to restore the
  order by cell index. No residual here is within 10⁻¹¹ of a boundary of that rounding. Without it each set of tied
  cells keeps the same ranks in another order.
- **C25, quantiles.** Put each quantile z into the series φ(z)(z + z³/3 + z⁵/(3 × 5) + …), which is the normal probability
  between zero and z. Four quantiles are also compared with the inverse error function at 40 digits in mpmath.
- **C19, both links.** Of 20 subjects at each of the doses 0.5, 1, 2, 4 and 8, the numbers that responded are 1, 4, 9, 15
  and 19. mpmath solved the two score equations of each link at 40 digits. The coefficients of the log dose line are
  −1.51838024 and 1.98023068 for logit, and −0.87898913 and 1.15464989 for probit. Compare all 121 positions of each curve.
- **C19, published line.** Use the logit intercept and slope of the worked check on 97 positions from 0.125 to 0.5. The
  published median dose lies in the one step where the curve passes a half.

## Outstanding source comparisons

Keep the [worked checks](https://github.com/axiotypic/axiotypic-dotnet/issues/1023) for Christensen's third edition
separate from these synthetic checks. Before comparing the original figures, follow the
[source review rules](../../../docs/numerical-validation.md#where-real-data-comes-from), confirm permission, reconcile
two independent readings by key and have another reviewer check the measurements.

- C01 needs the original joint and marginal frequencies from Table 1.1.
- C05 needs the original exercise, knee and college tables and their level orders.
- C04 needs a source review of Example 2.1.1 and its rounding. The test takes its counts from the worked check.
- C06 needs the original paired tables of Exercises 2.7.10 to 2.7.12 and 10.8.6.
- C07 needs the temperatures and failures of the 23 flights in Table 2.1, and a resolution of the two standard errors of
  the slope, .1073 and .10823652. The Regression tests use invented readings.
- C08 needs the original stratum denominators and the classroom and exercise tables from chapter 3.
- C09 needs the injury counts and profile totals of Example 3.2.4. The synthetic 234 observations do not qualify it.
- C10 needs the injury counts of Example 3.2.4, and the conditioned totals and likelihood constants from them.
- C11 needs the original muscle-tension and opinion tables, their level orders and generating margins.
- C12 needs the published margins of the Gilby table in Exercises 3.8.12 and 3.8.13, with their common lower margins and
  a decision on Standard VIII.
- C13 needs the original Chapman measurements of Examples 4.1 to 4.4 and the one-step intercept from them.
- C14 needs the original tension counts and a resolution of the reported discrepancy for the WM and D model.
- C15 needs the original four-way cells and fixed totals in Tables 3.1, 4.7 and 4.9.
- C16 and C17 need the original opinion counts and partitions of section 4.6. The joint cumulative
  extension has no printed target.
- C18 needs the original predictors and class labels from Tables 4.11 to 4.13 and the binary sample
  of Exercise 4.8.13. The 21 synthetic profiles have different predictors.
- C19 needs the 12 doses and response counts of Table 4.21, for the fit and its deviance. The Regression tests take the
  estimates and variances from the worked check, and use invented counts for a fit. The worked check has no probit
  estimates, so the published curves of both links also wait for these counts.
- C20 needs a separate comparison with the original classifications and counts in Table 5.1 and sections 5.1 to 5.3.
- C22 needs the original 2⁴ table of Table 6.2 and its reported estimates.
- C23 needs the original opinion table of §6.3 and the order in which each selection path ranks its candidates.
- C24 needs the original opinion table of §6.3. Compare both Aitkin variants. The corrected ceiling is 55.06, with
  three minimal models. For the other variant, check whether the third edition uses .10 at every order without a
  correction. A review of this test reports that Example 6.4.2 of the second edition does. The pair ceiling is then
  60.47 and the only minimal model is `[R][S][OA]`. At .05 it would be 63.74. Then compare every eligible edge in each pass
  of both edge searches at .05.
- C25 needs the 72 original counts of Example 6.7.1 to compare leverages, indicator tests and deletions. Check why
  the book reports 0.222 and 1.77 for the highlighted cell. The stated margins give 0.22382302 and 1.77818093. The
  order of the original residuals in a quantile plot needs the same counts.
- C29 needs the health categories, impossible combinations and observed zeros of Table 8.1.
- C30 still needs the religion table of Example 8.2.1 and the paired comparisons of Table 8.6 for exercises 8.4.2 to
  8.4.4. The synthetic tables check the degrees of freedom and model equivalence with different counts.
- C31 needs the melanoma counts of Tables 8.3 to 8.5, the table for `[GRI][GRS][GIS][RIS]` and the 53 cases of Exercise
  11.8.1. The synthetic tables have the same numbers of cells and ranks, with other counts.
- C32 needs the original table of Example 8.3.3, if it gives counts. The test chooses its own six positive counts.
- C35 needs the original contrast conventions, classroom and injury measurements and unordered ratings in Table 10.1.
- C36 needs the eight response counts of the three drugs in Example 10.6.1 and their printed sums of squares.
- C37 needs the grouped injury counts of chapter 11.
- C38 needs the chapter's original exposure, odds and estimability examples beyond the constructed checks.
- C46 needs a source review of Exercise 2.7.5. The test takes its margins from the worked check.
- C47 needs the original counts of Table 14.2. The test uses other counts with the same numbers of tables.
- C48 needs the original counts of Table 14.6. The test uses other counts with the same six weights.
- C49 needs the original counts of Table 15.1, for the singular values, coordinates and distances in the
  [worked check](../../../docs/categorical-models-checks.md#c49).
- C50 needs the original 16 rows of §15.4. The test has the same column totals, with its own two-way table.

A boundary fit has its own result type. No comparison above uses it as a regular fit.
