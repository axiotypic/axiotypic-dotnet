-- Licensed to Indelvi under one or more agreements.
-- Indelvi licenses this file to you under the MIT license.

module

public import Mathlib.MeasureTheory.Constructions.Pi
public import Mathlib.MeasureTheory.Group.Prod
public import Mathlib.MeasureTheory.Measure.Lebesgue.Basic

/-!
# Leapfrog steps are reversible and preserve volume

This models `LeapfrogIntegrator.TryStep` in
`bayesian/src/Axiotypic.Statistics.Bayesian/Sampling/LeapfrogIntegrator.cs`, with exact real numbers in place of `double`.
The function `g` stands for the gradient of the log density. Neither theorem assumes that it is the right gradient.

The model leaves out rounding, and the steps that the code rejects because a value is not finite.
-/

@[expose] public section

open MeasureTheory

namespace Axiotypic.Leapfrog

variable {ι : Type*}

/-- One real number for each coordinate. -/
abbrev Vec (ι : Type*) := ι → ℝ

/-- The momentum update `p + (h / 2) g(q)`. A state is a position `q` and a momentum `p`. -/
noncomputable def kick (g : Vec ι → Vec ι) (h : ℝ) (s : Vec ι × Vec ι) : Vec ι × Vec ι :=
  (s.1, s.2 + (h / 2) • g s.1)

/-- The position update `q + h W p`, where `w` is the diagonal of the inverse mass matrix `W`. -/
noncomputable def drift (w : Vec ι) (h : ℝ) (s : Vec ι × Vec ι) : Vec ι × Vec ι :=
  (s.1 + h • (w * s.2), s.2)

/-- One step of size `h`: half of the momentum update, the position update, then the other half at the new position. -/
noncomputable def step (g : Vec ι → Vec ι) (w : Vec ι) (h : ℝ) (s : Vec ι × Vec ι) : Vec ι × Vec ι :=
  kick g h (drift w h (kick g h s))

/-- The model takes the step that the C# test `OneStepUsesTwoHalfMomentumUpdatesAndOneNewTargetEvaluation` takes, with
the same numbers. The theorems below would also hold for some wrong steps, such as one that doubles both kicks. -/
example : step (fun q => -q) ![0.5, 2] 0.25 (![1, -2], ![0.5, 1]) =
    (![1.046875, -1.375], ![0.244140625, 1.421875]) := by
  ext i <;> fin_cases i <;> norm_num [step, kick, drift, Matrix.vecHead, Matrix.vecTail]

/-- A step of size `-h` undoes a step of size `h`, for any function `g`. -/
theorem step_neg_step (g : Vec ι → Vec ι) (w : Vec ι) (h : ℝ) (s : Vec ι × Vec ι) :
    step g w (-h) (step g w h s) = s := by
  have kick_neg : ∀ s : Vec ι × Vec ι, kick g (-h) (kick g h s) = s := by
    rintro ⟨q, p⟩
    ext i <;> simp [kick]
    ring
  have drift_neg : ∀ s : Vec ι × Vec ι, drift w (-h) (drift w h s) = s := by
    rintro ⟨q, p⟩
    ext i <;> simp [drift]
  simp only [step, kick_neg, drift_neg]

variable [Fintype ι]

/-- Adding a function of the first vector to the second preserves volume. -/
theorem measurePreserving_add_snd {f : Vec ι → Vec ι} (hf : Measurable f) :
    MeasurePreserving (fun s : Vec ι × Vec ι => (s.1, s.2 + f s.1)) volume volume := by
  refine (MeasurePreserving.id (volume : Measure (Vec ι))).skew_product
    (g := fun q p => p + f q) (by fun_prop) ?_
  exact Filter.Eventually.of_forall fun q => (measurePreserving_add_right volume (f q)).map_eq

/-- Adding a function of the second vector to the first preserves volume. -/
theorem measurePreserving_add_fst {f : Vec ι → Vec ι} (hf : Measurable f) :
    MeasurePreserving (fun s : Vec ι × Vec ι => (s.1 + f s.2, s.2)) volume volume :=
  (Measure.measurePreserving_swap.comp (measurePreserving_add_snd hf)).comp
    Measure.measurePreserving_swap

/-- A step preserves volume for any measurable function `g`. -/
theorem measurePreserving_step {g : Vec ι → Vec ι} (hg : Measurable g) (w : Vec ι) (h : ℝ) :
    MeasurePreserving (step g w h) volume volume := by
  have hkick : MeasurePreserving (kick g h) volume volume :=
    measurePreserving_add_snd (f := fun q => (h / 2) • g q) (by fun_prop)
  have hdrift : MeasurePreserving (drift w h) volume volume :=
    measurePreserving_add_fst (f := fun p => h • (w * p)) (by fun_prop)
  exact hkick.comp (hdrift.comp hkick)

/-- info: 'Axiotypic.Leapfrog.step_neg_step' depends on axioms: [propext, Classical.choice, Quot.sound] -/
#guard_msgs in
#print axioms step_neg_step

/-- info: 'Axiotypic.Leapfrog.measurePreserving_step' depends on axioms: [propext, Classical.choice, Quot.sound] -/
#guard_msgs in
#print axioms measurePreserving_step

end Axiotypic.Leapfrog
