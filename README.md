> **Archived & Moved**: Development of **VikingNutrition** has moved to the [DigitalVikings-Valheim](https://github.com/DigitalVikings/DigitalVikings-Valheim/tree/main/mods/VikingNutrition) monorepo. This repository is archived for historical reference.

# VikingNutrition

**VikingNutrition** deepens Valheim's food system natively on **VikingLib**—preserving the iconic 3-slot meal bar while rewarding varied kitchens, thoughtful meal loadouts, and long-term culinary mastery.

## Core Systems

1. **Active Meals (3 Slots, No Stacking)**
   - Progressively trims raw vanilla HP/Stamina/Eitr bases across biomes (`-15%` in Meadows down to `-40%` in Deep North) so total character power stays tightly balanced and older dishes remain tactically viable.
   - Prepared dishes grant at most **one signature stat** (melee/ranged/magic damage, attack speed, run/swim speed, physical/elemental/poison resistance, boss damage, regen, tool/sprint efficiency, armor) that fades smoothly alongside the meal.
   - Jerky retains closer-to-vanilla short-term stats as a quick expedition ration with minimal long-term nourishment.

2. **Long-Horizon Food Echoes**
   - Once you digest a food past Valheim's 50% "can eat again" threshold, it locks in a unique slowly decaying echo (`10%` of the meal's active stats, lasting `8x` its burn time by default).
   - Echo decay scales directly with Valheim's food digestion rate (`FoodDurationMultiplier`), integrating automatically with Frey's Ward (`VikingWards`), Rested Rites, and Cooking skills (`VikingSkills`).
   - Persists through death and never clutters your ledger with trivial raw snacks.

3. **Spice of Life Achievements**
   - Earn permanent bonuses across a broad stat spread by completing count-gated Biome Tables, Cross-Biome Culinary Sets, Lifetime Milestones, and Iconic Dish feats.
   - Browse your live Nourishment Ledger and Culinary Achievements inside the unified **VikingHub** menu (opened from the Skills button).

## Save Safety & Mod Compatibility
- **100% Save-Safe**: Adds zero custom prefabs and stores character nutrition data safely in `Player.m_customData`.
- **Modded Foods**: Auto-classifies third-party food packs and supports fine-grained overrides via `VikingNutrition_Overrides.json` in `BepInEx/config/`.
