-- Licensed to Indelvi under one or more agreements.
-- Indelvi licenses this file to you under the MIT license.

module

public import Mathlib.Data.Nat.Count
public import Mathlib.Order.Interval.Finset.Nat
public import Mathlib.Tactic

/-!
# Every result of a bounded random integer comes from equally many words

This models `NextUInt32(maxExclusive)` in `numerics/src/Axiotypic.Numerics/RandomSourceExtensions.cs`, which uses
Lemire's multiply-and-reject method. `accepts` and `result` copy its arithmetic on 32-bit and 64-bit integers, which
wraps around on overflow. In both, `s` stands for `maxExclusive` and `x` for one random word.

The theorems count words. They say nothing about the quality of the generator that supplies the words.
-/

@[expose] public section

namespace Axiotypic.BoundedRandom

/-- Of the words below `N`, those that the method accepts and turns into `r`. -/
def hits (N s r : ℕ) : Finset ℕ :=
  (Finset.range N).filter fun x => (N - s) % s ≤ x * s % N ∧ x * s / N = r

/-- Every result `r` below `s` comes from exactly `N / s` accepted words, for any number of words `N`. -/
theorem card_hits {N s r : ℕ} (hs : 0 < s) (hN : s ≤ N) (hr : r < s) :
    (hits N s r).card = N / s := by
  have hN0 : 0 < N := by omega
  have ht : (N - s) % s = N % s := by
    conv_rhs => rw [← Nat.sub_add_cancel hN, Nat.add_mod_right]
  -- The accepted words are those whose product with s lies in [A, (r + 1) N), and the length of that is s (N / s).
  set A := r * N + N % s with hA
  have hdiv := Nat.div_add_mod N s
  have hlength : A + s * (N / s) = (r + 1) * N := by
    rw [hA, add_mul]
    omega
  have hinterval : hits N s r = Finset.Ico ((A + s - 1) / s) ((A + s - 1) / s + N / s) := by
    ext x
    simp only [hits, Finset.mem_filter, Finset.mem_range, Finset.mem_Ico, ht]
    have hdm := Nat.div_add_mod (x * s) N
    have hlower : (A + s - 1) / s ≤ x ↔ A ≤ x * s := by
      rw [← Nat.lt_succ_iff, Nat.div_lt_iff_lt_mul hs, Nat.succ_mul]
      omega
    have hupper : x < (A + s - 1) / s + N / s ↔ x * s < (r + 1) * N := by
      rw [← Nat.add_mul_div_left _ _ hs, ← Nat.succ_le_iff, Nat.le_div_iff_mul_le hs, Nat.succ_mul]
      omega
    rw [hlower, hupper]
    constructor
    · rintro ⟨-, hlo, hq⟩
      rw [hq] at hdm
      have : x * s % N < N := Nat.mod_lt _ hN0
      constructor <;> nlinarith
    · rintro ⟨ha, hb⟩
      have hq : x * s / N = r := by
        apply Nat.div_eq_of_lt_le <;> nlinarith [Nat.zero_le (N % s)]
      rw [hq] at hdm
      refine ⟨?_, by nlinarith, hq⟩
      by_contra hx
      have : (r + 1) * N ≤ s * N := Nat.mul_le_mul_right _ hr
      have : N * s ≤ x * s := Nat.mul_le_mul_right _ (by omega)
      nlinarith
  rw [hinterval]
  simp

/-- Whether the code keeps the word `x`. Otherwise, it draws another. -/
def accepts (s x : UInt32) : Bool :=
  let product := x.toUInt64 * s.toUInt64
  !(product.toUInt32 < s) || !(product.toUInt32 < (0 - s) % s)

/-- What the code returns for a word that it keeps. -/
def result (s x : UInt32) : UInt32 := ((x.toUInt64 * s.toUInt64) >>> 32).toUInt32

/-- The test on machine integers is the test in `hits`. -/
theorem accepts_iff (s x : UInt32) (hs : 0 < s) :
    accepts s x = true ↔ (2^32 - s.toNat) % s.toNat ≤ x.toNat * s.toNat % 2^32 := by
  have h0 : 0 < s.toNat := by simpa [UInt32.lt_iff_toNat_lt] using hs
  have hx := x.toNat_lt
  have hs' := s.toNat_lt
  have hp : x.toNat * s.toNat < 2^64 := by nlinarith
  have hneg : (0 - s).toNat = 2^32 - s.toNat := by
    rw [UInt32.toNat_sub]
    simp
    omega
  have hm := Nat.mod_lt (2^32 - s.toNat) h0
  simp only [accepts, Bool.or_eq_true, Bool.not_eq_true', decide_eq_false_iff_not,
    UInt32.lt_iff_toNat_lt, UInt64.toNat_toUInt32, UInt64.toNat_mul, UInt32.toNat_toUInt64,
    UInt32.toNat_mod, hneg, Nat.mod_eq_of_lt hp]
  omega

/-- The result on machine integers is the result in `hits`. -/
theorem result_toNat (s x : UInt32) : (result s x).toNat = x.toNat * s.toNat / 2^32 := by
  have hx := x.toNat_lt
  have hs' := s.toNat_lt
  have hp : x.toNat * s.toNat < 2^64 := by nlinarith
  have hq : x.toNat * s.toNat / 2^32 < 2^32 := by
    apply Nat.div_lt_of_lt_mul
    nlinarith
  have hm : (x.toUInt64 * s.toUInt64).toNat = x.toNat * s.toNat := by
    rw [UInt64.toNat_mul, UInt32.toNat_toUInt64, UInt32.toNat_toUInt64, Nat.mod_eq_of_lt hp]
  have hr : ((x.toUInt64 * s.toUInt64) >>> 32).toNat = x.toNat * s.toNat / 2^32 := by
    rw [UInt64.toNat_shiftRight, hm, show (32 : UInt64).toNat % 64 = 32 from rfl,
      Nat.shiftRight_eq_div_pow]
  unfold result
  rw [UInt64.toNat_toUInt32, hr, Nat.mod_eq_of_lt hq]

/-- For each result `r` below `s`, the code keeps exactly `2^32 / s` of the `2^32` words and returns `r`. -/
theorem uniform (s r : UInt32) (hr : r < s) :
    Nat.card {x : UInt32 // accepts s x = true ∧ result s x = r} = 2^32 / s.toNat := by
  have hs : 0 < s := by
    rw [UInt32.lt_iff_toNat_lt] at *
    simp
    omega
  have h0 : 0 < s.toNat := by simpa [UInt32.lt_iff_toNat_lt] using hs
  rw [← card_hits h0 s.toNat_lt.le (UInt32.lt_iff_toNat_lt.mp hr), ← Nat.card_eq_finsetCard]
  refine Nat.card_congr ⟨fun x => ⟨x.1.toNat, ?_⟩, fun n => ⟨UInt32.ofNat n.1, ?_⟩, ?_, ?_⟩
  · have := x.2
    simp only [hits, Finset.mem_filter, Finset.mem_range]
    exact ⟨x.1.toNat_lt, (accepts_iff s x.1 hs).1 this.1, by rw [← result_toNat, this.2]⟩
  · have := n.2
    simp only [hits, Finset.mem_filter, Finset.mem_range] at this
    have e : (UInt32.ofNat n.1).toNat = n.1 := UInt32.toNat_ofNat_of_lt' this.1
    exact ⟨(accepts_iff s _ hs).2 (by rw [e]; exact this.2.1),
      UInt32.toNat_inj.mp (by rw [result_toNat, e]; exact this.2.2)⟩
  · intro x
    simp
  · intro n
    have := n.2
    simp only [hits, Finset.mem_filter, Finset.mem_range] at this
    exact Subtype.ext (UInt32.toNat_ofNat_of_lt' this.1)

/-- info: 'Axiotypic.BoundedRandom.card_hits' depends on axioms: [propext, Classical.choice, Quot.sound] -/
#guard_msgs in
#print axioms card_hits

/-- info: 'Axiotypic.BoundedRandom.uniform' depends on axioms: [propext, Classical.choice, Quot.sound] -/
#guard_msgs in
#print axioms uniform

end Axiotypic.BoundedRandom
