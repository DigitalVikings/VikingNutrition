using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using VikingLib.Stats;
using VikingNutrition.Configuration;
using VikingNutrition.Core;
using VikingNutrition.Data;

namespace VikingNutrition.Achievements
{
    /// <summary>
    /// Evaluates Spice of Life culinary achievements from properly digested serving counts
    /// (50% digestion gate), tracks unlocked IDs per player silently across loads, fires
    /// Valheim top-left unlock notifications on genuine new unlocks, and emits permanent
    /// bonuses into VikingLib under <see cref="NutritionManager.AchievementsOwnerKey"/>.
    /// </summary>
    public static class AchievementManager
    {
        private sealed class PlayerAchievementState
        {
            public readonly HashSet<string> UnlockedIds = new(StringComparer.OrdinalIgnoreCase);
            public bool IsBootstrapped;
            public int Revision;
        }

        private static readonly ConditionalWeakTable<Player, PlayerAchievementState> _states = new();

        // Reusable main-thread scratch collections for modifier emission
        private static readonly List<StatModifier> _modsScratch = new(32);
        private static readonly Dictionary<CharacterStatType, float> _additiveTotalsScratch = new();
        private static readonly Dictionary<CharacterStatType, float> _resistanceMultScratch = new();
        private static readonly List<AchievementDefinition> _newlyUnlockedScratch = new(4);

        private static bool _initialized;

        public static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            AchievementCatalog.EnsureInitialized();
            NutritionManager.OnMealDigested += HandleMealDigested;
            NutritionManager.OnNutritionStateChanged += HandleNutritionStateChanged;
        }

        public static void Shutdown()
        {
            if (!_initialized) return;
            _initialized = false;

            NutritionManager.OnMealDigested -= HandleMealDigested;
            NutritionManager.OnNutritionStateChanged -= HandleNutritionStateChanged;

            if (Player.m_localPlayer != null)
            {
                ClearModifiers(Player.m_localPlayer);
            }
        }

        /// <summary>
        /// Evaluates all achievements for <paramref name="player"/> and syncs permanent VikingLib modifiers.
        /// First evaluation for a player instance silently bootstraps already-completed IDs without firing toasts.
        /// </summary>
        public static void EvaluatePlayer(Player? player, bool allowToasts)
        {
            if (player == null) return;
            AchievementCatalog.EnsureInitialized();

            if (!ModConfig.Enabled.Value || !ModConfig.EnableAchievements.Value)
            {
                ClearModifiers(player);
                return;
            }

            var state = _states.GetOrCreateValue(player);
            var digested = NutritionManager.GetDigestedCounts(player);
            var allDefs = AchievementCatalog.All;

            bool canToast = allowToasts && state.IsBootstrapped && player == Player.m_localPlayer;
            _newlyUnlockedScratch.Clear();

            var evaluatedUnlocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < allDefs.Count; i++)
            {
                var def = allDefs[i];
                if (IsAchievementSatisfied(def, digested))
                {
                    evaluatedUnlocked.Add(def.Id);
                    if (canToast && !state.UnlockedIds.Contains(def.Id))
                    {
                        _newlyUnlockedScratch.Add(def);
                    }
                }
            }

            bool unlockedSetChanged = !state.IsBootstrapped || !SetEquals(state.UnlockedIds, evaluatedUnlocked);
            state.UnlockedIds.Clear();
            foreach (string id in evaluatedUnlocked)
            {
                state.UnlockedIds.Add(id);
            }

            state.IsBootstrapped = true;
            state.Revision++;

            ApplyPermanentModifiers(player, state.UnlockedIds, refreshVitals: unlockedSetChanged || !allowToasts);

            // Emit HUD toast notifications only for genuine newly-earned unlocks during active gameplay
            if (_newlyUnlockedScratch.Count > 0 && ModConfig.ShowUnlockToasts.Value)
            {
                float rewardScale = ModConfig.AchievementRewardScale.Value;
                for (int i = 0; i < _newlyUnlockedScratch.Count; i++)
                {
                    var def = _newlyUnlockedScratch[i];
                    string rewardText = def.FormatRewardsSummary(rewardScale);
                    string toast = $"Achievement Unlocked: {def.Title} ({rewardText})";

                    if (MessageHud.instance != null)
                    {
                        MessageHud.instance.ShowMessage(MessageHud.MessageType.TopLeft, toast);
                    }

                    if (ModConfig.EnableDebugLogging.Value)
                    {
                        Plugin.Log.LogInfo($"[VikingNutrition] {toast}");
                    }
                }
            }
        }

        /// <summary>
        /// Clears all permanent achievement modifiers owned by VikingNutrition on <paramref name="player"/>.
        /// </summary>
        public static void ClearModifiers(Player? player)
        {
            if (player == null) return;
            CharacterStatManager.RemoveModifiersByOwner(player, NutritionManager.AchievementsOwnerKey);
            NutritionManager.RefreshPlayerVitals(player);
        }

        /// <summary>
        /// Returns the current number of unlocked achievements for <paramref name="player"/>.
        /// </summary>
        public static int GetUnlockedCount(Player? player)
        {
            if (player == null || !ModConfig.Enabled.Value || !ModConfig.EnableAchievements.Value) return 0;
            var state = _states.GetOrCreateValue(player);
            if (!state.IsBootstrapped)
            {
                EvaluatePlayer(player, allowToasts: false);
            }
            return state.UnlockedIds.Count;
        }

        /// <summary>
        /// Lightweight monotonically increasing revision counter for zero-flicker UI state diffing.
        /// </summary>
        public static int GetRevision(Player? player)
        {
            if (player == null) return 0;
            return _states.TryGetValue(player, out var state) ? state.Revision : 0;
        }

        /// <summary>
        /// Evaluates full progress snapshots for all 32 curated achievements (consumed by the Nutrition Hub tab).
        /// </summary>
        public static List<AchievementProgress> GetAllProgress(Player? player)
        {
            AchievementCatalog.EnsureInitialized();
            var allDefs = AchievementCatalog.All;
            var results = new List<AchievementProgress>(allDefs.Count);

            var digested = NutritionManager.GetDigestedCounts(player);
            for (int i = 0; i < allDefs.Count; i++)
            {
                results.Add(EvaluateSingleProgress(allDefs[i], digested));
            }

            return results;
        }

        /// <summary>
        /// Aggregates all currently unlocked permanent achievement bonuses for UI display,
        /// separating flat/additive stats from compounded Tier 3 resistance multipliers.
        /// </summary>
        public static void CollectActiveBonuses(
            Player? player,
            Dictionary<CharacterStatType, float> additiveTotals,
            Dictionary<CharacterStatType, float> resistanceMultipliers)
        {
            if (player == null || !ModConfig.Enabled.Value || !ModConfig.EnableAchievements.Value) return;

            var state = _states.GetOrCreateValue(player);
            if (!state.IsBootstrapped)
            {
                EvaluatePlayer(player, allowToasts: false);
            }

            if (state.UnlockedIds.Count == 0) return;

            float rewardScale = Mathf.Max(0f, ModConfig.AchievementRewardScale.Value);
            if (rewardScale <= 0.0001f) return;

            var allDefs = AchievementCatalog.All;
            for (int i = 0; i < allDefs.Count; i++)
            {
                var def = allDefs[i];
                if (!state.UnlockedIds.Contains(def.Id)) continue;

                var rewards = def.Rewards;
                for (int r = 0; r < rewards.Count; r++)
                {
                    var reward = rewards[r];
                    float mag = reward.GetScaledMagnitude(rewardScale);
                    if (Mathf.Abs(mag) <= 0.0001f) continue;

                    if (NutritionStatHelper.IsResistanceStat(reward.Stat))
                    {
                        float cur = resistanceMultipliers.TryGetValue(reward.Stat, out float prev) ? prev : 1f;
                        float factor = Mathf.Clamp(1f - mag, 0.20f, 1f);
                        resistanceMultipliers[reward.Stat] = cur * factor;
                    }
                    else
                    {
                        additiveTotals.TryGetValue(reward.Stat, out float prev);
                        additiveTotals[reward.Stat] = prev + mag;
                    }
                }
            }
        }

        // =====================================================================
        // EVENT HANDLERS
        // =====================================================================

        private static void HandleMealDigested(Player player, string prefabName, FoodProfile? profile)
        {
            if (player != Player.m_localPlayer) return;
            EvaluatePlayer(player, allowToasts: true);
        }

        private static void HandleNutritionStateChanged(Player player)
        {
            if (player != Player.m_localPlayer) return;
            EvaluatePlayer(player, allowToasts: false);
        }

        // =====================================================================
        // MODIFIER EMISSION & RULE EVALUATION
        // =====================================================================

        private static void ApplyPermanentModifiers(Player player, HashSet<string> unlockedIds, bool refreshVitals)
        {
            _modsScratch.Clear();
            _additiveTotalsScratch.Clear();
            _resistanceMultScratch.Clear();

            float rewardScale = Mathf.Max(0f, ModConfig.AchievementRewardScale.Value);
            int unlockedCount = unlockedIds.Count;

            if (unlockedCount > 0 && rewardScale > 0.0001f)
            {
                var allDefs = AchievementCatalog.All;
                for (int i = 0; i < allDefs.Count; i++)
                {
                    var def = allDefs[i];
                    if (!unlockedIds.Contains(def.Id)) continue;

                    var rewards = def.Rewards;
                    for (int r = 0; r < rewards.Count; r++)
                    {
                        var reward = rewards[r];
                        float mag = reward.GetScaledMagnitude(rewardScale);
                        if (Mathf.Abs(mag) <= 0.0001f) continue;

                        if (NutritionStatHelper.IsResistanceStat(reward.Stat))
                        {
                            float cur = _resistanceMultScratch.TryGetValue(reward.Stat, out float prev) ? prev : 1f;
                            float factor = Mathf.Clamp(1f - mag, 0.20f, 1f);
                            _resistanceMultScratch[reward.Stat] = cur * factor;
                        }
                        else
                        {
                            _additiveTotalsScratch.TryGetValue(reward.Stat, out float prev);
                            _additiveTotalsScratch[reward.Stat] = prev + mag;
                        }
                    }
                }

                string sourceLabel = unlockedCount == 1
                    ? "Culinary Achievements (1)"
                    : $"Culinary Achievements ({unlockedCount})";

                foreach (var kv in _additiveTotalsScratch)
                {
                    var mod = NutritionStatHelper.CreateModifier(
                        kv.Key,
                        kv.Value,
                        sourceLabel,
                        NutritionManager.AchievementsOwnerKey);
                    if (mod != null)
                    {
                        _modsScratch.Add(mod);
                    }
                }

                foreach (var kv in _resistanceMultScratch)
                {
                    var mod = NutritionStatHelper.CreateResistanceMultiplierModifier(
                        kv.Key,
                        kv.Value,
                        sourceLabel,
                        NutritionManager.AchievementsOwnerKey);
                    if (mod != null)
                    {
                        _modsScratch.Add(mod);
                    }
                }
            }

            CharacterStatManager.ReplaceModifiersByOwner(
                player,
                NutritionManager.AchievementsOwnerKey,
                _modsScratch);

            if (refreshVitals)
            {
                NutritionManager.RefreshPlayerVitals(player);
            }
        }

        private static bool IsAchievementSatisfied(
            AchievementDefinition def,
            IReadOnlyDictionary<string, int> digested)
        {
            EvaluateRawCounts(def, digested, out int servings, out int uniqueOrRealms);
            int targetServings = def.GetScaledServings();

            return def.RuleKind switch
            {
                AchievementRuleKind.BiomeTable =>
                    servings >= targetServings && uniqueOrRealms >= def.RequiredUnique,

                AchievementRuleKind.CategoryServings =>
                    servings >= targetServings,

                AchievementRuleKind.LifetimeUnique =>
                    uniqueOrRealms >= def.RequiredUnique,

                AchievementRuleKind.LifetimeCookedServings =>
                    servings >= targetServings,

                AchievementRuleKind.SpecificPrefabServings =>
                    servings >= targetServings,

                AchievementRuleKind.CategoryUniqueAndServings =>
                    servings >= targetServings && uniqueOrRealms >= def.RequiredUnique,

                AchievementRuleKind.EveryMainRealmServings =>
                    uniqueOrRealms >= AchievementCatalog.MainRealms.Length,

                _ => false
            };
        }

        private static AchievementProgress EvaluateSingleProgress(
            AchievementDefinition def,
            IReadOnlyDictionary<string, int> digested)
        {
            EvaluateRawCounts(def, digested, out int servings, out int uniqueOrRealms);
            int targetServings = def.GetScaledServings();
            bool unlocked;
            int pCur, pTarget, sCur = 0, sTarget = 0;
            string pUnit, sUnit = string.Empty, summary;

            switch (def.RuleKind)
            {
                case AchievementRuleKind.BiomeTable:
                case AchievementRuleKind.CategoryUniqueAndServings:
                    unlocked = servings >= targetServings && uniqueOrRealms >= def.RequiredUnique;
                    pCur = servings;
                    pTarget = targetServings;
                    pUnit = "servings";
                    sCur = uniqueOrRealms;
                    sTarget = def.RequiredUnique;
                    sUnit = "unique";
                    summary = $"{Mathf.Min(pCur, pTarget)} / {pTarget} servings  •  {Mathf.Min(sCur, sTarget)} / {sTarget} unique";
                    break;

                case AchievementRuleKind.LifetimeUnique:
                    unlocked = uniqueOrRealms >= def.RequiredUnique;
                    pCur = uniqueOrRealms;
                    pTarget = def.RequiredUnique;
                    pUnit = "unique dishes";
                    summary = $"{Mathf.Min(pCur, pTarget)} / {pTarget} unique dishes";
                    break;

                case AchievementRuleKind.EveryMainRealmServings:
                    int totalRealms = AchievementCatalog.MainRealms.Length;
                    unlocked = uniqueOrRealms >= totalRealms;
                    pCur = uniqueOrRealms;
                    pTarget = totalRealms;
                    pUnit = "realms";
                    summary = $"{Mathf.Min(pCur, pTarget)} / {pTarget} biomes ({targetServings}+ servings each)";
                    break;

                default:
                    // CategoryServings, LifetimeCookedServings, SpecificPrefabServings
                    unlocked = servings >= targetServings;
                    pCur = servings;
                    pTarget = targetServings;
                    pUnit = "servings";
                    summary = $"{Mathf.Min(pCur, pTarget)} / {pTarget} servings";
                    break;
            }

            string hint = AchievementCatalog.BuildHintText(def, digested, unlocked);

            return new AchievementProgress(
                def,
                unlocked,
                pCur,
                pTarget,
                pUnit,
                sCur,
                sTarget,
                sUnit,
                summary,
                hint);
        }

        private static void EvaluateRawCounts(
            AchievementDefinition def,
            IReadOnlyDictionary<string, int> digested,
            out int totalServings,
            out int uniqueOrRealms)
        {
            totalServings = 0;
            uniqueOrRealms = 0;

            if (digested.Count == 0) return;

            if (def.RuleKind == AchievementRuleKind.SpecificPrefabServings)
            {
                if (!string.IsNullOrEmpty(def.TargetPrefab) && digested.TryGetValue(def.TargetPrefab!, out int count) && count > 0)
                {
                    totalServings = count;
                    uniqueOrRealms = 1;
                }
                return;
            }

            if (def.RuleKind == AchievementRuleKind.LifetimeUnique)
            {
                foreach (var kv in digested)
                {
                    if (kv.Value <= 0) continue;
                    if (def.ExcludeTrivialRaw && FoodCatalog.TryGetProfile(kv.Key, out var prof) && prof.IsTrivialRaw)
                        continue;
                    uniqueOrRealms++;
                    totalServings += kv.Value;
                }
                return;
            }

            if (def.RuleKind == AchievementRuleKind.EveryMainRealmServings)
            {
                int perRealmTarget = def.GetScaledServings();
                for (int i = 0; i < AchievementCatalog.MainRealms.Length; i++)
                {
                    int realmCount = AchievementCatalog.CountBiomeServings(
                        AchievementCatalog.MainRealms[i],
                        digested,
                        excludeTrivialRaw: true);
                    totalServings += realmCount;
                    if (realmCount >= perRealmTarget)
                    {
                        uniqueOrRealms++;
                    }
                }
                return;
            }

            foreach (var kv in digested)
            {
                if (kv.Value <= 0) continue;
                if (!FoodCatalog.TryGetProfile(kv.Key, out var profile)) continue;
                if (!AchievementCatalog.MatchesFood(def, profile)) continue;

                uniqueOrRealms++;
                totalServings += kv.Value;
            }
        }

        private static bool SetEquals(HashSet<string> a, HashSet<string> b)
        {
            if (a.Count != b.Count) return false;
            foreach (string item in a)
            {
                if (!b.Contains(item)) return false;
            }
            return true;
        }
    }
}
