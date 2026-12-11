using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;
using VikingLib.Stats;
using VikingNutrition.Achievements;
using VikingNutrition.Configuration;
using VikingNutrition.Data;

namespace VikingNutrition.Core
{
    /// <summary>
    /// Central runtime engine for VikingNutrition.
    /// Manages active meal signature stats (uniform fade), 50% digestion lock-in gates,
    /// 8x Long-Horizon Food Echoes, save-safe <see cref="Player.m_customData"/> persistence,
    /// and VikingLib <see cref="CharacterStatManager"/> modifier synchronization.
    /// </summary>
    public static class NutritionManager
    {
        public const string ActiveOwnerKey = "VikingNutrition_Active";
        public const string EchoesOwnerKey = "VikingNutrition_Echoes";
        public const string AchievementsOwnerKey = "VikingNutrition_Achievements";
        public const string CustomDataKey = "VikingNutrition_Data";

        private const float ModifierSyncIntervalSeconds = 1.0f;
        private const float PeriodicSaveIntervalSeconds = 30.0f;
        private const float RefreshTimeJumpThreshold = 5.0f;

        private static readonly ConditionalWeakTable<Player, PlayerNutritionState> _states = new();

        // Reusable scratch collections (main-thread only) to avoid per-tick GC allocations
        private static readonly List<string> _expiredKeysScratch = new(16);
        private static readonly HashSet<string> _activePrefabsScratch = new(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> _staleSlotKeysScratch = new(8);
        private static readonly List<StatModifier> _activeModsScratch = new(8);
        private static readonly List<StatModifier> _echoModsScratch = new(24);
        private static readonly Dictionary<CharacterStatType, float> _echoStatSumScratch = new();
        private static readonly Dictionary<CharacterStatType, float> _echoResistanceMultScratch = new();

        private static readonly Action<Player, float, bool>? _setMaxEitrDelegate =
            CreateSetMaxEitrDelegate();

        /// <summary>
        /// Fired immediately when an active meal crosses the digestion completion gate (default 50% remaining).
        /// Consumed by Phase 3 Spice of Life achievements and UI notifications.
        /// </summary>
        public static event Action<Player, string, FoodProfile?>? OnMealDigested;

        /// <summary>
        /// Fired whenever a player's active meals, echoes, or digested counts change meaningfully.
        /// </summary>
        public static event Action<Player>? OnNutritionStateChanged;

        private static PlayerNutritionState GetState(Player player) => _states.GetOrCreateValue(player);

        // =====================================================================
        // PUBLIC READ APIs (For Phase 3 UI, Achievements & Tooltips)
        // =====================================================================

        /// <summary>
        /// Returns a fresh snapshot of all active meals currently on <paramref name="player"/>.
        /// </summary>
        public static IReadOnlyList<ActiveMealSnapshot> GetActiveMeals(Player? player)
        {
            var result = new List<ActiveMealSnapshot>(3);
            if (player == null) return result;

            var state = GetState(player);
            var foods = player.GetFoods();
            if (foods == null || foods.Count == 0) return result;

            for (int i = 0; i < foods.Count; i++)
            {
                var food = foods[i];
                if (food == null || food.m_item?.m_shared == null) continue;

                var shared = food.m_item.m_shared;
                string prefabName = FoodCatalog.ResolvePrefabName(food);
                var profile = FoodCatalog.GetOrClassify(food.m_item);
                if (profile == null) continue;

                string displayName = LocalizeFoodName(shared.m_name, prefabName);
                Sprite? icon = shared.m_icons != null && shared.m_icons.Length > 0 ? shared.m_icons[0] : null;

                float fadeRatio = ComputeActiveFadeRatio(food);
                FoodModifierRegistry.EvaluateBaseValues(
                    food.m_item,
                    out float modBaseHp,
                    out float modBaseStam,
                    out float modBaseEitr,
                    out _);

                float effHp = modBaseHp * fadeRatio;
                float effStam = modBaseStam * fadeRatio;
                float effEitr = modBaseEitr * fadeRatio;

                float baseSigVal = FoodCatalog.GetEffectiveSignatureValue(profile);
                float liveSigVal = profile.SignatureStat.HasValue ? baseSigVal * fadeRatio : 0f;

                bool isLocked = state.ActiveSlots.TryGetValue(prefabName, out var track) && track.EchoLocked;

                result.Add(new ActiveMealSnapshot(
                    prefabName,
                    displayName,
                    icon,
                    food.m_time,
                    shared.m_foodBurnTime,
                    isLocked,
                    effHp,
                    effStam,
                    effEitr,
                    fadeRatio,
                    profile.SignatureStat,
                    baseSigVal,
                    liveSigVal,
                    profile));
            }

            return result;
        }

        /// <summary>
        /// Returns all currently active Long-Horizon Food Echoes on <paramref name="player"/>,
        /// sorted by remaining time descending.
        /// </summary>
        public static IReadOnlyList<LongTermEchoEntry> GetActiveEchoes(Player? player)
        {
            var result = new List<LongTermEchoEntry>();
            if (player == null) return result;

            var state = GetState(player);
            foreach (var entry in state.Echoes.Values)
            {
                if (entry.RemainingTime > 0f)
                {
                    result.Add(entry);
                }
            }

            result.Sort((a, b) => b.RemainingTime.CompareTo(a.RemainingTime));
            return result;
        }

        /// <summary>
        /// Returns a read-only map of prefab name -> total properly digested serving count (crossing the 50% gate).
        /// </summary>
        public static IReadOnlyDictionary<string, int> GetDigestedCounts(Player? player)
        {
            if (player == null) return EmptyIntDict;
            return GetState(player).DigestedCounts;
        }

        /// <summary>
        /// Returns how many times <paramref name="player"/> has properly digested <paramref name="prefabName"/>.
        /// </summary>
        public static int GetDigestedCount(Player? player, string? prefabName)
        {
            if (player == null || string.IsNullOrEmpty(prefabName)) return 0;
            var state = GetState(player);
            return state.DigestedCounts.TryGetValue(prefabName!, out int count) ? count : 0;
        }

        /// <summary>
        /// Returns how many unique dishes <paramref name="player"/> has properly digested.
        /// </summary>
        public static int GetUniqueDigestedCount(Player? player, bool excludeTrivialRaw = false)
        {
            if (player == null) return 0;
            var state = GetState(player);
            int total = 0;

            foreach (var kv in state.DigestedCounts)
            {
                if (kv.Value <= 0) continue;
                if (excludeTrivialRaw && FoodCatalog.TryGetProfile(kv.Key, out var profile) && profile.IsTrivialRaw)
                {
                    continue;
                }
                total++;
            }

            return total;
        }

        /// <summary>
        /// Returns the sum of all properly digested servings for <paramref name="player"/>.
        /// </summary>
        public static int GetTotalDigestedServings(Player? player, bool excludeTrivialRaw = false)
        {
            if (player == null) return 0;
            var state = GetState(player);
            int total = 0;

            foreach (var kv in state.DigestedCounts)
            {
                if (kv.Value <= 0) continue;
                if (excludeTrivialRaw && FoodCatalog.TryGetProfile(kv.Key, out var profile) && profile.IsTrivialRaw)
                {
                    continue;
                }
                total += kv.Value;
            }

            return total;
        }

        /// <summary>
        /// Forces an immediate modifier recalculation and vital bar refresh (e.g. after config edits).
        /// </summary>
        public static void ForceRefresh(Player? player)
        {
            if (player == null) return;
            var state = GetState(player);

            if (!ModConfig.Enabled.Value)
            {
                ClearAllNutritionModifiers(player);
                RefreshPlayerVitals(player);
                return;
            }

            RefreshEchoBaseSnapshotsFromCatalog(state);
            state.ModifiersDirty = true;
            SyncModifiers(player, state, refreshVitals: true);
            OnNutritionStateChanged?.Invoke(player);
        }


        /// <summary>
        /// Removes all active, echo, and achievement VikingNutrition modifiers from <paramref name="player"/>.
        /// </summary>
        public static void ClearAllNutritionModifiers(Player? player)
        {
            if (player == null) return;
            CharacterStatManager.RemoveModifiersByOwner(player, ActiveOwnerKey);
            CharacterStatManager.RemoveModifiersByOwner(player, EchoesOwnerKey);
            CharacterStatManager.RemoveModifiersByOwner(player, AchievementsOwnerKey);
        }

        /// <summary>
        /// Safely resolves the localized display name for any food prefab via O(1) <see cref="ObjectDB"/> lookup.
        /// </summary>
        public static string GetLocalizedFoodName(string? prefabName)
        {
            if (string.IsNullOrEmpty(prefabName)) return string.Empty;

            if (ObjectDB.instance != null)
            {
                var prefab = ObjectDB.instance.GetItemPrefab(prefabName);
                var itemDrop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
                var shared = itemDrop?.m_itemData?.m_shared;
                if (shared != null && !string.IsNullOrEmpty(shared.m_name))
                {
                    return LocalizeFoodName(shared.m_name, prefabName!);
                }
            }

            return HumanizePrefabName(prefabName!);
        }

        /// <summary>
        /// Safely resolves the inventory icon sprite for any food prefab via O(1) <see cref="ObjectDB"/> lookup.
        /// </summary>
        public static Sprite? GetFoodIcon(string? prefabName)
        {
            if (string.IsNullOrEmpty(prefabName) || ObjectDB.instance == null) return null;

            var prefab = ObjectDB.instance.GetItemPrefab(prefabName);
            var itemDrop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
            var itemData = itemDrop?.m_itemData;
            if (itemData?.m_shared?.m_icons != null && itemData.m_shared.m_icons.Length > 0)
            {
                return itemData.GetIcon();
            }

            return null;
        }

        // =====================================================================
        // LIFECYCLE HOOKS (Called by NutritionPatches)
        // =====================================================================

        internal static void OnUpdateFood(Player player, float dt, bool forceUpdate)
        {
            if (player == null || player != Player.m_localPlayer) return;

            if (!ModConfig.Enabled.Value)
            {
                ClearAllNutritionModifiers(player);
                return;
            }

            var state = GetState(player);
            if (!state.IsLoadedFromCustomData)
            {
                LoadFromCustomData(player, state);
            }

            // 1. Tick Long-Horizon Echo timers using the exact digestion rate of vanilla food
            if (!forceUpdate && dt > 0f && state.Echoes.Count > 0)
            {
                float scaledDt = ComputeEchoScaledDt(player, dt);
                if (scaledDt > 0f)
                {
                    _expiredKeysScratch.Clear();
                    foreach (var kv in state.Echoes)
                    {
                        var entry = kv.Value;
                        entry.RemainingTime -= scaledDt;
                        if (entry.RemainingTime <= 0f)
                        {
                            _expiredKeysScratch.Add(kv.Key);
                        }
                    }

                    if (_expiredKeysScratch.Count > 0)
                    {
                        for (int i = 0; i < _expiredKeysScratch.Count; i++)
                        {
                            state.Echoes.Remove(_expiredKeysScratch[i]);
                        }
                        state.ModifiersDirty = true;
                        state.PersistenceDirty = true;
                        OnNutritionStateChanged?.Invoke(player);
                    }
                }
            }

            // 2. Reconcile active food slots & check 50% digestion gate lock-in
            CheckActiveSlotsForLockIn(player, state, allowLockIn: true);

            // 3. Throttled/quantized modifier sync (once per second or immediately when dirty)
            if (!forceUpdate && dt > 0f)
            {
                state.ModifierSyncAccumulator += dt;
                state.PersistenceSaveAccumulator += dt;
            }

            if (state.ModifiersDirty || forceUpdate || state.ModifierSyncAccumulator >= ModifierSyncIntervalSeconds)
            {
                state.ModifierSyncAccumulator = 0f;
                bool wasDirty = state.ModifiersDirty;
                state.ModifiersDirty = false;
                bool shouldRefreshVitals = wasDirty || forceUpdate || state.Echoes.Count > 0;
                SyncModifiers(player, state, refreshVitals: shouldRefreshVitals);
            }

            // 4. Periodic background persistence into m_customData (also saved on Player.Save & lock-in)
            if (state.PersistenceSaveAccumulator >= PeriodicSaveIntervalSeconds &&
                (state.PersistenceDirty || state.Echoes.Count > 0))
            {
                state.PersistenceSaveAccumulator = 0f;
                state.PersistenceDirty = false;
                SaveToCustomData(player, state);
            }
        }

        internal static void OnBeforeEatFood(Player player)
        {
            if (player == null || player != Player.m_localPlayer || !ModConfig.Enabled.Value) return;

            var state = GetState(player);
            if (!state.IsLoadedFromCustomData)
            {
                LoadFromCustomData(player, state);
            }

            // Guarantee any slot that just crossed the 50% CanEatAgain threshold locks in
            // even if the player immediately overwrites it before the next 1s UpdateFood tick.
            CheckActiveSlotsForLockIn(player, state, allowLockIn: true);
        }

        internal static void OnAfterEatFood(Player player, ItemDrop.ItemData item, bool eaten)
        {
            if (!eaten || player == null || player != Player.m_localPlayer || !ModConfig.Enabled.Value) return;

            var state = GetState(player);
            string eatenPrefab = FoodCatalog.ResolvePrefabName(item);
            if (!string.IsNullOrEmpty(eatenPrefab))
            {
                float burnTime = item.m_shared != null ? item.m_shared.m_foodBurnTime : 0f;
                // Newly eaten or refreshed serving starts unlocked until it crosses the 50% gate
                state.ActiveSlots[eatenPrefab] = new ActiveSlotTrack(eatenPrefab, echoLocked: false, lastObservedTime: burnTime);
            }

            // Reconcile any overwritten slot out of ActiveSlots
            CheckActiveSlotsForLockIn(player, state, allowLockIn: false);

            state.ModifiersDirty = true;
            state.PersistenceDirty = true;
            SyncModifiers(player, state, refreshVitals: true);
            SaveToCustomData(player, state);
            OnNutritionStateChanged?.Invoke(player);
        }


        internal static void OnRemoveOneFood(Player player, bool removed)
        {
            if (!removed || player == null || player != Player.m_localPlayer || !ModConfig.Enabled.Value) return;

            var state = GetState(player);
            // Drops pending undigested slot tracking without touching already-locked Long-Horizon Echoes
            CheckActiveSlotsForLockIn(player, state, allowLockIn: false);

            state.ModifiersDirty = true;
            state.PersistenceDirty = true;
            SyncModifiers(player, state, refreshVitals: true);
            OnNutritionStateChanged?.Invoke(player);
        }


        internal static void OnClearFood(Player player)
        {
            if (player == null || player != Player.m_localPlayer) return;

            var state = GetState(player);
            state.ActiveSlots.Clear();
            CharacterStatManager.RemoveModifiersByOwner(player, ActiveOwnerKey);

            if (ModConfig.Enabled.Value)
            {
                state.ModifiersDirty = true;
                state.PersistenceDirty = true;
                SyncModifiers(player, state, refreshVitals: true);
                OnNutritionStateChanged?.Invoke(player);
            }
        }

        internal static void OnPlayerDeath(Player player)
        {
            if (player == null || player != Player.m_localPlayer) return;

            var state = GetState(player);
            if (!state.IsLoadedFromCustomData)
            {
                LoadFromCustomData(player, state);
            }

            // Valheim clears m_foods on death, so always drop active meal tracking & active signature modifiers.
            // Culinary achievements & DigestedCounts are permanent and NEVER cleared on death.
            state.ActiveSlots.Clear();
            CharacterStatManager.RemoveModifiersByOwner(player, ActiveOwnerKey);

            if (!ModConfig.Enabled.Value) return;

            if (ModConfig.ClearNourishmentOnDeath.Value)
            {
                state.Echoes.Clear();
                CharacterStatManager.RemoveModifiersByOwner(player, EchoesOwnerKey);
            }
            else
            {
                float lossFraction = Mathf.Clamp01(ModConfig.DeathDurationLossPercent.Value);
                if (lossFraction > 0.0001f && state.Echoes.Count > 0)
                {
                    float keepFactor = 1f - lossFraction;
                    _expiredKeysScratch.Clear();

                    foreach (var kv in state.Echoes)
                    {
                        kv.Value.RemainingTime *= keepFactor;
                        if (kv.Value.RemainingTime <= 0.5f)
                        {
                            _expiredKeysScratch.Add(kv.Key);
                        }
                    }

                    for (int i = 0; i < _expiredKeysScratch.Count; i++)
                    {
                        state.Echoes.Remove(_expiredKeysScratch[i]);
                    }
                }
            }

            state.ModifiersDirty = true;
            state.PersistenceDirty = true;
            SyncModifiers(player, state, refreshVitals: true);
            SaveToCustomData(player, state);
            OnNutritionStateChanged?.Invoke(player);
        }


        internal static void OnPlayerSave(Player player)
        {
            if (player == null) return;
            if (!_states.TryGetValue(player, out var state)) return;
            if (!state.IsLoadedFromCustomData && state.Echoes.Count == 0 && state.DigestedCounts.Count == 0) return;
            SaveToCustomData(player, state);
        }

        internal static void OnPlayerLoad(Player player)
        {
            if (player == null) return;
            var state = GetState(player);
            LoadFromCustomData(player, state);

            if (ModConfig.Enabled.Value && player == Player.m_localPlayer)
            {
                SyncModifiers(player, state, refreshVitals: false);
                OnNutritionStateChanged?.Invoke(player);
            }
        }

        internal static void OnPlayerSpawned(Player player)
        {
            if (player == null || player != Player.m_localPlayer) return;
            var state = GetState(player);
            if (!state.IsLoadedFromCustomData)
            {
                LoadFromCustomData(player, state);
            }

            if (ModConfig.Enabled.Value)
            {
                RefreshEchoBaseSnapshotsFromCatalog(state);
                CheckActiveSlotsForLockIn(player, state, allowLockIn: true);
                SyncModifiers(player, state, refreshVitals: true);
                OnNutritionStateChanged?.Invoke(player);
            }
            else
            {
                ClearAllNutritionModifiers(player);
            }
        }

        // =====================================================================
        // INTERNAL ENGINE LOGIC
        // =====================================================================

        private static void CheckActiveSlotsForLockIn(Player player, PlayerNutritionState state, bool allowLockIn)
        {
            var foods = player.GetFoods();
            _activePrefabsScratch.Clear();

            if (foods != null)
            {
                float gate = Mathf.Clamp(ModConfig.DigestionGatePercent.Value, 0.05f, 0.95f);

                for (int i = 0; i < foods.Count; i++)
                {
                    var food = foods[i];
                    if (food == null || food.m_item?.m_shared == null) continue;

                    string prefabName = FoodCatalog.ResolvePrefabName(food);
                    if (string.IsNullOrEmpty(prefabName)) continue;

                    _activePrefabsScratch.Add(prefabName);

                    if (!state.ActiveSlots.TryGetValue(prefabName, out var track))
                    {
                        track = new ActiveSlotTrack(prefabName, echoLocked: false, lastObservedTime: food.m_time);
                        state.ActiveSlots[prefabName] = track;
                    }
                    else if (food.m_time > track.LastObservedTime + RefreshTimeJumpThreshold)
                    {
                        // Food was re-eaten/refreshed (even via an external mod bypassing EatFood)
                        track.EchoLocked = false;
                    }

                    track.LastObservedTime = food.m_time;

                    float burnTime = food.m_item.m_shared.m_foodBurnTime;
                    if (allowLockIn && burnTime > 0.001f && food.m_time <= burnTime * gate + 0.001f)
                    {
                        if (!track.EchoLocked)
                        {
                            LockInMeal(player, state, food, prefabName, track);
                        }
                        else if (ModConfig.EnableLongHorizonEchoes.Value && !state.Echoes.ContainsKey(prefabName))
                        {
                            ReconcileMissingEcho(player, state, food, prefabName);
                        }
                    }
                }
            }

            // Purge active slot tracking for foods that expired, were overwritten, or puked
            if (state.ActiveSlots.Count > _activePrefabsScratch.Count)
            {
                _staleSlotKeysScratch.Clear();
                foreach (var key in state.ActiveSlots.Keys)
                {
                    if (!_activePrefabsScratch.Contains(key))
                    {
                        _staleSlotKeysScratch.Add(key);
                    }
                }

                for (int i = 0; i < _staleSlotKeysScratch.Count; i++)
                {
                    state.ActiveSlots.Remove(_staleSlotKeysScratch[i]);
                }
            }
        }

        private static void LockInMeal(
            Player player,
            PlayerNutritionState state,
            Player.Food food,
            string prefabName,
            ActiveSlotTrack track)
        {
            track.EchoLocked = true;

            var profile = FoodCatalog.GetOrClassify(food.m_item);

            // 1. Increment properly digested count (only once per serving, strictly after 50% gate)
            state.DigestedCounts.TryGetValue(prefabName, out int existingCount);
            state.DigestedCounts[prefabName] = existingCount + 1;

            // 2. Create or refresh Long-Horizon Echo (if non-zero echo strength)
            if (profile != null && ModConfig.EnableLongHorizonEchoes.Value)
            {
                float ltStrength = FoodCatalog.GetEffectiveLongTermStrength(profile);
                if (ltStrength > 0.0001f)
                {
                    float burnTime = food.m_item?.m_shared != null ? food.m_item.m_shared.m_foodBurnTime : 0f;
                    float maxDur = FoodCatalog.GetEffectiveEchoDuration(profile, burnTime);
                    if (maxDur > 0.001f)
                    {
                        FoodModifierRegistry.EvaluateBaseValues(
                            food.m_item,
                            out float effHp,
                            out float effStam,
                            out float effEitr,
                            out _);

                        float baseSigVal = FoodCatalog.GetEffectiveSignatureValue(profile);

                        state.Echoes[prefabName] = new LongTermEchoEntry(
                            prefabName,
                            remainingTime: maxDur,
                            maxDuration: maxDur,
                            effectiveBaseHealth: effHp,
                            effectiveBaseStamina: effStam,
                            effectiveBaseEitr: effEitr,
                            signatureStat: profile.SignatureStat,
                            baseSignatureValue: baseSigVal,
                            longTermStrength: ltStrength);
                    }
                }
            }

            state.ModifiersDirty = true;
            state.PersistenceDirty = false;
            SaveToCustomData(player, state);

            if (ModConfig.EnableDebugLogging.Value)
            {
                Plugin.Log.LogInfo(
                    $"[VikingNutrition] Digested '{prefabName}' (total {state.DigestedCounts[prefabName]}x). Active echoes: {state.Echoes.Count}.");
            }

            try
            {
                OnMealDigested?.Invoke(player, prefabName, profile);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[VikingNutrition] OnMealDigested listener threw an exception: {ex.Message}");
            }

            OnNutritionStateChanged?.Invoke(player);
        }

        private static void ReconcileMissingEcho(
            Player player,
            PlayerNutritionState state,
            Player.Food food,
            string prefabName)
        {
            var profile = FoodCatalog.GetOrClassify(food.m_item);
            if (profile == null) return;

            float ltStrength = FoodCatalog.GetEffectiveLongTermStrength(profile);
            if (ltStrength <= 0.0001f) return;

            float burnTime = food.m_item?.m_shared != null ? food.m_item.m_shared.m_foodBurnTime : 0f;
            float maxDur = FoodCatalog.GetEffectiveEchoDuration(profile, burnTime);
            if (maxDur <= 0.001f) return;

            FoodModifierRegistry.EvaluateBaseValues(
                food.m_item,
                out float effHp,
                out float effStam,
                out float effEitr,
                out _);

            float baseSigVal = FoodCatalog.GetEffectiveSignatureValue(profile);

            state.Echoes[prefabName] = new LongTermEchoEntry(
                prefabName,
                remainingTime: maxDur,
                maxDuration: maxDur,
                effectiveBaseHealth: effHp,
                effectiveBaseStamina: effStam,
                effectiveBaseEitr: effEitr,
                signatureStat: profile.SignatureStat,
                baseSignatureValue: baseSigVal,
                longTermStrength: ltStrength);

            state.ModifiersDirty = true;
            state.PersistenceDirty = true;
            SaveToCustomData(player, state);
            OnNutritionStateChanged?.Invoke(player);
        }


        private static void SyncModifiers(Player player, PlayerNutritionState state, bool refreshVitals)
        {
            // 1. Emit Active Meal Signature Stats (VikingNutrition_Active)
            _activeModsScratch.Clear();
            if (ModConfig.EnableSignatureStats.Value)
            {
                var foods = player.GetFoods();
                if (foods != null)
                {
                    for (int i = 0; i < foods.Count; i++)
                    {
                        var food = foods[i];
                        if (food == null || food.m_item?.m_shared == null) continue;

                        var profile = FoodCatalog.GetOrClassify(food.m_item);
                        if (profile == null || !profile.SignatureStat.HasValue) continue;

                        float baseSig = FoodCatalog.GetEffectiveSignatureValue(profile);
                        if (Mathf.Abs(baseSig) <= 0.0001f) continue;

                        float fade = ComputeActiveFadeRatio(food);
                        float liveVal = baseSig * fade;
                        if (Mathf.Abs(liveVal) <= 0.0001f) continue;

                        string sourceName = LocalizeFoodName(food.m_item.m_shared.m_name, profile.PrefabName);
                        var mod = NutritionStatHelper.CreateModifier(
                            profile.SignatureStat.Value,
                            liveVal,
                            sourceName,
                            ActiveOwnerKey);

                        if (mod != null)
                        {
                            _activeModsScratch.Add(mod);
                        }
                    }
                }
            }

            CharacterStatManager.ReplaceModifiersByOwner(player, ActiveOwnerKey, _activeModsScratch);

            // 2. Emit Long-Horizon Food Echoes (VikingNutrition_Echoes)
            _echoModsScratch.Clear();
            if (ModConfig.EnableLongHorizonEchoes.Value && state.Echoes.Count > 0)
            {
                float totalHp = 0f;
                float totalStam = 0f;
                float totalEitr = 0f;
                int activeEchoCount = 0;

                _echoStatSumScratch.Clear();
                _echoResistanceMultScratch.Clear();

                bool sigEnabled = ModConfig.EnableSignatureStats.Value;

                foreach (var entry in state.Echoes.Values)
                {
                    float factor = entry.CurrentFactor;
                    if (factor <= 0.0001f) continue;

                    activeEchoCount++;
                    float scale = entry.LongTermStrength * factor;

                    totalHp += entry.EffectiveBaseHealth * scale;
                    totalStam += entry.EffectiveBaseStamina * scale;
                    totalEitr += entry.EffectiveBaseEitr * scale;

                    if (sigEnabled && entry.SignatureStat.HasValue && Mathf.Abs(entry.BaseSignatureValue) > 0.0001f)
                    {
                        var stat = entry.SignatureStat.Value;
                        float liveSig = entry.BaseSignatureValue * scale;
                        if (Mathf.Abs(liveSig) <= 0.0001f) continue;

                        if (NutritionStatHelper.IsResistanceStat(stat))
                        {
                            float curMult = _echoResistanceMultScratch.TryGetValue(stat, out float prev) ? prev : 1f;
                            float entryFactor = Mathf.Clamp(1f - liveSig, 0.20f, 1f);
                            _echoResistanceMultScratch[stat] = curMult * entryFactor;
                        }
                        else
                        {
                            _echoStatSumScratch.TryGetValue(stat, out float prev);
                            _echoStatSumScratch[stat] = prev + liveSig;
                        }
                    }
                }

                if (activeEchoCount > 0)
                {
                    string echoSource = activeEchoCount == 1
                        ? "Nourishment (1 dish)"
                        : $"Nourishment ({activeEchoCount} dishes)";

                    if (totalHp > 0.01f)
                    {
                        _echoModsScratch.Add(StatModifier.Flat(CharacterStats.MaxHealth, totalHp, echoSource, null, EchoesOwnerKey));
                    }
                    if (totalStam > 0.01f)
                    {
                        _echoModsScratch.Add(StatModifier.Flat(CharacterStats.MaxStamina, totalStam, echoSource, null, EchoesOwnerKey));
                    }
                    if (totalEitr > 0.01f)
                    {
                        _echoModsScratch.Add(StatModifier.Flat(CharacterStats.MaxEitr, totalEitr, echoSource, null, EchoesOwnerKey));
                    }

                    foreach (var kv in _echoStatSumScratch)
                    {
                        var mod = NutritionStatHelper.CreateModifier(kv.Key, kv.Value, echoSource, EchoesOwnerKey);
                        if (mod != null)
                        {
                            _echoModsScratch.Add(mod);
                        }
                    }

                    foreach (var kv in _echoResistanceMultScratch)
                    {
                        var mod = NutritionStatHelper.CreateResistanceMultiplierModifier(kv.Key, kv.Value, echoSource, EchoesOwnerKey);
                        if (mod != null)
                        {
                            _echoModsScratch.Add(mod);
                        }
                    }
                }
            }

            CharacterStatManager.ReplaceModifiersByOwner(player, EchoesOwnerKey, _echoModsScratch);

            if (refreshVitals)
            {
                RefreshPlayerVitals(player);
            }
        }

        internal static void RefreshPlayerVitals(Player player)
        {
            if (player == null) return;

            VanillaFoodAdapter.SyncFood(player);
            float hp = CharacterStatManager.GetStat(player, CharacterStatType.MaxHealth);
            float stam = CharacterStatManager.GetStat(player, CharacterStatType.MaxStamina);
            float eitr = CharacterStatManager.GetStat(player, CharacterStatType.MaxEitr);

            player.SetMaxHealth(hp, flashBar: false);
            player.SetMaxStamina(stam, flashBar: false);
            _setMaxEitrDelegate?.Invoke(player, eitr, false);
        }

        private static void RefreshEchoBaseSnapshotsFromCatalog(PlayerNutritionState state)
        {
            if (state.Echoes.Count == 0 || ObjectDB.instance == null) return;

            foreach (var kv in state.Echoes)
            {
                var entry = kv.Value;
                if (!FoodCatalog.TryGetProfile(entry.PrefabName, out var profile)) continue;

                var prefab = ObjectDB.instance.GetItemPrefab(entry.PrefabName);
                var itemDrop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
                if (itemDrop?.m_itemData?.m_shared != null)
                {
                    FoodModifierRegistry.EvaluateBaseValues(
                        itemDrop.m_itemData,
                        out float effHp,
                        out float effStam,
                        out float effEitr,
                        out _);

                    entry.EffectiveBaseHealth = effHp;
                    entry.EffectiveBaseStamina = effStam;
                    entry.EffectiveBaseEitr = effEitr;
                }

                entry.SignatureStat = profile.SignatureStat;
                entry.BaseSignatureValue = FoodCatalog.GetEffectiveSignatureValue(profile);
                entry.LongTermStrength = FoodCatalog.GetEffectiveLongTermStrength(profile);
            }
        }

        /// <summary>
        /// Computes the exact active fade ratio directly from <see cref="Player.Food"/> live pools
        /// so any external mod modifying or disabling active food decay automatically governs signature stats too.
        /// </summary>
        public static float ComputeActiveFadeRatio(Player.Food food)
        {
            var shared = food?.m_item?.m_shared;
            if (shared == null) return 0f;

            if (shared.m_food > 0.0001f)
            {
                return Mathf.Clamp01(food!.m_health / shared.m_food);
            }
            if (shared.m_foodStamina > 0.0001f)
            {
                return Mathf.Clamp01(food!.m_stamina / shared.m_foodStamina);
            }
            if (shared.m_foodEitr > 0.0001f)
            {
                return Mathf.Clamp01(food!.m_eitr / shared.m_foodEitr);
            }
            if (shared.m_foodBurnTime > 0.001f)
            {
                return Mathf.Pow(Mathf.Clamp01(food!.m_time / shared.m_foodBurnTime), 0.3f);
            }

            return 1f;
        }

        private static float ComputeEchoScaledDt(Player player, float dt)
        {
            float scaledDt = dt * Mathf.Max(0f, Game.m_foodRate);

            // VikingLib.Patches.FoodDurationPatch.Prefix already divides Player.UpdateFood's dt
            // by FoodDurationMultiplier when VikingLib character stats are enabled.
            // Avoid double-dividing; only apply FoodDurationMultiplier here if VikingLib's patch did not.
            bool vikingLibScaled =
                VikingLib.Configuration.ModConfig.ModEnabled != null &&
                VikingLib.Configuration.ModConfig.ModEnabled.Value &&
                VikingLib.Configuration.ModConfig.EnableCharacterStats != null &&
                VikingLib.Configuration.ModConfig.EnableCharacterStats.Value;

            if (!vikingLibScaled)
            {
                float durMult = Mathf.Max(0.05f, CharacterStatManager.GetStat(player, CharacterStatType.FoodDurationMultiplier));
                scaledDt /= durMult;
            }

            return scaledDt;
        }

        // =====================================================================
        // SAVE-SAFE PERSISTENCE (Player.m_customData["VikingNutrition_Data"])
        // =====================================================================

        private static void SaveToCustomData(Player player, PlayerNutritionState state)
        {
            if (player?.m_customData == null) return;

            try
            {
                var dto = new PersistedNutritionData();

                foreach (var entry in state.Echoes.Values)
                {
                    if (entry.RemainingTime <= 0.1f || entry.MaxDuration <= 0.1f) continue;

                    dto.Echoes.Add(new PersistedEchoRecord
                    {
                        Prefab = entry.PrefabName,
                        Remaining = entry.RemainingTime,
                        MaxDuration = entry.MaxDuration,
                        BaseHp = entry.EffectiveBaseHealth,
                        BaseStam = entry.EffectiveBaseStamina,
                        BaseEitr = entry.EffectiveBaseEitr,
                        SigStat = entry.SignatureStat.HasValue ? entry.SignatureStat.Value.ToString() : string.Empty,
                        BaseSigVal = entry.BaseSignatureValue,
                        Strength = entry.LongTermStrength
                    });
                }

                foreach (var kv in state.DigestedCounts)
                {
                    if (kv.Value <= 0 || string.IsNullOrEmpty(kv.Key)) continue;
                    dto.Digested.Add(new PersistedDigestedCount
                    {
                        Prefab = kv.Key,
                        Count = kv.Value
                    });
                }

                foreach (var kv in state.ActiveSlots)
                {
                    if (kv.Value.EchoLocked)
                    {
                        dto.LockedActiveSlots.Add(kv.Key);
                    }
                }

                // Never replace player.m_customData dictionary; only mutate our namespaced key
                string json = JsonConvert.SerializeObject(dto);
                player.m_customData[CustomDataKey] = json;

                if (dto.Echoes.Count > 0 || dto.Digested.Count > 0 || dto.LockedActiveSlots.Count > 0)
                {
                    Plugin.Log.LogInfo(
                        $"[VikingNutrition] SaveToCustomData: {dto.Echoes.Count} nourishment(s), {dto.Digested.Count} digested dish(es), {dto.LockedActiveSlots.Count} locked slot(s) ({json.Length} chars).");
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[VikingNutrition] Failed to persist nutrition state: {ex.Message}");
            }
        }

        private static void LoadFromCustomData(Player player, PlayerNutritionState state)
        {
            state.IsLoadedFromCustomData = true;
            state.Echoes.Clear();
            state.DigestedCounts.Clear();
            state.ActiveSlots.Clear();

            if (player?.m_customData == null) return;
            if (!player.m_customData.TryGetValue(CustomDataKey, out string json) || string.IsNullOrWhiteSpace(json))
            {
                Plugin.Log.LogInfo($"[VikingNutrition] LoadFromCustomData: no '{CustomDataKey}' entry found in m_customData (m_customData.Count={player.m_customData.Count}).");
                return;
            }

            try
            {
                var dto = JsonConvert.DeserializeObject<PersistedNutritionData>(json);
                if (dto == null) return;

                if (dto.Echoes != null)
                {
                    for (int i = 0; i < dto.Echoes.Count; i++)
                    {
                        var rec = dto.Echoes[i];
                        if (rec == null || string.IsNullOrEmpty(rec.Prefab) || rec.Remaining <= 0.1f || rec.MaxDuration <= 0.1f)
                            continue;

                        CharacterStatType? sigStat = null;
                        if (!string.IsNullOrEmpty(rec.SigStat) &&
                            Enum.TryParse(rec.SigStat, ignoreCase: true, out CharacterStatType parsed) &&
                            NutritionStatHelper.IsAllowedSignatureStat(parsed))
                        {
                            sigStat = parsed;
                        }

                        state.Echoes[rec.Prefab] = new LongTermEchoEntry(
                            rec.Prefab,
                            Mathf.Clamp(rec.Remaining, 0f, rec.MaxDuration),
                            rec.MaxDuration,
                            Mathf.Max(0f, rec.BaseHp),
                            Mathf.Max(0f, rec.BaseStam),
                            Mathf.Max(0f, rec.BaseEitr),
                            sigStat,
                            rec.BaseSigVal,
                            Mathf.Clamp(rec.Strength, 0f, 1f));
                    }
                }

                if (dto.Digested != null)
                {
                    for (int i = 0; i < dto.Digested.Count; i++)
                    {
                        var rec = dto.Digested[i];
                        if (rec == null || string.IsNullOrEmpty(rec.Prefab) || rec.Count <= 0) continue;
                        state.DigestedCounts[rec.Prefab] = rec.Count;
                    }
                }

                if (dto.LockedActiveSlots != null)
                {
                    var activeFoods = player.GetFoods();
                    for (int i = 0; i < dto.LockedActiveSlots.Count; i++)
                    {
                        string prefab = dto.LockedActiveSlots[i];
                        if (string.IsNullOrEmpty(prefab)) continue;

                        float curTime = 0f;
                        ItemDrop.ItemData? matchedItem = null;
                        if (activeFoods != null)
                        {
                            for (int f = 0; f < activeFoods.Count; f++)
                            {
                                if (string.Equals(FoodCatalog.ResolvePrefabName(activeFoods[f]), prefab, StringComparison.OrdinalIgnoreCase))
                                {
                                    curTime = activeFoods[f].m_time;
                                    matchedItem = activeFoods[f].m_item;
                                    break;
                                }
                            }
                        }

                        var profile = matchedItem != null ? FoodCatalog.GetOrClassify(matchedItem) : null;
                        bool expectsEcho = ModConfig.EnableLongHorizonEchoes.Value &&
                                           profile != null &&
                                           FoodCatalog.GetEffectiveLongTermStrength(profile) > 0.0001f;
                        bool echoLocked = !expectsEcho || state.Echoes.ContainsKey(prefab);

                        state.ActiveSlots[prefab] = new ActiveSlotTrack(prefab, echoLocked: echoLocked, lastObservedTime: curTime);
                    }
                }

                state.ModifiersDirty = true;

                int unlockedCount = AchievementManager.GetUnlockedCount(player);
                Plugin.Log.LogInfo(
                    $"[VikingNutrition] LoadFromCustomData: {state.Echoes.Count} nourishment(s), {state.DigestedCounts.Count} digested dish(es), {state.ActiveSlots.Count} locked slot(s), {unlockedCount} achievement(s) ({json.Length} chars).");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[VikingNutrition] Failed to load persisted nutrition state: {ex.Message}");
            }
        }

        private static string LocalizeFoodName(string? rawName, string fallbackPrefab)
        {
            if (string.IsNullOrEmpty(rawName)) return HumanizePrefabName(fallbackPrefab);
            if (rawName!.StartsWith("$", StringComparison.Ordinal) && Localization.instance != null)
            {
                string localized = Localization.instance.Localize(rawName);
                if (!string.IsNullOrEmpty(localized) && !localized.StartsWith("[", StringComparison.Ordinal))
                {
                    return localized;
                }
            }
            return rawName;
        }

        private static string HumanizePrefabName(string prefabName)
        {
            if (string.IsNullOrEmpty(prefabName)) return string.Empty;
            var chars = new List<char>(prefabName.Length + 6);
            for (int i = 0; i < prefabName.Length; i++)
            {
                char c = prefabName[i];
                if (i > 0 && char.IsUpper(c) && !char.IsUpper(prefabName[i - 1]) && prefabName[i - 1] != ' ')
                {
                    chars.Add(' ');
                }
                chars.Add(c == '_' ? ' ' : c);
            }
            return new string(chars.ToArray());
        }

        private static Action<Player, float, bool>? CreateSetMaxEitrDelegate()
        {
            try
            {
                var mi = AccessTools.DeclaredMethod(typeof(Player), "SetMaxEitr", new[] { typeof(float), typeof(bool) });
                if (mi != null)
                {
                    return AccessTools.MethodDelegate<Action<Player, float, bool>>(mi);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[VikingNutrition] Could not bind Player.SetMaxEitr delegate: {ex.Message}");
            }
            return null;
        }

        private static readonly IReadOnlyDictionary<string, int> EmptyIntDict =
            new Dictionary<string, int>(0);
    }
}
