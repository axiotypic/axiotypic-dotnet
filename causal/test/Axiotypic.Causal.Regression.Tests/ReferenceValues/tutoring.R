# Write tutoring.json: the exact values of the tutoring example, and the same values from glm and from marginaleffects.
# README.md says how to run this.
source("../../../../numerics/test/Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()

# These limits were set before the first run. The standard error from marginaleffects uses numerical derivatives.
tolerance <- 1e-12
derivative_tolerance <- 1e-9

# Prior attainment, tutoring, students who passed and all students, from docs/causal-modeling.md.
cells <- data.frame(prior = c(0, 0, 1, 1), tutoring = c(0, 1, 0, 1), passed = c(4, 32, 56, 16), total = c(20, 80, 80, 20))

# Every whole number here is far below 2^53, so the arithmetic on them is exact.
fraction <- function(numerator, denominator) {
  divisor <- numerator
  rest <- denominator
  while (rest != 0) {
    next_rest <- divisor %% rest
    divisor <- rest
    rest <- next_rest
  }
  list(numerator = numerator / divisor, denominator = denominator / divisor)
}

# Each prior attainment group has half of the students, so its weight is 1/2. The number 80 is a multiple of each total,
# which makes it a common denominator of the proportions. In the same way, 80^3 is one of p (1 - p) / n.
stopifnot(tapply(cells$total, cells$prior, sum) == 100, 80 %% cells$total == 0)
passed <- cells$passed * 80 / cells$total
without <- sum(passed[cells$tutoring == 0])
with <- sum(passed[cells$tutoring == 1])
exact <- list(
  withoutTutoring = fraction(without, 160),
  withTutoring = fraction(with, 160),
  difference = fraction(with - without, 160),
  variance = fraction(sum(cells$passed * (cells$total - cells$passed) * (80 / cells$total)^3), 4 * 80^3)
)
# The fractions that the plan gives.
stopifnot(identical(unlist(exact, use.names = FALSE), c(9, 20, 3, 5, 3, 20, 173, 32000)))

# One row for each student. The covariance from glm uses weights from before its last step, so a second fit starts at the
# first solution.
students <- cells[rep(seq_len(nrow(cells)), cells$total), c("prior", "tutoring")]
students$passed <- unlist(Map(function(passed, total) rep(1:0, c(passed, total - passed)), cells$passed, cells$total))
fit_model <- function(start = NULL) {
  glm(passed ~ tutoring * prior, family = binomial(), data = students, start = start,
      control = glm.control(epsilon = 1e-13))
}
fit <- fit_model(coef(fit_model()))
stopifnot(fit$converged)

# Predict every student with tutoring set to one level, and average. The gradient of the average gives the variance.
standardize <- function(level) {
  design <- model.matrix(~ tutoring * prior, transform(students, tutoring = level))
  p <- plogis(drop(design %*% coef(fit)))
  list(mean = mean(p), gradient = colMeans(p * (1 - p) * design))
}
untreated <- standardize(0)
treated <- standardize(1)
gradient <- treated$gradient - untreated$gradient
variance <- drop(gradient %*% vcov(fit) %*% gradient)
by_hand <- list(withoutTutoring = untreated$mean, withTutoring = treated$mean,
                difference = treated$mean - untreated$mean, standardError = sqrt(variance))

# The package predicts and averages over the same 200 students.
options(marginaleffects_numDeriv = list(method = "Richardson"))
means <- marginaleffects::avg_predictions(fit, variables = list(tutoring = 0:1))
comparison <- marginaleffects::avg_comparisons(fit, variables = list(tutoring = 0:1))
stopifnot(means$tutoring == 0:1, nrow(comparison) == 1)
package <- list(withoutTutoring = means$estimate[1], withTutoring = means$estimate[2],
                difference = comparison$estimate, standardError = comparison$std.error)

value <- function(fraction) fraction$numerator / fraction$denominator
expected <- c(value(exact$withoutTutoring), value(exact$withTutoring), value(exact$difference),
              sqrt(value(exact$variance)))
glm_error <- abs(unlist(by_hand) - expected)
package_error <- abs(unlist(package) - expected)
print(rbind(glm = glm_error, marginaleffects = package_error))
stopifnot(glm_error <= tolerance, package_error <= c(rep(tolerance, 3), derivative_tolerance))

cases <- list(list(name = "tutoring", source = "Synthetic counts from docs/causal-modeling.md", data = as.list(cells),
                   exact = exact, glm = by_hand, marginaleffects = package))
save_or_check("tutoring.json", cases, "marginaleffects", tolerance = function(path) {
  if (grepl("[.]marginaleffects[.]standardError$", path)) {
    derivative_tolerance
  } else if (grepl("[.](glm|marginaleffects)[.]", path)) {
    tolerance
  } else {
    0
  }
})
