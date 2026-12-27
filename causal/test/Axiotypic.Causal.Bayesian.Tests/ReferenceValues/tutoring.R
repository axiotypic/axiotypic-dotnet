# Write tutoring.json: the posterior mean and mean square of the difference in the tutoring example, by numerical
# integration over the four coefficients. README.md explains the method and says how to run this.
source("../../../../numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()

# These were set before the first run. The bound covers rounding as well as the error of the integral.
bound <- 1e-12
draws <- 4000
false_alarm_rate <- 0.001
comparisons <- 2
prior_sd <- 2

# Prior attainment, tutoring, students who passed and all students, from docs/causal-modeling.md.
cells <- data.frame(prior = c(0, 0, 1, 1), tutoring = c(0, 1, 0, 1), passed = c(4, 32, 56, 16), total = c(20, 80, 80, 20))
design <- model.matrix(~ tutoring * prior, cells)

# The first four moments of the difference, from a grid of equal steps in the coefficients. Only the last cell depends on
# the interaction. Sum over that first, for each value of the other three coefficients added together.
nested <- function(step, limit) {
  n <- round(limit / step)
  index <- -n:n
  b <- step * index
  prior <- dnorm(b, 0, prior_sd)
  likelihood <- function(cell, eta) dbinom(cells$passed[cell], cells$total[cell], plogis(eta))
  eta <- outer(step * (-(3 * n):(3 * n)), b, "+")
  weight <- sweep(likelihood(4, eta), 2, prior, "*")
  inner <- vapply(0:4, function(power) rowSums(weight * plogis(eta)^power), numeric(nrow(eta)))
  # The rows are the coefficient of tutoring and the columns are that of prior attainment.
  places <- outer(index, index, "+")
  sums <- vapply(index, function(i) {
    b0 <- step * i
    weight <- dnorm(b0, 0, prior_sd) * likelihood(1, b0) *
      outer(prior * likelihood(2, b0 + b), prior * likelihood(3, b0 + b))
    # Twice the difference is this plus the probability in the last cell.
    rest <- outer(plogis(b0 + b), plogis(b0 + b), "-") - plogis(b0)
    last <- inner[as.vector(places) + i + 3 * n + 1, ]
    vapply(0:4, function(power) {
      terms <- vapply(0:power, function(j) sum(weight * rest^(power - j) * last[, j + 1]), 0)
      sum(choose(power, 0:power) * terms) / 2^power
    }, 0)
  }, numeric(5))
  totals <- rowSums(sums)
  totals[-1] / totals[1]
}

# The same moments with none of the code above. The grid has four coordinates that are about standard normal and
# independent, from the mode and the curvature there. It evaluates the whole model at every point.
direct <- function(step, limit) {
  log_density <- function(beta, eta) {
    drop(plogis(eta, log.p = TRUE) %*% cells$passed + plogis(-eta, log.p = TRUE) %*% (cells$total - cells$passed)) -
      rowSums(beta^2) / (2 * prior_sd^2)
  }
  # Newton steps to the mode.
  mode <- numeric(4)
  for (i in 1:50) {
    p <- plogis(drop(design %*% mode))
    curvature <- crossprod(design, design * cells$total * p * (1 - p)) + diag(4) / prior_sd^2
    change <- drop(solve(curvature, crossprod(design, cells$passed - cells$total * p) - mode / prior_sd^2))
    mode <- mode + change
  }
  stopifnot(max(abs(change)) < 1e-12)
  scale <- solve(chol(curvature))
  peak <- log_density(t(mode), t(design %*% mode))

  z <- step * seq(-round(limit / step), round(limit / step))
  others <- as.matrix(expand.grid(z, z, z))
  sums <- vapply(z, function(first) {
    beta <- sweep(cbind(first, others) %*% t(scale), 2, mode, "+")
    eta <- beta %*% t(design)
    weight <- exp(log_density(beta, eta) - peak)
    p <- plogis(eta)
    difference <- (p[, 2] - p[, 1] + p[, 4] - p[, 3]) / 2
    vapply(0:4, function(power) sum(weight * difference^power), 0)
  }, numeric(5))
  totals <- rowSums(sums)
  totals[-1] / totals[1]
}

# The values come from the finer rule. A tenth of the bound leaves room for an error that the rules have in common.
moments <- nested(1 / 8, 14)
shifts <- rbind(coarser = nested(1 / 6, 12) - moments, direct = direct(1 / 2, 12) - moments)
colnames(shifts) <- paste("moment", 1:4)
print(shifts)
stopifnot(abs(shifts) <= bound / 10)

# The bound must be at most a tenth of the Monte Carlo standard error of independent draws.
deviation <- sqrt(c(moments[2] - moments[1]^2, moments[4] - moments[2]^2))
stopifnot(bound <= deviation / sqrt(draws) / 10)

# Give each comparison an equal share of the false alarm rate, in two tails.
multiple <- qnorm(false_alarm_rate / comparisons / 2, lower.tail = FALSE)

# The one run that docs/causal-modeling.md quotes had this mean and this effective sample size.
quoted <- (0.1272 - moments[1]) / (deviation[1] / sqrt(1967))
cat(sprintf("The quoted mean is %.2f standard errors from the reference. The limit is %.2f.\n", quoted, multiple))
stopifnot(abs(quoted) <= multiple)

cases <- list(list(
  name = "tutoring",
  source = "Synthetic counts from docs/causal-modeling.md",
  data = as.list(cells),
  coefficients = colnames(design),
  prior = list(distribution = "normal", mean = 0, standardDeviation = prior_sd),
  difference = list(mean = moments[1], meanBound = bound, standardDeviation = deviation[1]),
  differenceSquared = list(mean = moments[2], meanBound = bound, standardDeviation = deviation[2]),
  comparison = list(falseAlarmRate = false_alarm_rate, comparisons = comparisons, multiple = multiple)
))
save_or_check("tutoring.json", cases, character(), tolerance = function(path) {
  if (grepl("[.](difference|differenceSquared)[.](mean|standardDeviation)$|[.]multiple$", path)) bound else 0
})
