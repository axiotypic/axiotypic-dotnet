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

# Reproduce the small-sample comparisons with lmerTest 3.2.1.
library(lmerTest)

# The .NET scaling tests express the slope estimates and group covariance in these units.
correlated_ml <- lmer(y ~ x + offset(shift) + (1 + x | school), REML = FALSE, control = linear)
report(correlated_ml)
print(coef(summary(correlated_ml)))

inference <- function(fit) {
  print(contest1D(fit, c(1, 0.7), rhs = 3, confint = TRUE))
  print(contestMD(fit, diag(2), rhs = c(3, 0.3)))
  print(coef(summary(fit)))
}

keep <- i %% 7 != 0 & (x != 2 | g %% 3 != 0)
inference(lmer(y ~ x + offset(shift) + (1 + x | school), subset = keep, control = linear))
inference(lmer(y ~ x + offset(shift) + (1 + x || school), subset = keep, REML = FALSE, control = linear))

# Kenward-Roger covariance and scaled tests with pbkrtest 0.5.5.
library(pbkrtest)
kenward <- function(fit) {
  print(as.matrix(vcovAdj(fit)))
  print(contest1D(fit, c(1, 0.7), rhs = 3, ddf = "Kenward-Roger", confint = TRUE))
  print(KRmodcomp(fit, diag(2), betaH = c(3, 0.3))$stats)
}

kenward(lmer(y ~ x + offset(shift) + (1 + x | school), subset = keep, control = linear))
kenward(lmer(y ~ x + offset(shift) + (1 + x || school), subset = keep, control = linear))

# A partial joint test in a model with crossed grouping factors.
reader <- factor((3 * g + i + i %/% 4) %% 5)
z <- sin(i * 0.83)
score <- y + 0.6 * z + c(-1, 0.5, -0.2, 1.3, -0.6)[reader]
crossed <- lmer(score ~ x + z + offset(shift) + (1 + x | school) + (1 | reader), control = linear)
print(as.matrix(vcovAdj(crossed)))
print(KRmodcomp(crossed, rbind(c(1, 0.5, 0), c(0, -1, 1)), betaH = c(3, 0.3, 0.6))$stats)
print(KRmodcomp(crossed, diag(3), betaH = c(3, 0.3, 0.6))$stats)
