# VikingNutrition Roadmap

Planned future passes and balance work for **VikingNutrition** (by DigitalVikings).

## Planned: Meads & Potions Rebalance Pass
Bring brewed meads and potions under VikingNutrition's holistic nutrition & sustain balance umbrella (keeping vanilla-equivalent mechanics in `VikingLib` and applying opt-in balance tuning here):

- **Poison Resistance Mead (`MeadPoisonResist`):** Re-evaluate vanilla `0.25x` Poison damage taken (currently very strong / near-immunity).
- **Lingering Regeneration Meads (`MeadHealthLingering`, `MeadStaminaLingering`, `MeadEitrLingering`):** Rebalance `+25%` 5m regen bonuses alongside cooked food regeneration and Long-Horizon Echoes.
- **Tasty Mead (`MeadTasty`):** Rebalance `+100%` Stamina Regen / `0.5x` Health Regen (`10s`) trade-off.
- **Berserkir Mead (`MeadBzerker`):** Rebalance `-80%` Attack/Block/Dodge stamina cost vs. `1.5x` Physical damage taken (`20s`) in VikingLib's asymptotic efficiency model.
- **General Mead Tuning:** Review durations, cooldowns, and stacking synergy with food signature stats and `VikingClimate` (which can independently add thermal insulation to `FrostResist`).
