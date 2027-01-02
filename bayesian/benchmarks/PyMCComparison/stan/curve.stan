// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

data {
  int<lower=1> n;
  array[n] real x;
  vector[n] y;
}
parameters {
  real<lower=0> length;
  real<lower=0> amplitude;
  real<lower=0> noise;
}
model {
  matrix[n, n] covariance = add_diag(gp_exp_quad_cov(x, amplitude, length), square(noise));
  length ~ gamma(3, 2);
  amplitude ~ normal(0, 2);
  noise ~ std_normal();
  y ~ multi_normal_cholesky(rep_vector(0, n), cholesky_decompose(covariance));
}
