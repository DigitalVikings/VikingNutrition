using System;
using System.Collections.Generic;
using UnityEngine;
using VikingLib.Stats;
using VikingNutrition.Configuration;
using VikingNutrition.Data;

namespace VikingNutrition.Core
{
    /// <summary>
    /// Read-only snapshot of an active meal slot on the player, consumed by UI panels and tooltips.
    /// </summary>
    public sealed class ActiveMealSnapshot
    {
        public string PrefabName { get; }
        public string DisplayName { get; }
        public Sprite? Icon { get; }
        public float TimeRemaining { get; }
        public float BurnTime { get; }
        public bool IsEchoLocked { get; }
        public float EffectiveHealth { get; }
        public float EffectiveStamina { get; }
        public float EffectiveEitr { get; }
        public float LiveFadeRatio { get; }
        public CharacterStatType? SignatureStat { get; }
        public float BaseSignatureValue { get; }
        public float LiveSignatureValue { get; }
        public FoodProfile Profile { get; }

        /// <summary>
        /// Progress toward the digestion gate (0.0 freshly eaten -> 1.0 gate reached/locked).
        /// </summary>
        public float DigestionGateProgress
        {
            get
            {
                if (IsEchoLocked) return 1f;
                if (BurnTime <= 0.001f) return 1f;
                float gate = Mathf.Clamp(ModConfig.DigestionGatePercent.Value, 0.05f, 0.95f);
                float elapsedFrac = Mathf.Clamp01(1f - (TimeRemaining / BurnTime));
                float requiredElapsed = Mathf.Max(0.05f, 1f - gate);
                return Mathf.Clamp01(elapsedFrac / requiredElapsed);
            }
        }

        public ActiveMealSnapshot(
            string prefabName,
            string displayName,
            Sprite? icon,
            float timeRemaining,
            float burnTime,
            bool isEchoLocked,
            float effectiveHealth,
            float effectiveStamina,
            float effectiveEitr,
            float liveFadeRatio,
            CharacterStatType? signatureStat,
            float baseSignatureValue,
            float liveSignatureValue,
            FoodProfile profile)
        {
            PrefabName = prefabName;
            DisplayName = displayName;
            Icon = icon;
            TimeRemaining = timeRemaining;
            BurnTime = burnTime;
            IsEchoLocked = isEchoLocked;
            EffectiveHealth = effectiveHealth;
            EffectiveStamina = effectiveStamina;
            EffectiveEitr = effectiveEitr;
            LiveFadeRatio = liveFadeRatio;
            SignatureStat = signatureStat;
            BaseSignatureValue = baseSignatureValue;
            LiveSignatureValue = liveSignatureValue;
            Profile = profile;
        }
    }

    /// <summary>
    /// Represents a single unique Long-Horizon Food Echo slowly decaying on a player.
    /// </summary>
    public sealed class LongTermEchoEntry
    {
        public string PrefabName { get; }
        public float RemainingTime { get; internal set; }
        public float MaxDuration { get; internal set; }
        public float EffectiveBaseHealth { get; internal set; }
        public float EffectiveBaseStamina { get; internal set; }
        public float EffectiveBaseEitr { get; internal set; }
        public CharacterStatType? SignatureStat { get; internal set; }
        public float BaseSignatureValue { get; internal set; }
        public float LongTermStrength { get; internal set; }

        /// <summary>
        /// Fraction of duration remaining (0..1).
        /// </summary>
        public float TimeRatio => MaxDuration > 0.001f ? Mathf.Clamp01(RemainingTime / MaxDuration) : 0f;

        /// <summary>
        /// Current decay factor applying the configured uniform falloff exponent:
        /// <c>Pow(Clamp01(Remaining / Max), EchoFalloffExponent)</c> (1.0 when exponent &lt;= 0).
        /// </summary>
        public float CurrentFactor
        {
            get
            {
                if (RemainingTime <= 0f || MaxDuration <= 0.001f) return 0f;
                float ratio = Mathf.Clamp01(RemainingTime / MaxDuration);
                float exp = ModConfig.EchoFalloffExponent != null ? ModConfig.EchoFalloffExponent.Value : 0.30f;
                return exp <= 0.0001f ? 1f : Mathf.Pow(ratio, exp);
            }
        }

        public float LiveHealth => EffectiveBaseHealth * LongTermStrength * CurrentFactor;
        public float LiveStamina => EffectiveBaseStamina * LongTermStrength * CurrentFactor;
        public float LiveEitr => EffectiveBaseEitr * LongTermStrength * CurrentFactor;
        public float LiveSignatureValue => SignatureStat.HasValue
            ? BaseSignatureValue * LongTermStrength * CurrentFactor
            : 0f;

        public LongTermEchoEntry(
            string prefabName,
            float remainingTime,
            float maxDuration,
            float effectiveBaseHealth,
            float effectiveBaseStamina,
            float effectiveBaseEitr,
            CharacterStatType? signatureStat,
            float baseSignatureValue,
            float longTermStrength)
        {
            PrefabName = prefabName;
            RemainingTime = remainingTime;
            MaxDuration = maxDuration;
            EffectiveBaseHealth = effectiveBaseHealth;
            EffectiveBaseStamina = effectiveBaseStamina;
            EffectiveBaseEitr = effectiveBaseEitr;
            SignatureStat = signatureStat;
            BaseSignatureValue = baseSignatureValue;
            LongTermStrength = longTermStrength;
        }
    }

    /// <summary>
    /// Internal per-active-slot digestion tracking record.
    /// </summary>
    internal sealed class ActiveSlotTrack
    {
        public string PrefabName;
        public bool EchoLocked;
        public float LastObservedTime;

        public ActiveSlotTrack(string prefabName, bool echoLocked, float lastObservedTime)
        {
            PrefabName = prefabName;
            EchoLocked = echoLocked;
            LastObservedTime = lastObservedTime;
        }
    }

    /// <summary>
    /// Per-player runtime state managed by <see cref="NutritionManager"/>.
    /// </summary>
    internal sealed class PlayerNutritionState
    {
        public readonly Dictionary<string, ActiveSlotTrack> ActiveSlots = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, LongTermEchoEntry> Echoes = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, int> DigestedCounts = new(StringComparer.OrdinalIgnoreCase);

        public bool IsLoadedFromCustomData;
        public bool ModifiersDirty = true;
        public bool PersistenceDirty;
        public float ModifierSyncAccumulator;
        public float PersistenceSaveAccumulator;
    }

    // =========================================================================
    // Unity JsonUtility-Compatible Persistence DTOs (Stored in m_customData)
    // =========================================================================

    [Serializable]
    public sealed class PersistedNutritionData
    {
        public int Version = 1;
        public List<PersistedEchoRecord> Echoes = new();
        public List<PersistedDigestedCount> Digested = new();
        public List<string> LockedActiveSlots = new();
    }

    [Serializable]
    public sealed class PersistedEchoRecord
    {
        public string Prefab = string.Empty;
        public float Remaining;
        public float MaxDuration;
        public float BaseHp;
        public float BaseStam;
        public float BaseEitr;
        public string SigStat = string.Empty;
        public float BaseSigVal;
        public float Strength;
    }

    [Serializable]
    public sealed class PersistedDigestedCount
    {
        public string Prefab = string.Empty;
        public int Count;
    }
}
