# Write robust_errors.json from R's sandwich package. README.md says how to run this. With --check, compare the file with
# new results instead, and write nothing.
source("../../Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()

# glm takes its weights from before the last step, so each count model is fitted again from its final coefficients.
precise <- glm.control(epsilon = 1e-13)

# The tests of each coefficient. Without degrees of freedom, the reference is a normal distribution.
tests <- function(fit, covariance, degrees = Inf) {
  errors <- sqrt(diag(covariance))
  list(
    covariance = covariance,
    standardErrors = errors,
    pValues = 2 * pt(-abs(coef(fit) / errors), degrees),
    # The number of standard errors on each side of a 95% confidence interval.
    quantile = qt(0.975, degrees)
  )
}

# The joint test that the named coefficients are zero.
joint <- function(fit, covariance, names, degrees = Inf) {
  effects <- coef(fit)[names]
  sum_of_squares <- drop(crossprod(effects, solve(covariance[names, names], effects)))
  if (is.finite(degrees)) {
    statistic <- sum_of_squares / length(names)
    p <- pf(statistic, length(names), degrees, lower.tail = FALSE)
  } else {
    statistic <- sum_of_squares
    p <- pchisq(statistic, length(names), lower.tail = FALSE)
  }
  list(statistic = statistic, pValue = p)
}

# Every kind of error for one fit. The groups use the defaults of vcovCL, which are HC1 for lm and HC0 for glm.
robust <- function(name, fit, data, group, names) {
  gaussian <- !inherits(fit, "glm")
  degrees <- if (gaussian) df.residual(fit) else Inf
  result <- list(name = name, data = data, coefficients = coef(fit), leverage = hatvalues(fit))
  for (type in c("HC0", "HC1", "HC2", "HC3")) {
    covariance <- sandwich::vcovHC(fit, type = type)
    result[[type]] <- c(tests(fit, covariance, degrees), list(joint = joint(fit, covariance, names, degrees)))
  }
  covariance <- sandwich::vcovCL(fit, cluster = group)
  groups <- length(unique(group)) - 1
  result$groups <- c(tests(fit, covariance, groups), list(joint = joint(fit, covariance, names, groups)))
  result
}

x <- c(-3, -1, 0, 2, 5, 1, -2, 4, 3, -4, 0, 6, 2, -1, 1, 3, -5, 2, 4, -2)
z <- c(1, 0, 2, 1, 3, 0, 1, 2, 2, 0, 3, 1, 0, 2, 1, 3, 2, 0, 1, 3)
group <- c(1, 1, 1, 2, 2, 2, 2, 2, 3, 3, 4, 4, 4, 4, 5, 5, 5, 6, 6, 6)

gaussian_case <- function() {
  y <- c(-2, 1, 3, 6, 14, 2, -4, 9, 11, -9, 4, 17, 3, 1, 5, 10, -6, 7, 8, 1)
  robust("gaussian", lm(y ~ x + z), list(x = x, z = z, group = group, y = y), group, c("x", "z"))
}

# With no intercept, the residuals do not add up to zero.
origin_case <- function() {
  y <- c(-2, 1, 3, 6, 14, 2, -4, 9, 11, -9, 4, 17, 3, 1, 5, 10, -6, 7, 8, 1)
  off <- c(1, 0, 2, -1, 0, 1, 3, 0, -2, 1, 0, 2, 1, -1, 0, 1, 2, 0, -1, 1)
  data <- list(x = x, z = z, group = group, y = y, offset = off)
  robust("gaussianNoInterceptOffset", lm(y ~ 0 + x + z + offset(off)), data, group, c("x", "z"))
}

binomial_case <- function() {
  hits <- c(2, 3, 4, 3, 9, 5, 1, 7, 6, 2, 5, 9, 4, 3, 6, 8, 1, 4, 8, 5)
  trials <- c(10, 9, 8, 10, 11, 10, 7, 9, 8, 12, 10, 10, 9, 8, 10, 11, 9, 7, 10, 12)
  fit <- glm(cbind(hits, trials - hits) ~ x + z, family = binomial(), control = precise)
  fit <- update(fit, start = coef(fit))
  robust("binomial", fit, list(x = x, z = z, group = group, y = hits, trials = trials), group, c("x", "z"))
}

poisson_case <- function() {
  events <- c(0, 2, 4, 3, 9, 1, 2, 7, 10, 0, 3, 14, 1, 4, 2, 8, 1, 3, 5, 2)
  exposure <- c(1, 2, 1, 1, 1, 2, 2, 1, 2, 1, 1, 2, 1, 2, 1, 1, 2, 1, 1, 2)
  fit <- glm(events ~ x + z + offset(log(exposure)), family = poisson(), control = precise)
  fit <- update(fit, start = coef(fit))
  robust("poisson", fit, list(x = x, z = z, group = group, y = events, exposure = exposure), group, c("x", "z"))
}

# Rounding differs between processors. The tolerance in the .NET tests is at least ten times larger.
save_or_check("robust_errors.json", list(gaussian_case(), origin_case(), binomial_case(), poisson_case()),
              packages = "sandwich", tolerance = function(path) 5e-12)
