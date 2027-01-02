// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

data {
  int<lower=1> n;
  int<lower=1> pupils;
  int<lower=1> items;
  array[n] int<lower=1, upper=pupils> pupil;
  array[n] int<lower=1, upper=items> item;
  array[n] int<lower=0, upper=1> y;
}
parameters {
  real mean;
  real<lower=0> ability_sd;
  real<lower=0> difficulty_sd;
  vector[pupils] ability;
  vector[items] difficulty;
}
model {
  vector[pupils] a = ability_sd * ability;
  vector[items] d = difficulty_sd * difficulty;
  mean ~ std_normal();
  ability_sd ~ std_normal();
  difficulty_sd ~ std_normal();
  ability ~ std_normal();
  difficulty ~ std_normal();
  y ~ bernoulli_logit(mean + a[pupil] - d[item]);
}
