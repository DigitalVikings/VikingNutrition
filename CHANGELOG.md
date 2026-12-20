# Changelog

All notable changes to **VikingNutrition** will be documented in this file.

## [0.1.1] - 2026-12-20

### Added
- **Food Signature Stat Dossiers**: Cooked dishes now display their signature nourishment stat directly alongside health, stamina, Eitr, and duration bars in VikingLib's visual item dossiers.

### Changed
- **Shared Core Alignment**: Updated integration for VikingLib v0.5.0 with standardized Jotunn dependency handling and shared UI icon loading in the VikingHub Nutrition tab.
- **Lossless Configuration Layout**: Standardized configuration sections to two-digit numbered headers while preserving existing player and server settings.

## [0.1.0] - 2026-11-23

### Added
- **Active Meal Identities & Biome Re-Budgeting**: Preserves Valheim's 3-slot food bar while progressively compressing raw biome HP/Stamina/Eitr bases (`-15%` in Meadows to `-40%` in Deep North) and granting each prepared dish up to one signature stat powered by VikingLib.
- **Long-Horizon Food Echoes**: Properly digesting a meal past Valheim's 50% "can eat again" threshold locks in a unique decaying echo (`10%` of the meal's stats, lasting `8x` burn time by default) that scales with your digestion speed and persists through death.
- **Spice of Life Achievements**: Track curated Biome, Cross-Biome Culinary Set, Lifetime Milestone, and Iconic food achievements to unlock permanent stats across offense, defense, mobility, and sustain.
- **Unified Nutrition Tab**: Browse your active digestion status, live Long-Horizon Echoes, and Culinary Achievements directly inside the unified VikingHub interface.
- **Modded Food Support & Overrides**: Automatically classifies modded foods and supports per-item overrides via `VikingNutrition_Overrides.json`.
