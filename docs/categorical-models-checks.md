# Checking categorical models against worked examples

Use this reference design with the [implementation plan](categorical-models-plan.md). Chapter, section, exercise and
table numbers refer to Ronald Christensen, [Log-Linear Models and Logistic Regression, third
edition](https://doi.org/10.1007/978-3-031-69038-9) (2025). The proposed targets below include independent calculations,
rounded comparisons, qualitative checks and deliberately constructed examples. Treat these as review targets until the
inputs and expected results have been independently checked.

## How to qualify an example

Use two independent decisions. **Method verification** requires public calls in a package consumer, an analytic or
independently computed fixture, negative tests, documentation and equivalent C# and F# outcomes. **Book replication**
requires the correct input and recoding, an independently reviewed comparison and a documented explanation for any
material difference. A synthetic analogue can pass the method gate while the original example remains open.

### Reference data policy

Follow [the validation rules](numerical-validation.md#rules-for-every-reference) and the [data
decision](https://github.com/axiotypic/axiotypic-dotnet/issues/54). Keep the PDF, extracted pages, unapproved
transcriptions and local paths outside the public repository. Prefer a licensed original deposit with its source, date,
version, notice and checksum. For a recent publication agree the measurement-only transcription in its task before using
it. Make two independent readings, compare entries and printed totals by script, then have a different reviewer compare
every value to the source and record that review. Do not copy statistical-package data files.

For each family put eligible fixtures beside the tests, following the existing ReferenceValues layout. Store data,
expected values and generator metadata separately. Pin source version, transformation, row order and exclusions. Keep
raw inputs immutable. Use a C# conversion or verification script following repository conventions. Reference fits can
run separately from offline CI. Prefer exact or certified results, then two independent programs, then one. A comparison
to another path through the same factorization is a useful invariant with limited independence.

For **Chapman** verify all 200 observation IDs, six covariates, units, event coding, the subset used for each fit and
response total before ranking subsets. For **trauma** verify all 300 case identities, measured covariates, injury-type
coding, six elicitation rows and any changes relative to an external edition. Preserve row numbers for deletion
diagnostics. A public fixture needs separate permission review. If complete inputs remain unavailable, keep a named
pending comparison, test the available aggregates and use generated rows for method verification. Apply the same
evidence rule to every other example.

### Test manifest and numerical rules

Each case below expands into one or more test methods. For example, `C09_Fit_PreservesAllPairMargins`,
`C09_FixedAB_RecoversGroupedLogits` and `C09_MarginsOnly_ReportsUnavailableResiduals` exercise different contracts.
Attach test IDs to each assertion, failure case and worked display. In the issue, set tolerances before testing the
implementation.

Use the test-only `CaseManifest` and `ReferenceResult` in the owning Regression suite for the first synthetic table.
Keep dense input, a second keyed reading and exact reference quantities independently checkable. Compare the axes,
ordered levels, support, cell keys, counts, fixed denominators and event before fitting. A changed reading must fail
before any floating-point comparison.

For C09 record only the source and verification protocol until the data decision permits a fixture. Use Christensen,
third edition, Example 3.2.4, with rollover, ejection and severity in that order. Severity varies fastest, with severe
last. Review all eight measurements and the four AB totals independently, including the source labels and units. Verify
the total of 820, rank seven, one residual degree of freedom and all pair margins. Use separate independent Poisson and
fixed-AB checks. Compare the fitted counts, probabilities, likelihood constants and deviance with an independent margin
solve and grouped fit. The [first milestone](categorical-models-plan.md#first-milestone) gives the rounded comparisons.

Require a source version, rights decision, retrieval date, transformations, checksum for any copied file, a separate
reviewer for typed data and an independently derived result. Record the deterministic procedure or random seed,
reference precision, uncertainty, tolerances and expected failure behavior. Reject incomplete provenance. Never
substitute a synthetic result for C09.

| Output | Proposed check before merge |
| --- | --- |
| Counts, cell keys, ranks, df, steps, support, rational examples | Exact equality on well-posed fixtures. Compare sets up to stated tie rules. For near-rank ties test reported tolerance, alias map and estimable projection. |
| Analytic and deterministic outputs | On well-scaled examples with full precision start at absolute 10⁻¹⁰ plus relative 10⁻⁸ times the reference magnitude. Add the documented rounding uncertainty of the reference. Check relative and absolute equation residuals independently. Choose conditioning-specific limits before running the candidate. |
| Iteration | For the small regular examples target max absolute equation error divided by max(1, magnitude of its target) ≤ 10⁻⁹. Compare solver paths, starting points, fitted values, scores and log likelihood. For bounded or nonlinear problems verify a projected gradient and independent objective values. Require explicit iteration and allocation budgets. |
| Book rounding | Use half a unit of the final displayed digit only for values rounded once. Reproduce documented intermediate rounding separately. Where truncation, simulation or disagreement is plausible, investigate and record it. Never widen a threshold to match a new fit. |
| Exact laws | Compare rational masses by cross multiplication on tiny supports and require the sum to be one. For stable floating accumulation on the small examples target absolute 10⁻¹². Check the observed mass, full enumeration count, chosen tail and all ties independently. |
| Simulations | Record seed and stream, estimator, draws, Monte Carlo SE and decision rule. For prespecified posterior means propose agreement within four combined Monte Carlo SEs plus deterministic integration error. Use a separate quantile SE for medians. For multiple comparisons predefine simultaneous bounds. Require sensitivity to a deliberately wrong prior or omitted Jacobian. |
| Chains and importance sampling | For a release-grade reference run propose at least four chains, split R-hat ≤ 1.01, bulk and tail effective sizes ≥ 8000 for target summaries, no divergences or depth hits. Increase runs before qualification if precision is insufficient. For weighted estimates report effective size, largest weight, overlap and repeated-run uncertainty. These are proposed gates. |
| Figures and theory | Compare source coordinates and labels before checking SVG output. Test distances and projectors up to equivalent orientation. For theory require a named statistical reviewer and assumptions with counterexamples, independently of numerical tests. |

### Numerical review items

| Case | What should be preserved |
| --- | --- |
| C04 | With original counts the Pearson statistic is 8.29792139. Using the printed rounded pooled SE gives 8.28160494. Keep the default continuity correction out of the uncorrected comparison. |
| C07 | The book’s temperature SE .1073 differs from the centered-information result .10823652. Verify flight coding, precision and covariance convention. Keep the discrepancy visible. |
| C14 | Table 4.2 prints 4.669 for {WM}{D}. Margin cycling and an independent grouped-logit score solve both gave 4.664387965. Recheck the transcription and original calculation before accepting a reference. |
| C16 | The decided/undecided deviance recomputed from the 72 cells was 5.17655889. The book gives 5.176. Preserve original precision and flag the difference. |
| C25 | The chapter gives .222 for leverage and 1.77 for the adjusted SE. The independent margin formula gives .22382302 and the grand-total correction gives 1.77818093. Check precision and scale separately. |
| C27 and C36 | Retain printed values such as 27.17 and 14.0173 alongside the full-precision calculations. Trace rounding of intermediate fitted means and weights before deciding the reference. |

### Worked model grids

**C14.** Each logit generator applies to high tension vs low. In the Poisson representation include [WMD] in every fit
and attach T to each listed generator. The recalculations here used positive starts and margin cycling. The {WM}{D}
cross-check solved for four WM intercepts at each trial drug coefficient, then solved the remaining drug score.

| Logit terms | Residual df | Calculated G² |
| --- | --- | --- |
| `WM WD MD` | 1 | 0.11099764 |
| `WM WD` | 2 | 2.80985411 |
| `WM MD` | 2 | 0.11952000 |
| `WD MD` | 2 | 1.05826754 |
| `WM D` | 3 | 4.66438796 |
| `WD M` | 3 | 3.72560199 |
| `MD W` | 3 | 1.05961206 |
| `W M D` | 4 | 5.31061315 |
| `W M` | 5 | 11.35096007 |
| `W D` | 5 | 12.28894207 |
| `M D` | 5 | 7.69785265 |

**C15.** Each row adds the listed generators to [RSA]. To fit a direct nominal logit, remove O from the listed response
interactions and fit the corresponding category-specific terms. An O-only term supplies class intercepts. The effective
nominal parameter count is 48 − df. For every fit compare the 24 three-category probabilities, their normalization,
totals, class contrasts and covariance. Compare independent Poisson and IPF solutions.

| Add to RSA | Residual df | Calculated G² |
| --- | --- | --- |
| `RSO ROA SOA` | 10 | 6.11701271 |
| `RSO ROA` | 20 | 7.55117047 |
| `RSO SOA` | 20 | 13.28879806 |
| `ROA SOA` | 12 | 16.62214758 |
| `RSO OA` | 30 | 14.42823357 |
| `ROA SO` | 22 | 17.79106237 |
| `SOA RO` | 22 | 23.08991826 |
| `RO SO OA` | 32 | 24.39398033 |
| `RO SO` | 42 | 87.54037719 |
| `RO OA` | 34 | 34.41206824 |
| `SO OA` | 34 | 39.62584545 |
| `RO` | 44 | 97.06405532 |
| `SO` | 44 | 101.86530302 |
| `OA` | 36 | 49.36526888 |
| `O` | 46 | 111.05354853 |

### C19. Dose-response reference calculation

For Table 4.21 take the natural logarithm of dose. At each trial slope find the intercept that makes the fitted total 39
of 120, then bisect the remaining log-dose score. Invert the 2 × 2 information matrix with weights 10p(1−p). Require
both absolute score residuals to be below 10⁻¹² in the reference solve.

| Quantity | Provisional value |
| --- | --- |
| Intercept a and slope b | 3.8746668850 and 2.7122145620 |
| Var(a), Cov(a,b), Var(b) | 1.1761475037, .6901304249, .4215124956 |
| G² and residual df | 11.0753145061 and 10 |
| w = −a/b, SE(w) | −1.4285989536 and .09369033994 |
| exp(w) and delta SE on the original scale | .2396444401 and .02245236906 |
| 99% delta interval on original scale | [.181811628, .297477252] |
| Exponentiated 99% delta interval on log scale | [.188260896, .305052503] |
| 99% Fieller set mapped to original scale | [.195384596, .379679689] |

Use the book’s critical value 2.5758 for this comparison. For response probability α set q to its link value. Solve (a +
bw − q)² ≤ z²[Var(a) + 2w Cov(a,b) + w² Var(b)] as an inequality. Map all accepted pieces back through the inverse dose
transform. The two delta intervals use different scales. A test that silently substitutes one for the other should fail.

### C40–C45. Bayesian reference calculations

For the flights use independent Beta(1,.577) and Beta(.577,1) distributions on probabilities at 55 and 75 °F. For
independent uniforms u,v take p55 = 1 − u^(1/.577) and p75 = v^(1/.577). On each link linearly interpolate the
transformed probabilities on the temperature scale, invert the link at each observed temperature, and multiply the
Bernoulli factors. Integrate the product over the unit square. Divide a likelihood-weighted moment integral by the
evidence. Omit the 18th observation by its original index and leave the priors unchanged.

| Estimate | All flights | Without case 18 |
| --- | --- | --- |
| Logit evidence | 4.335001091 × 10⁻⁶ | 5.996321088 × 10⁻⁵ |
| Logit posterior mean slope | −.201148245 | −.263849364 |
| Probit / logit evidence | 1.09023138 | 1.17363019 |
| Complementary log-log / logit evidence | 1.41300670 | 1.14203425 |

These are provisional calculations. A tensor product Gauss–Legendre calculation used 64, 128, 256, 512 and 1024 points
per dimension. The final two estimates of the full complementary log-log ratio differed by about 1.3 × 10⁻⁷. That
difference is a convergence check and provides no certified error bound. Use an independently reviewed high-precision
reference to set the production tolerance. Compare the deletion curve, the reciprocal ratio and the posterior odds for
nonuniform model priors.

## Chapter index

R codes identify a method or a theoretical question. C codes identify a reusable test or review. Read the rows alongside
the [review units](categorical-models-plan.md#review-units). A row specifies the tasks that use the case. A test for one
task need only exercise its part of the analysis.

### Chapter 1. Probability, sampling and dispersion

| Method | Sections | Analysis | Tasks | Cases |
| --- | --- | --- | --- | --- |
| R01 | 1.1–1.2 | Conditional probability, independence and moments | T1, T4 | C01 |
| R02 | 1.3, 1.5 | Binomial and Poisson laws | T4 | C02 |
| R03 | 1.3.1 | Intervals for a proportion | T4 | C02 |
| R04 | 1.4 | Multinomial and product-multinomial samples | T4, I2 | C02, C10 |
| R05 | 1.6 | Extra-Poisson variation and mixtures | T4, L3, B6 | C03, C34, C45 |

#### C01

**Examples 1.1.0–5, §§1.1–1.2** · T1, T4

Translate odds to probabilities and back. In Table 1.1 recover hair masses .3, .6, .1 and eye masses .4, .5, .1. Verify
.12/.4 = .3. Enumerate two- and three-way factorizations, dependence after conditioning, expectation and covariance. A
zero conditioning event has no defined conditional law.

#### C02

**§§1.3–1.5, Examples 1.4.1–2** · T4

For N = 50 and probabilities .04 and .12 expect means 2 and 6, variances 1.92 and 5.28, covariance −.24. Fix totals 30
and 20 instead and get zero cross-group covariance. Verify conditional Poisson probability .290304 for k = 3 of 7 at p =
.4. Invert the score inequality for Wilson endpoints. Test Wald and logit limits at 0, 1 and an interior proportion.

#### C03

**§1.6, §§9.3–4, §13.5** · T4, L3, B6

Check Poisson variance equals mean and mixed variance equals E(λ) + Var(λ). Verify a gamma-Poisson mixture by moments
and independent summation, beta-binomial and Dirichlet-multinomial fixed totals, and lognormal mixing separately.
Specify the dispersion tail and conditioning.

### Chapter 2. Two-way tables and simple logistic regression

| Method | Sections | Analysis | Tasks | Cases |
| --- | --- | --- | --- | --- |
| R06 | 2.1–2.3 | Independence and homogeneity | I1 | C04, C05 |
| R07 | 2.1–2.3 | Proportion differences, odds ratios and local association | I1, I2 | C04, C05, C35 |
| R08 | 2.4–2.5 | Independence MLE, G² and interaction plots | I1, T3, Q1a | C04, C05 |
| R09 | 2.6 | Simple logistic regression | L1, L4 | C07 |
| R10 | 2.7.4, 2.7.6–10 | Partitioning, Yule’s Q, residuals, divergences and symmetry | I1 | C04, C05, C06 |
| R11 | 2.7.5, 2.7.11–12 | Fisher and McNemar for small paired or fixed-margin data | X1, I1 | C06, C46 |

#### C04

**Example 2.1.1, §§2.2 and 2.4** · I1, I3, L1

For 309/500 vs 319/600 get OR 1.425084935, SE of log OR .123147729, uncorrected X² 8.29792139, corrected 7.949241944 and
G² 8.322319551. Check pooled score, unpooled interval, Yule Q, grouped LR and 2N times mutual information in nats.
Recompute the book’s 8.2816 using rounded SE .0300 only.

#### C05

**Examples 2.2.1, 2.3.0–1, 2.3.5, 2.4.2, 2.5.3 and exercises 2.7.4–10** · T3, I1, Q1a

Check exercise–personality totals 3182 and the residual sign pattern in 2.3.0. Knee margins (36,7,9) and (31,14,7) give
G² 3.17323123 and X² 3.22884207 on 4 df. Verify adjacent vs reference odds, Lancaster–Irwin G² and df sums,
Freeman–Tukey and divergence limits. College data give X² about 16.16 and G² 16.39 on 6 df. Verify every plotted log
count.

#### C06

**Exercises 2.7.5, 2.7.10–12, 10.8.6** · I1, I3, X1

For the printed Fisher subtable fix row sizes 5, 8 and total successes 10. Masses for 2–5 are (10,80,140,56)/286. Expect
observed 80/286 and probability-ordered two-sided 146/286. Use the printed subtable independently of its row caption.
For 205 pairs check discordants 28 and 20, uncorrected McNemar 64/48, exact binomial tail, full symmetry X² 1.65699081
and marginal homogeneity X² 1.38297872 using the null covariance on two independent differences. Verify symmetry entails
both marginal homogeneity and quasi-symmetry.

#### C07

**Table 2.1 and Example 2.6.1** · L1, L4, B2

Treat failure as event for 23 flights. Fit intercept about 15.043 and slope −.2321627442 with SE .1082365216. Recompute
by profiling the intercept and centered information. Record the printed .1073 separately. Verify predictions, residual
scale, extrapolation warning at 31 °F and sparse Bernoulli goodness-of-fit caveat.

### Chapter 3. Three-way and higher-dimensional tables

| Method | Sections | Analysis | Tasks | Cases |
| --- | --- | --- | --- | --- |
| R12 | 3.1–3.2, 3.4 | Simpson reversals, independence and homogeneous odds ratios | G1, T3, I3 | C08, C09 |
| R13 | 3.3, 10.5.2 | Iterative proportional fitting (IPF) | Z1 | C09, C12 |
| R14 | 3.4–3.5 | Nested tests and sampling plans | I2, I3 | C10, C15 |
| R15 | 3.6 | Deviance R², adjusted R², AIC and Cₚ | I3 | C23 |
| R16 | 3.7–3.8 | Higher-order hierarchical terms and stratified tests | T2, I1 | C08, C11 |

#### C08

**Examples 3.0.1–3.2.3, 3.4.1–2 and exercise 3.8.9** · T1, I1, I3, G1

Recover the reversal from .75 vs .667 and .333 vs .25 within strata to .50 vs .579 overall. On the classroom table
compare independence with `[1][23]`, G² about 16.42 − 5.56 = 10.86 on 2 df. Verify the other joint and conditional
independence models, marginal test equivalence and the Mantel–Haenszel numerator and conditional variance by direct
stratum enumeration.

#### C09

**Example 3.2.4 and §§3.3, 10.5, 11.1** · T1, T2, T3, I2, Z1, Z2

For the eight injury cells fit `[AB][AC][BC]`. Require rank 7, df 1, X² .04322558220, G² .04332602889 and all pair
margins. Compare every fitted count and conditional probability with the [first
milestone](categorical-models-plan.md#first-milestone). Repeat from sufficient margins alone and from binary matrix
columns.

#### C10

**§§3.4–3.6, 10.2–3, 12.3** · I2, I3

For injury compare `[AB][AC]` against `[AB][AC][BC]`. Reduced G² 13.39684830, LR difference 13.35352227 on 1 df, nested
Pearson 13.49185253. Residual X² subtraction instead gives about 13.38087. Verify common-offset restrictions, Wald and
efficient score from independent information matrices. Test conditioned totals and comparable likelihood constants.

#### C11

**Examples 3.7.1–2, §4.5** · T2, T3, I3, Z1

Use the 16 muscle-tension cells in T,W,M,D order. Main, all pair and all triple fits give G² 127.3506927, 47.66855347
and .1109976383 on 11, 5 and 1 df. Verify each generating margin and alias mapping. On the four-factor opinion table
repeat main and hierarchical fits with a different level order.

#### C12

**Exercises 3.8.12–13 and §10.5.2** · Z1, Z2, Z3

Use only the supplied Gilby margins, reconcile common lower margins and document Standard VIII handling. Compare each
identifiable statistic to a completed-table fixture with the same margins. Reject incompatible margins. Two distinct
completions must agree on fitted means, while absolute residual fit remains unavailable without extra data.

### Chapter 4. Logit models, discrimination and allocation

| Method | Sections | Analysis | Tasks | Cases |
| --- | --- | --- | --- | --- |
| R17 | 4.1, 4.5 | Multiple logistic and ANOVA-type binary models | L1, T3 | C13, C14, C37 |
| R18 | 4.2 | Predictive fit and lack of fit | L4 | C13 |
| R19 | 4.3 | Residuals and leverage | L4 | C07, C13 |
| R20 | 4.3–4.4 | Deletion, influence and subset ranking | L4, I4a | C13 |
| R21 | 4.6 | Baseline and adjacent-category logits | M1, M2 | C15, C16 |
| R22 | 4.6 | One versus rest, continuation ratios and pooled comparisons | M2 | C16 |
| R23 | 4.6, 11.5 | Joint ordinal and dedicated multinomial regression | M1, M3 | C15, C17 |
| R24 | 4.7, 11.7 | Retrospective classification and allocation | M4 | C18 |
| R25 | 4.8.8–13 | Stimulus response and inverse prediction | L2, L5 | C19 |

#### C13

**Chapman examples 4.1–4.4** · I4a, L4

For 200 cases recover 26 events. Bin by fixed tenths, left inclusive with 1 in the last interval. Six occupied bins
contain 99, 60, 22, 10, 7, 2 cases. Sum squared observed-minus-midpoint-expected counts divided by midpoint expectations
to get 4.13795094 (printed 4.138). Check correlations, residuals, leverage, exact and one-step deletion, subset ranks
(leading Cₚ 1.66, 2.88, 3.13, 3.49, 3.59) and the age, cholesterol, weight intercept −9.2559 vs one-step −9.21822.
Aggregates test bin arithmetic only until the complete rows are verified.

#### C14

**Tables 4.1–4.4, Example 4.5.1** · T3, I3, L1

Keep [WMD] saturated and T as high tension. Compare eleven grouped binomial models with Poisson fits using the model
grid in the protocol. For {MD}{W} match fitted high and low counts near 2.31 and 3.69, odds .625 and weight odds ratio
about 1.22. Investigate the {WM}{D} discrepancy separately.

#### C15

**Tables 3.1, 4.7 and 4.9, §11.5** · T2, I2, Z1, M1

Use R,S,O,A sizes 2,2,3,6 and N = 2385. Require all 15 rows in the [model grids](#worked-model-grids) via Poisson,
margin cycling and joint nominal likelihood. `[RSA][RSO][OA]` has Poisson rank 42, 24 fixed totals, effective rank 18
and df 30. First support/opposition odds 2.51852127. Rebase, compare class covariance via contrasts and test a held-out
design.

#### C16

**§4.6, exercise 4.8.14** · M2, S1

Order Undecided, Yes, No. Discard undecided and obtain G² 9.10446340 on 15 df. Decided vs undecided gives 5.17655889 on
15 df. Verify the smaller fit near 12.71 on 16 df. For the first recode check trend, tied male effects and combined fits
near 10.18/19, 9.110/16 and 10.19/20. Sum sequential deviances only for compatible factorizations. Include a one-vs-rest
counterexample.

#### C17

**§§4.6, 11.5, cumulative extension** · M3

Check the book’s cumulative partitions in the declared order. With intercept-only counts (2,3,5) recover cumulative
probabilities .2 and .5 and logits −log(4) and 0. On a multi-profile fixture verify shared and nonparallel likelihood by
independent constrained optimization. Reject crossing probabilities. The book gives no printed joint ordinal fit target
here.

#### C18

**Tables 4.11–4.13, §§4.7, 11.7 and exercise 4.8.13** · M4

Keep the 21 observed profiles with class totals 6,10,5. Reproduce G² 12.30232045 on 36 df. At (4.1,1.1) on the specified
log predictors, allocation with proportional priors is (.43338569,.56501594,.00159837). Equal priors give .55970327 for
A. Verify cross-population log ratios, covariance, new profiles and a retrospective binary sample.

#### C19

**Table 4.21, exercises 4.8.8–12 and 11.8.2–3** · L2, L5, Q1b

Check 12 groups of 10, 39 events, log dose and both 99% constructions in the protocol. Test transformed stimulus
thresholds and percentiles, probit vs logit curves, extrapolation and a separate weak-slope example whose Fieller set is
disconnected. Check the declared plotting grid against the inverse-link values at both endpoints and selected interior
doses.

### Chapter 5. Independence, graphs and recursive models

| Method | Sections | Analysis | Tasks | Cases |
| --- | --- | --- | --- | --- |
| R26 | 5.1–5.2 | Graphical and decomposable model recognition | G1 | C20 |
| R27 | 5.2–5.3 | Closed-form means and collapsibility | G1, G2 | C08, C20 |
| R28 | 5.4 | Recursive models and deviance decomposition | G2 | C21 |

#### C20

**Table 5.1, §§5.1–5.3** · G1, G2

Enumerate the book’s small generator sets and classify graphical, decomposable and neither. Under `[RSO][OA]`, O
separates RS from A. Reconstruct every mean with the shared separator, including 80 × 281 / 1548 = 14.52196382. Verify
collapses onto RSO and OA and a failed collapse under confounding. Check disconnected and repeated separators.

#### C21

**Examples 5.4.1–5, last graph on printed p. 231** · G2

For mouse data fit independent M,D, then W given M and T given M,D. Compare the three contributions from `[M][D]`,
`[WM][MD]` and `[WMD][TMD]` to a direct joint probability calculation. Total G² 45.82682405. Trace conditional
independences and check alternative orders and response blocks. No causal direction is inferred from fit.

### Chapter 6. Model selection and evaluation

| Method | Sections | Analysis | Tasks | Cases |
| --- | --- | --- | --- | --- |
| R29 | 6.1–6.3 | Forward, backward and stepwise procedures | G3 | C22, C23 |
| R30 | 6.2.4 | Testing a term last | G3, I3 | C22 |
| R31 | 6.4–6.5 | Aitkin and graph-restricted backward search | G4 | C24 |
| R32 | 6.6–6.8 | Model choice, influential cells and conclusions | G3, G5, Q1a, Q1b | C23, C25 |

#### C22

**Examples 6.2.1–7, Table 6.2 and Example 10.4.1** · I3, G3

Use all subsets of T,W,M,D in the 16-cell saturated design. With ±1 coding verify XᵀX = 16 I. Check unweighted log-count
ANOVA sums of squares for WM about 5.631 and WMD 3.286 separately from the last-entered Wald statistic with variance
Σ(1/n)/256. Compare marginal, partial and joint order tests.

#### C23

**§6.3 and Example 6.6.2** · I3, G3

For the opinion table under joint sampling start at four main effects, G² 121.46563813. Simple forward at .10 ends
`[RO][SO][OA]` at 36.59961976 on 48 df. Capture each forward, backward and alternating path and compare candidate
ordering. `[RSO][OA]` has G² 24.76592542 on 45 df, A − q about −65.23, R² .80 and adjusted .72. Do not import [RSA] from
C15.

#### C24

**§§6.4–6.5** · G4

Check both Aitkin variants. At the 55.06 criterion `[R][S][OA]` has G² 59.77736. Minimal adequate models `[RA][S][OA]`,
`[R][SO][OA]` and `[RO][S][OA]` give 53.76977, 50.58911 and 45.78787. For graph deletion at .05 remove SA first. At the
next step RO is excluded by Wermuth and available under Edwards–Kreiner. Match all eligible neighbors.

#### C25

**Example 6.7.1, §§6.8, 10.2.3 and 10.7** · I2, G5, Q1a, Q1b

On `[RSO][OA]` the 72 leverages sum to 27. For the highlighted 24 compute h = a + b − ab with a = 80/1548 and b =
281/1548. Expect .2238230208, adjusted residual 2.823093797, one-step Poisson Cook distance .08511984939 and
grand-total-adjusted fitted count SE 1.778180926. Verify the indicator refit, legal margins and display order
separately.

### Chapter 7. Quantitative levels and unknown scores

| Method | Sections | Analysis | Tasks | Cases |
| --- | --- | --- | --- | --- |
| R33 | 7.1–7.2 | Fixed scores, trends and row or column effects | S1 | C26 |
| R34 | 7.3–7.4 | Two-stage screens for unknown scores | S2 | C27, C28 |
| R35 | 7.3–7.4 | Jointly estimated scores and nonlinear association | S3 | C27, C28 |

#### C26

**Examples 7.1.1 and 7.2.1** · S1

For the 4 × 4 cholesterol table use scores 1–4 with categorical main effects. Rank 8, γ .1043620962, G² 7.429080407 on 8
df, adjacent OR about 1.11. Test row and column slopes separately. With opinion age codes 1–6 check linear and quadratic
G² near 29.33/53 and 26.99/51. Degree five recovers the full age effect.

#### C27

**Table 7.1, Example 7.3.1** · S2, S3

For the 3 × 3 visitation table independence G² 38.35297073 on 4 df. Models 11, 12, 13 reduce it by 37.13979727,
27.17628247, 23.58992672 on 2, 2, 1 df. Check the fitted log means used in the second step. Require an independent
optimum for any joint nonlinear fit.

#### C28

**Rosenberg, Tables 7.2–7.4** · S2, S3

Group high vs low over 3 × 6 profiles. Additive G² 26.39 on 10 df. Models 5, 6, 7 have df 8, 5, 9, ML residual deviances
12.76, 12.07, 25.58 and two-stage 16.34, 13.25, 26.34. Verify separate nonadditivity tests and the null Jacobian rank.
Check fitted probabilities across starts.

### Chapter 8. Structural and sampling zeros

| Method | Sections | Analysis | Tasks | Cases |
| --- | --- | --- | --- | --- |
| R36 | 8.1 | Structural zeros | T1, T2, Z4 | C29 |
| R37 | 8.2, 8.4 | Splitting categories and paired comparisons | Z4, S4 | C30 |
| R38 | 8.3 | Sampling zeros in a regular model | T3, Z4 | C29, C31 |
| R39 | 8.3, 10.5.2 | Extended MLE and boundary inference | Z3, Z4 | C31, C32 |

#### C29

**Table 8.1, Examples 8.1.1–2** · T1, T2, T3, Z4

Mask the two impossible health cells. For all pairs obtain 14 rows, rank 12, df 2 and G² 2.02653360. For `[SA][H]`
obtain 7 df. Verify the duplicated product is aliased, original indices are retained and a nonzero masked count fails.
Compare with a feasible observed zero that retains positive mean.

#### C30

**Example 8.2.1, exercises 8.4.2–4** · Z4, S4

For the religion split preserve the legal combinations and fixed predictor totals. Compare full split and unsplit models
near .4 on 3 df, then `[RY][YS]` near 11.2 on 6 df. Check reduced and collapsed divergence partitions. Convert Table 8.6
to 21 pairs and seven possible winners, 42 legal cells. On complete connected support expect 21 − 6 = 15 residual df and
identical estimates under both representations.

#### C31

**Examples 8.3.1–2, Tables 8.3–8.5, exercises 8.4.1 and 11.8.1** · Z3, Z4, M1

Under `[TSA][TR][AR]` check 63 cells and rank 33, then `[TSA][TAR]` with overlapping exclusions gives 61, rank 43 and G²
about 21.90 on 18 face df. Use the book’s modified melanoma count. For `[GRI][GRS][GIS][RIS]` verify 36 → 24 supported
cells and rank 24. Use the 53-case nodal table as a sparse logistic vs table stress test.

#### C32

**Example 8.3.3, §§10.5.2 and 12.2** · Z3, Z4

On 2 × 2 × 2 with opposite corners zero and six illustrative positive counts, all pair margins are positive. The sum of
the two corner means is forced to zero. Require a verifiable certificate, six supported cells, rank six, face df zero
and no regular p-value. Perturb a corner and repeat.

### Chapter 9. Generalized linear models

| Method | Sections | Analysis | Tasks | Cases |
| --- | --- | --- | --- | --- |
| R40 | 9.1–9.2 | Canonical Gaussian, binomial and Poisson GLMs | L1 | C07, C14, C33, C34 |
| R41 | 9.1–9.2, 4.8.10 | Gamma, exponential and other links | L2 | C19, C33 |
| R42 | 9.3–9.4 | Pearson and deviance estimates of dispersion | L3 | C34 |
| R43 | 9.3–9.4 | End-to-end estimated-scale count inference | L3 | C34 |

#### C33

**§§9.1–2, exercises 9.5.1–6** · L1, L2

Use positive observations 1, 2, 4, 5. An intercept-only gamma fit has mean 3 under identity, log and negative
reciprocal, with predictors 3, log(3), −1/3. Exponential fixes shape one. Check gamma log likelihood, score and
curvature, arbitrary precision weights, invalid means, binomial probit and cloglog fits and finite differences on
moderate and tail inputs. These are constructed tests.

#### C34

**§§9.3–4** · L3

For constructed Poisson counts (1,3,6,2,9) check Pearson dispersion 2.547619048 and unit intercept variance 1/21. Scaled
variance equals their product. Independently compute D/4, scaled deviance and nested F with a group predictor. Verify
binomial overdispersion, fixed-scale and ordinary Gaussian F reductions. Challenge consistency assumptions with one
trial per profile.

### Chapter 10. Matrix methods for log-linear models

| Method | Sections | Analysis | Tasks | Cases |
| --- | --- | --- | --- | --- |
| R44 | 10.1, 10.5.1 | Design matrices and iterative estimation | T2, T3, Z2 | C09, C35 |
| R45 | 10.2–10.4 | Multinomial covariance and linear constraints | I2, I3 | C10, C25, C35 |
| R46 | 10.2.3, 12.3 | Pearson comparison of nested models | I3 | C10 |
| R47 | 10.5.2 | Matrix IPF and sufficient statistics | Z1, Z2 | C09, C12, C35 |
| R48 | 10.6 | Grizzle–Starmer–Koch weighted fits | I4a, I4b | C36 |
| R49 | 10.7, 10.8 | Outliers, Cook distance and marginal homogeneity | G5, I1 | C06, C25 |

#### C35

**Examples 10.0.1–10.2.7 and §§10.3–5, exercises 10.8.1–5** · T2, I2, I3, Z2

Construct the 3 × 4 and 2 × 3 × 2 design spaces, compare projections and ranks including redundant columns. Reproduce
injury and classroom odds contrasts under zero and sum restrictions. Check fixed-stratum covariance, saturated log
variances, one Fisher scoring step and constrained null fits. Permute columns and validate estimable vs aliased linear
combinations. Also verify the uniform-association identity under the stated symmetry conditions and the unordered rating
pairs in Table 10.1. Equal independent rating margins give pᵢ² on the diagonal and `2pᵢpⱼ` off diagonal, hence a log(2)
offset on off-diagonal cells.

#### C36

**Example 10.6.1 and §10.6.1** · I4a, I4b

For the drug table whiten log counts by √n. Use ±1 coding with columns 1,A,B,AB,C and reduced 1,A,B. At unit scale
expect SSE 1.734788677 and 14.01720466, difference 12.28241599 on 2 df. Check the printed rounded values separately.
Test function-of-proportions covariance and a zero-count Koch variant with documented larger model.

### Chapter 11. Matrix methods for logits

| Method | Sections | Analysis | Tasks | Cases |
| --- | --- | --- | --- | --- |
| R50 | 11.1–11.3 | Logistic likelihood, Newton scoring and tests | L1, I3 | C07, C37 |
| R51 | 11.2, 11.4–11.6 | Criteria, empirical-logit WLS and asymptotics | I4a, L4, Q2 | C13, C37, C39 |
| R52 | 11.7 | Partial and extended likelihood for retrospective data | M4 | C18 |
| R53 | 11.8.2–3 | LD50 inference and Fieller sets | L5 | C19 |

#### C37

**§§11.1–11.6** · I3, I4a, L4, M1

Regroup the injury data into four binomial profiles. Fitted probabilities (.29902234,.47936386,.65400482,.80314314)
reproduce C09. Compare Newton and scoring steps, Wald, LR, score and grouping-dependent criteria. Validate
empirical-logit weighting Np(1−p) with p from raw counts. Boundary proportions require an explicit response.

### Chapter 12. Maximum likelihood theory and applications

| Method | Sections | Analysis | Tasks | Cases |
| --- | --- | --- | --- | --- |
| R54 | 12.1–12.3, 12.5 | Existence, uniqueness, consistency and limit results | Q2 | C32, C39 |
| R55 | 12.2.1, 12.4 | Offsets and estimability | T3, I2 | C35, C38 |
| R56 | 12.4 | One-step weighting, saturated variances and side conditions | I4a, I4b, I2 | C35, C38 |

#### C38

**§12.2.1 and Examples 12.4.1–4** · T3, I2, I4a, I4b, Q2

For constructed events (2,4,9) and exposures (1,2,3) recover rate 2.5 and 2 df. Verify the 2 × 3 log odds and the 3 × 2
logit subspace, one-step weights, ANOVA side conditions, estimability and saturated fixed-total variances. Add a
constant log-exposure shift, check the compensating intercept change and unchanged predictions.

#### C39

**§§12.1–12.5, §§9.3, 10.2, 11.6** · Q2

Review existence in the interior, uniqueness of means vs coefficients, full-rank and offset assumptions, identifiable
estimands and each limiting regime. Include singular designs, sparse increasing profiles and boundary counterexamples.
Compare Monte Carlo rejection rates to a prespecified simulation band only where the reference law applies.

### Chapter 13. Bayesian regression and random effects

| Method | Sections | Analysis | Tasks | Cases |
| --- | --- | --- | --- | --- |
| R57 | 13.1–13.2 | Bayesian binomial and Poisson regression | B2, B6 | C40, C45 |
| R58 | 13.2.1–4 | Elicited probability priors, data augmentation and LDα | B1, B2 | C40, C42 |
| R59 | 13.3.1–4 | Estimative and predictive influence, model checks | B4 | C41, C42 |
| R60 | 13.3.5 | Link comparison with Bayes factors | B5 | C43 |
| R61 | 13.3.6, 13.4 | Sensitivity and posterior computation | B3, B4 | C42, C44 |
| R62 | 13.5 | Overdispersed log-linear model with random effects | B6 | C45 |

#### C40

**Examples 13.2.1–2, Tables 13.2 and 13.4** · B1, B2

For recruitment start with independent Beta(4,4) and Beta(4,1), prior means .5 and .8. For chosen trial counts check
exact beta posteriors. For flights use the two elicited profiles in the integration recipe. Compare posterior slopes,
interval summaries, predictive probabilities and LD25. Use a provisional median near 69.82 °F. Keep probability
uncertainty separate from new binary outcomes. Monitor derived LD25 with QuantilePrecision before sorting the draws.
Report unavailable quantities and Monte Carlo uncertainty.

#### C41

**§§13.3.1–4 and Figures 13.7–13.13** · B2, B4, Q1a

Refit each deletion with unchanged prior. Case 18 is influential and identical cases 13 and 14 are exchangeable. Compute
both KL directions and sum predictive Bernoulli divergences over the original profiles. Test Box’s global prior check
near .58 and local checks near .43 and .37 as historical simulations. Check posterior predictive results against
separate replicated draws. Compare selected row refits with an explicit rebuild. A flagged-only run is insufficient for
all 23 deletions.

#### C42

**Example 13.2.3, Table 13.1 and §§13.3.2–6** · B1, B2, B4

Use six independent profiles, the AGE × TI interaction and 300 verified rows. Check elicitation residuals for three
input quantiles, full, partial and justified flat-prior runs. Deletion diagnostics for cases 52, 232 and 173 are about
.55, .51 and .30. Independently omit prior profiles and compare the change in prediction. A six-profile synthetic test
cannot qualify those original case IDs.

#### C43

**§13.3.5 and Figure 13.13** · B3, B5

Match the full data BF21 and BF31 of about 1.09 and 1.41 and the ratio identity BF32 = BF31/BF21. Repeat all 23
deletions with the same probability priors. Use deterministic integration, importance weights and error estimates as
separate checks. Include the omit-18 values in the protocol. Check issue 822 alignment, units, conditioning history and
normalized prior requirements. Ensure evidence on deleted data uses identical retained keys across links.

#### C44

**§§13.3.6–13.4** · B1, B3, B4

Test a known normalized low-dimensional posterior, transformation Jacobian, mode, example-only Laplace comparison under
issue 591, split-t proposal and weight diagnostics. A 500-draw pilot with 4.4% maximum coefficient of variation requires
a factor 4.84 to target 2%, before safety rounding. Compare 5000 draws with the historical 1.4% precision report. Check
the 2500-to-10000 trauma design and t with 6 df independently of access to original observations.

#### C45

**§13.5 and Table 13.6** · B6

Check 38 hunters and 1302 trips. Center age at its unweighted mean, use normal coefficient variances 1000 in original
units and gamma precision with shape and rate .001. Compare mean quadratic coefficient −.002747 and mean random-effect
SD .437528 against independent chains. Compare new-person conditional rate to exp(xβ + σ²/2) at fixed hyperparameters.

### Chapter 14. Exact conditional tests

| Method | Sections | Analysis | Tasks | Cases |
| --- | --- | --- | --- | --- |
| R63 | 14.1 | Exact conditional independence for general tables | X2 | C46 |
| R64 | 14.2–14.3 | Three-factor and general conditional laws | X2 | C47 |
| R65 | 14.4 | Exact comparison of nested models | X3 | C48 |

#### C46

**§14.1 and exercise 2.7.5** · X1, X2

Enumerate the 3 × 3 table with both margins (1,2,3). Exactly 12 tables, total mass 1 and Pearson tail at ≥12 equal to
1/60. Independently sort by probability and by deviance. Validate exact 2 × 2 reductions, ties and empty margins.

#### C47

**§§14.2–3, Table 14.2** · X2

For `[AC][BC]` verify nine tables and observed probability .36. For `[B][AC]` verify 28 tables. Check every margin and
sum of weights with an independent factorial loop. Include a constrained cell, offset tilt, infeasible fiber, equivalent
constraints and a budget too small to complete.

#### C48

**§14.4 and Table 14.6** · X3

Condition on `[B][AC]`. Aggregate the 28 tables by the additional BC statistic. Six weights must be
(1,25,100,100,25,1)/252. The two extreme states have combined mass 2/252. Compare the grouped law before computing an
ordered p-value.

### Chapter 15. Correspondence analysis

| Method | Sections | Analysis | Tasks | Cases |
| --- | --- | --- | --- | --- |
| R66 | 15.1–15.2 | Residual SVD plot | V1, Q1a | C49 |
| R67 | 15.3 | Correspondence analysis (CA) | V1 | C49 |
| R68 | 15.4 | Multiple correspondence analysis (MCA) | V2 | C50 |

#### C49

**Table 15.1 and §§15.1–3** · V1, Q1a

For the 3 × 4 Lazerwitz table N = 1926. Pearson residual singular values 7.601415763 and 1.496097300 reconstruct X²
60.01982874. Two axes retain all inertia. Compare CA inertia X²/N, row 1–3 distance squared .2953907515, both sets of
coordinates and the cross-product reconstruction. Reflect axes and rotate tied singular subspaces in tests.

#### C50

**§15.4** · V2, Q1a

Construct a 16 × 7 complete indicator matrix with two ones per row and column totals (6,6,4,3,5,4,4). Check total
inertia (7−2)/2 = 2.5, the block cross-product identities and label order. Add a three-factor parity example with equal
pairwise margins and distinct joint tables.
