// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

data {
  int<lower=1> n;
  int<lower=1> k;
  int<lower=1> clinics;
  array[n] int<lower=1, upper=clinics> clinic;
  matrix[n, k] x;
  array[n] int<lower=0> y;
}
parameters {
  real intercept;
  vector[k] beta;
  real<lower=0> clinic_sd;
  vector[clinics] u;
  real<lower=0> precision;
}
model {
  vector[clinics] level = intercept + clinic_sd * u;
  intercept ~ normal(0, 2);
  beta ~ std_normal();
  clinic_sd ~ std_normal();
  u ~ std_normal();
  precision ~ lognormal(1, 1);
  y ~ neg_binomial_2_log_glm(x, level[clinic], beta, precision);
}
