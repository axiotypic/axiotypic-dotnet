# Write growth_rate.json from R's glm. README.md says how to run this and describes the file. With --check, compare the
# file with new results instead, and write nothing.
source("reference_file.R")
use_locked_packages()

# A Poisson regression with only an intercept and an estimated dispersion. With the log link, time is an offset and the
# rate is the exponential of the intercept. With the identity link, the rate is the coefficient of time. Both links have
# the same maximum, so stop if they disagree.
fit_rate <- function(gains, times) {
  control <- glm.control(epsilon = 1e-14)
  log_fit <- glm(gains ~ 1 + offset(log(times)), family = quasipoisson, control = control)
  # glm takes its weights from before its last step, which changes the dispersion a little. Start again at the solution.
  log_fit <- glm(gains ~ 1 + offset(log(times)), family = quasipoisson, control = control, start = coef(log_fit))
  identity_fit <- glm(gains ~ 0 + times, family = quasipoisson(link = "identity"), control = control)
  log_summary <- summary(log_fit)
  identity_summary <- summary(identity_fit)
  rate <- exp(unname(coef(log_fit)))
  result <- c(rate = rate, standardError = rate * log_summary$coefficients[1, 2], dispersion = log_summary$dispersion)
  other <- c(identity_summary$coefficients[1, 1:2], identity_summary$dispersion)
  stopifnot(abs(result - other) <= 1e-12 * result)
  c(as.list(result), degreesOfFreedom = log_fit$df.residual)
}

# glm supplies the estimates. The script then applies the two rules that glm does not have: the dispersion is at least
# 1, and the lower limit is at least 0.
rate_case <- function(name, gains, times, level = 0.95) {
  fit <- fit_rate(gains, times)
  held <- max(1, fit$dispersion)
  error <- fit$standardError * sqrt(held / fit$dispersion)
  distance <- qt((1 + level) / 2, fit$degreesOfFreedom) * error
  list(name = name, gains = I(gains), times = I(times), level = level, glmDispersion = fit$dispersion, rate = fit$rate,
       standardError = error, dispersion = held, degreesOfFreedom = fit$degreesOfFreedom,
       lower = max(0, fit$rate - distance), upper = fit$rate + distance)
}

rejected_case <- function(name, gains, times, reason) {
  list(name = name, gains = I(gains), times = I(times), rejected = reason)
}

# The gains and times are made up. The times are in months, or in days for one case.
cases <- list(
  rate_case("steady", c(4, 11, 2, 13, 8, 5, 9, 3), c(1, 1.5, 0.5, 2, 1, 1.5, 1, 1)),
  rate_case("uneven", c(2, 19, 1, 24, 3, 6, 0, 15), c(1, 1.5, 0.5, 2, 1, 1.5, 0.75, 1.25)),
  rate_case("days", c(12, 31, 9, 22, 40), c(28, 45, 30, 31, 61)),
  rate_case("level", c(12, 31, 9, 22, 40), c(28, 45, 30, 31, 61), level = 0.8),
  rate_case("twoGains", c(3, 9), c(1, 1.5)),
  # These gains are steadier than chance, so the dispersion from glm is below 1.
  rate_case("steadierThanChance", c(6, 9, 3, 12, 6), c(1, 1.5, 0.5, 2, 1.1)),
  rate_case("lowerLimitBelowZero", c(0, 9, 0, 1), c(1, 1, 0.5, 2)),
  # glm cannot fit these. The rate is zero, and what is not in the file is undefined.
  list(name = "everyGainIsZero", gains = I(c(0, 0, 0)), times = I(c(1, 0.5, 2)), level = 0.95, rate = 0,
       degreesOfFreedom = 2),
  rejected_case("oneGain", 5, 1, "There are fewer than two gains."),
  rejected_case("differentLengths", c(5, 6, 7), c(1, 1), "A gain has no time."),
  rejected_case("negativeGain", c(5, -1, 7), c(1, 1, 1), "A gain is negative."),
  rejected_case("timeOfZero", c(5, 6, 7), c(1, 0, 1), "A time is not positive."),
  rejected_case("negativeTime", c(5, 6, 7), c(1, -1, 1), "A time is not positive."))

# Rounding differs between processors. Every tolerance in the .NET tests is at least ten times larger.
save_or_check("growth_rate.json", cases, packages = character(), tolerance = function(path) 5e-13)
