# Reproduce the synthetic checks in MixedModelTests.cs with lme4.
# Generated with R 4.6.2 and lme4 2.1.0. The .NET tests use the resulting constants.
library(lme4)

i <- 1:96
g <- rep(1:16, each = 6)
school <- factor(g)
x <- rep(c(-2, -1, 0, 0, 1, 2), 16)
shift <- 0.15 * cos(i * 1.1)
effect <- 0.9 * sin(g * 1.7) + x * (0.2 * sin(g * 1.7) + 0.35 * cos(g * 0.9))
noise <- 0.4 * sin(i * 2.3) + 0.2 * cos(i * 0.7)
eta <- 0.4 * x + effect + noise + shift
y <- 3 + eta
hits <- round(20 * plogis(eta - 0.3))
events <- round(exp(eta + 1.2))

report <- function(fit) {
  print(c(fixef(fit), sigma(fit)^2, as.numeric(logLik(fit))))
  print(as.data.frame(VarCorr(fit))$vcov)
  print(ranef(fit)$school[1, ])
  print(fitted(fit)[1:2])
  print(as.matrix(vcov(fit, use.hessian = FALSE)))
}

options(digits = 13)
linear <- lmerControl(optimizer = "bobyqa", optCtrl = list(rhoend = 1e-10))
counts <- glmerControl(optimizer = "bobyqa", tolPwrss = 1e-10, calc.derivs = FALSE)
report(lmer(y ~ x + offset(shift) + (1 + x | school), control = linear))
report(lmer(y ~ x + offset(shift) + (1 + x || school), REML = FALSE, control = linear))
report(glmer(cbind(hits, 20 - hits) ~ x + offset(shift) + (1 + x | school),
             family = binomial(), nAGQ = 1, control = counts))
report(glmer(events ~ x + offset(shift) + (1 + x | school),
             family = poisson(), nAGQ = 1, control = counts))
