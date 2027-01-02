// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

data {
  int<lower=1> n;
  int<lower=1> counties;
  array[n] int<lower=1, upper=counties> county;
  vector[n] floor;
  vector[n] y;
}
parameters {
  real intercept;
  real slope;
  real<lower=0> intercept_sd;
  real<lower=0> slope_sd;
  vector[counties] u;
  vector[counties] v;
  real<lower=0> noise;
}
model {
  vector[counties] level = intercept + intercept_sd * u;
  vector[counties] effect = slope + slope_sd * v;
  intercept ~ normal(0, 2);
  slope ~ normal(0, 2);
  intercept_sd ~ std_normal();
  slope_sd ~ std_normal();
  u ~ std_normal();
  v ~ std_normal();
  noise ~ std_normal();
  y ~ normal(level[county] + effect[county] .* floor, noise);
}
