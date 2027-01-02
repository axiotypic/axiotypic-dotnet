# Write linear_models.json from R's glm and lm. README.md says how to run this. With --check, compare the file with new
# results instead, and write nothing.
source("../../Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()

# glm takes the covariance, the leverage and the score test from the weights before its last step. Each case therefore
# fits its models again from their final coefficients. It makes the smaller model first, or update() would copy the
# start values of the larger model to it.
precise <- glm.control(epsilon = 1e-13)

estimates <- function(fit) {
  list(
    coefficients = coef(fit),
    covariance = vcov(fit),
    fittedValues = fitted(fit),
    deviance = deviance(fit),
    logLikelihood = as.numeric(logLik(fit))
  )
}

# The joint Wald test that the named coefficients are zero.
wald <- function(fit, names) {
  effects <- coef(fit)[names]
  statistic <- drop(crossprod(effects, solve(vcov(fit)[names, names, drop = FALSE], effects)))
  list(statistic = statistic, pValue = pchisq(statistic, length(names), lower.tail = FALSE))
}

# The likelihood ratio or score test of a smaller model.
compare <- function(small, large, test, column) {
  table <- anova(small, large, test = test)
  list(statistic = table[2, column], pValue = table[2, "Pr(>Chi)"])
}

# Confidence intervals for the means of new rows. The limits of the linear predictor are normal, and the inverse link turns
# them into means.
new_rows <- function(fit, rows, level) {
  link <- predict(fit, rows, type = "link", se.fit = TRUE)
  errors <- qnorm(1 - (1 - level) / 2)
  list(
    level = level,
    linearPredictor = link$fit,
    standardError = link$se.fit,
    mean = family(fit)$linkinv(link$fit),
    lower = family(fit)$linkinv(link$fit - errors * link$se.fit),
    upper = family(fit)$linkinv(link$fit + errors * link$se.fit)
  )
}

binomial_case <- function() {
  hits <- c(2, 3, 4, 3, 5, 7, 4, 6, 8)
  age <- rep(c(-2, 0, 2), 3)
  group <- gl(3, 3, labels = c("A", "B", "C"))
  large <- glm(cbind(hits, 10 - hits) ~ age * group, family = binomial(), control = precise)
  small <- update(large, . ~ . - age:group)
  large <- update(large, start = coef(large))
  small <- update(small, start = coef(small))
  c(
    list(name = "binomial"),
    estimates(large),
    list(
      responseResiduals = residuals(large, type = "response"),
      wald = wald(large, c("age:groupB", "age:groupC")),
      reducedDeviance = deviance(small),
      likelihoodRatio = compare(small, large, "LRT", "Deviance"),
      # The number of standard errors on each side of a 95% confidence interval.
      normalQuantile = qnorm(0.975),
      newRows = new_rows(large, data.frame(age = c(-3, 0.5, 4), group = factor(c("C", "A", "B"))), 0.9)
    )
  )
}

poisson_case <- function() {
  y <- c(0, 2, 4, 3, 1, 5, 7, 10)
  x <- rep(c(-1, 0, 1, 2), 2)
  g <- rep(c(0, 1), each = 4)
  time <- c(1, 2, 1, 1, 1, 2, 2, 1)
  large <- glm(y ~ x + g + offset(log(time)), family = poisson(), control = precise)
  small <- update(large, . ~ . - g)
  large <- update(large, start = coef(large))
  small <- update(small, start = coef(small))
  c(
    list(name = "poisson"),
    estimates(large),
    list(
      pearsonResiduals = residuals(large, type = "pearson"),
      devianceResiduals = residuals(large, type = "deviance"),
      leverage = hatvalues(large),
      wald = wald(large, "g"),
      reducedDeviance = deviance(small),
      likelihoodRatio = compare(small, large, "LRT", "Deviance"),
      score = compare(small, large, "Rao", "Rao"),
      newRows = new_rows(large, data.frame(x = c(-2, 0.5, 3), g = c(1, 0, 1), time = c(0.5, 1, 4)), 0.9)
    )
  )
}

# The F statistic for z after each reordering of the residuals of the smaller model, as Freedman and Lane describe.
# Rows 1 and 4, 2 and 5, and 3 and 6 form three blocks. A reordering swaps the rows of some of them.
freedman_lane_case <- function() {
  y <- c(3, 1, 4, 2, 7, 8)
  x <- 0:5
  z <- c(1, 0, 0, 0, 1, 1)
  off <- c(1, 0, 1, 0, 2, -1)
  small <- lm(y ~ x + offset(off))
  statistics <- vapply(0:7, function(number) {
    order <- 1:6
    for (block in 1:3) {
      # The first block changes first, which is the order in which the library lists the permutations.
      if (bitwAnd(number, 2^(block - 1)) > 0) {
        order[c(block, block + 3)] <- order[c(block + 3, block)]
      }
    }
    v <- fitted(small) + resid(small)[order]
    anova(lm(v ~ x + offset(off)), lm(v ~ x + z + offset(off)))[2, "F"]
  }, 0)
  list(name = "freedmanLane", statistics = statistics)
}

# Rounding differs between processors. Every tolerance in the .NET tests is at least ten times larger.
save_or_check("linear_models.json", list(binomial_case(), poisson_case(), freedman_lane_case()),
              packages = character(), tolerance = function(path) 5e-13)
