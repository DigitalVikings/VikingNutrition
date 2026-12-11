using System;
using System.Collections.Generic;
using UnityEngine;
using VikingLib.Stats;
using VikingNutrition.Configuration;

namespace VikingNutrition.Data
{
    /// <summary>
    /// Curated registry of all 97 vanilla, Bog Witch Feast, and Deep North foods,
    /// combined with automatic modded-food classification and <c>VikingNutrition_Overrides.json</c> overrides.
    /// </summary>
    public static class FoodCatalog
    {
        private static readonly Dictionary<string, FoodProfile> _profiles = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _sharedNameToPrefab = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, FoodOverrideStore.FoodOverrideEntry> _overrideEntries = new(StringComparer.OrdinalIgnoreCase);

        private static bool _initialized;

        /// <summary>
        /// Total registered food profiles (curated + auto-classified modded items).
        /// </summary>
        public static int Count => _profiles.Count;

        /// <summary>
        /// Initializes the curated 97-food catalog and loads user overrides from disk.
        /// Safe to call multiple times (idempotent).
        /// </summary>
        public static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            _profiles.Clear();
            _overrideEntries.Clear();

            PopulateCuratedCatalog();
            LoadAndApplyOverrides();

            if (ModConfig.EnableDebugLogging != null && ModConfig.EnableDebugLogging.Value)
            {
                Plugin.Log.LogInfo($"[VikingNutrition] Initialized curated catalog with {_profiles.Count} foods and {_overrideEntries.Count} JSON overrides.");
            }
        }

        /// <summary>
        /// Reloads <c>VikingNutrition_Overrides.json</c> and re-applies overrides onto curated &amp; known profiles.
        /// </summary>
        public static void ReloadOverrides()
        {
            _profiles.Clear();
            _overrideEntries.Clear();
            PopulateCuratedCatalog();
            LoadAndApplyOverrides();

            if (ObjectDB.instance != null)
            {
                ScanObjectDB(ObjectDB.instance);
            }
        }

        /// <summary>
        /// Scans <see cref="ObjectDB"/> for all edible foods (including Bog Witch Feasts and third-party modded foods),
        /// populating the shared-name lookup map and auto-classifying any uncurated modded foods.
        /// </summary>
        public static void ScanObjectDB(ObjectDB? db)
        {
            if (!_initialized) Initialize();
            if (db == null || db.m_items == null) return;

            int autoClassifiedCount = 0;

            for (int i = 0; i < db.m_items.Count; i++)
            {
                var prefab = db.m_items[i];
                if (prefab == null) continue;

                var itemDrop = prefab.GetComponent<ItemDrop>();
                if (itemDrop?.m_itemData?.m_shared == null) continue;

                var shared = itemDrop.m_itemData.m_shared;
                if (!IsEdibleFood(shared)) continue;

                string prefabName = StripCloneSuffix(prefab.name);
                if (string.IsNullOrEmpty(prefabName)) continue;

                if (!string.IsNullOrEmpty(shared.m_name))
                {
                    _sharedNameToPrefab[shared.m_name] = prefabName;
                }

                if (!_profiles.ContainsKey(prefabName))
                {
                    var profile = AutoClassify(prefabName, shared);
                    if (_overrideEntries.TryGetValue(prefabName, out var ov))
                    {
                        profile = FoodOverrideStore.ApplyOverride(profile, ov);
                    }
                    _profiles[prefabName] = profile;
                    autoClassifiedCount++;
                }
            }

            // Also ensure Feast pieces (which may live on ZNetScene rather than ObjectDB.m_items) have their shared names mapped
            RegisterKnownFeastSharedNames();

            if (autoClassifiedCount > 0 && ModConfig.EnableDebugLogging != null && ModConfig.EnableDebugLogging.Value)
            {
                Plugin.Log.LogInfo($"[VikingNutrition] Auto-classified {autoClassifiedCount} modded food item(s) from ObjectDB.");
            }
        }

        /// <summary>
        /// Returns true if the shared item data represents an edible food with positive HP, Stamina, or Eitr.
        /// </summary>
        public static bool IsEdibleFood(ItemDrop.ItemData.SharedData? shared)
        {
            if (shared == null) return false;
            return shared.m_food > 0f || shared.m_foodStamina > 0f || shared.m_foodEitr > 0f;
        }

        /// <summary>
        /// Resolves a clean prefab name for any <see cref="ItemDrop.ItemData"/>, safely handling
        /// crafting previews, Feast appended tooltips, and cloned GameObjects.
        /// </summary>
        public static string ResolvePrefabName(ItemDrop.ItemData? item)
        {
            if (item == null) return string.Empty;

            if (item.m_dropPrefab != null && !string.IsNullOrEmpty(item.m_dropPrefab.name))
            {
                return StripCloneSuffix(item.m_dropPrefab.name);
            }

            var sharedName = item.m_shared?.m_name;
            if (!string.IsNullOrEmpty(sharedName) && _sharedNameToPrefab.TryGetValue(sharedName!, out var mapped))
            {
                return mapped;
            }

            return string.Empty;
        }

        /// <summary>
        /// Resolves a clean prefab name for an active <see cref="Player.Food"/> entry.
        /// </summary>
        public static string ResolvePrefabName(Player.Food? food)
        {
            if (food == null) return string.Empty;
            if (!string.IsNullOrEmpty(food.m_name))
            {
                return StripCloneSuffix(food.m_name);
            }
            return ResolvePrefabName(food.m_item);
        }

        /// <summary>
        /// Looks up a profile by prefab name.
        /// </summary>
        public static bool TryGetProfile(string? prefabName, out FoodProfile profile)
        {
            if (!_initialized) Initialize();

            if (!string.IsNullOrEmpty(prefabName) && _profiles.TryGetValue(StripCloneSuffix(prefabName!), out var found))
            {
                profile = found;
                return true;
            }

            profile = null!;
            return false;
        }

        /// <summary>
        /// Retrieves the profile for <paramref name="item"/>, auto-classifying on demand if it is an unseen modded food.
        /// Returns null for non-food items.
        /// </summary>
        public static FoodProfile? GetOrClassify(ItemDrop.ItemData? item)
        {
            if (!_initialized) Initialize();
            var shared = item?.m_shared;
            if (!IsEdibleFood(shared)) return null;

            string prefabName = ResolvePrefabName(item);
            if (string.IsNullOrEmpty(prefabName))
            {
                // Fallback synthetic key if neither m_dropPrefab nor shared name mapping exists yet
                prefabName = shared!.m_name ?? "UnknownFood";
            }

            if (_profiles.TryGetValue(prefabName, out var existing))
            {
                return existing;
            }

            var profile = AutoClassify(prefabName, shared!);
            if (_overrideEntries.TryGetValue(prefabName, out var ov))
            {
                profile = FoodOverrideStore.ApplyOverride(profile, ov);
            }
            _profiles[prefabName] = profile;

            if (!string.IsNullOrEmpty(shared!.m_name))
            {
                _sharedNameToPrefab[shared.m_name] = prefabName;
            }

            return profile;
        }

        /// <summary>
        /// Returns a read-only view of all currently registered food profiles.
        /// </summary>
        public static IReadOnlyDictionary<string, FoodProfile> GetAllProfiles()
        {
            if (!_initialized) Initialize();
            return _profiles;
        }

        /// <summary>
        /// Computes the effective base stat multiplier for <paramref name="profile"/> respecting
        /// per-item overrides, Jerky exception, and biome tier configuration.
        /// </summary>
        public static float GetEffectiveBaseMultiplier(FoodProfile? profile)
        {
            if (profile == null) return 1.0f;
            if (ModConfig.Enabled == null || !ModConfig.Enabled.Value) return 1.0f;
            if (ModConfig.EnableBiomeTrim == null || !ModConfig.EnableBiomeTrim.Value) return 1.0f;

            if (profile.BaseMultiplierOverride.HasValue)
            {
                return Mathf.Max(0.10f, profile.BaseMultiplierOverride.Value);
            }

            if (profile.IsJerky)
            {
                return Mathf.Max(0.10f, ModConfig.JerkyBaseMultiplier.Value);
            }

            return Mathf.Max(0.10f, ModConfig.GetBiomeMultiplier(profile.Biome));
        }

        /// <summary>
        /// Computes the effective Long-Horizon Echo strength fraction for <paramref name="profile"/>.
        /// Returns 0 for trivial raw snacks or when echoes are disabled.
        /// Scales non-zero item strengths proportionally with <see cref="ModConfig.DefaultEchoStrength"/> / 0.10f.
        /// </summary>
        public static float GetEffectiveLongTermStrength(FoodProfile? profile)
        {
            if (profile == null || profile.LongTermStrength <= 0.0001f) return 0f;
            if (ModConfig.EnableLongHorizonEchoes == null || !ModConfig.EnableLongHorizonEchoes.Value) return 0f;

            float globalDefault = ModConfig.DefaultEchoStrength != null ? ModConfig.DefaultEchoStrength.Value : 0.10f;
            if (globalDefault <= 0.0001f) return 0f;

            // Keep 0.10 baseline -> 1.0x ratio so Feasts (0.13) and Jerky (0.02) scale smoothly with server config
            float ratio = globalDefault / 0.10f;
            return Mathf.Clamp(profile.LongTermStrength * ratio, 0f, 1.0f);
        }

        /// <summary>
        /// Computes the effective Long-Horizon Echo max duration in seconds for a meal with vanilla burn time <paramref name="baseBurnTime"/>.
        /// </summary>
        public static float GetEffectiveEchoDuration(FoodProfile? profile, float baseBurnTime)
        {
            if (baseBurnTime <= 0.001f) return 0f;
            float globalMult = ModConfig.DefaultEchoDurationMultiplier != null ? ModConfig.DefaultEchoDurationMultiplier.Value : 8.0f;
            float itemMult = profile != null ? profile.LongTermDurationMultiplier : 1.0f;
            return baseBurnTime * Mathf.Max(0.5f, globalMult * itemMult);
        }

        /// <summary>
        /// Computes the effective base signature stat magnitude (at 100% active fullness) respecting global scale config.
        /// </summary>
        public static float GetEffectiveSignatureValue(FoodProfile? profile)
        {
            if (profile == null || !profile.SignatureStat.HasValue) return 0f;
            if (ModConfig.EnableSignatureStats == null || !ModConfig.EnableSignatureStats.Value) return 0f;
            float scale = ModConfig.SignatureStatScale != null ? ModConfig.SignatureStatScale.Value : 1.0f;
            return profile.SignatureValue * Mathf.Max(0f, scale);
        }

        private static string StripCloneSuffix(string name)
        {
            const string cloneTag = "(Clone)";
            if (name.EndsWith(cloneTag, StringComparison.Ordinal))
            {
                return name.Substring(0, name.Length - cloneTag.Length).Trim();
            }
            return name.Trim();
        }

        private static void LoadAndApplyOverrides()
        {
            var list = FoodOverrideStore.LoadOverrides();
            for (int i = 0; i < list.Count; i++)
            {
                var entry = list[i];
                string key = entry.PrefabName.Trim();
                _overrideEntries[key] = entry;

                if (_profiles.TryGetValue(key, out var existing))
                {
                    _profiles[key] = FoodOverrideStore.ApplyOverride(existing, entry);
                }
            }
        }

        private static void RegisterKnownFeastSharedNames()
        {
            _sharedNameToPrefab["$item_feastmeadows"] = "FeastMeadows";
            _sharedNameToPrefab["$item_feastblackforest"] = "FeastBlackforest";
            _sharedNameToPrefab["$item_feastoceans"] = "FeastOceans";
            _sharedNameToPrefab["$item_feastswamps"] = "FeastSwamps";
            _sharedNameToPrefab["$item_feastmountains"] = "FeastMountains";
            _sharedNameToPrefab["$item_feastplains"] = "FeastPlains";
            _sharedNameToPrefab["$item_feastmistlands"] = "FeastMistlands";
            _sharedNameToPrefab["$item_feastashlands"] = "FeastAshlands";
            _sharedNameToPrefab["$item_feastdeepnorth"] = "FeastDeepNorth";
        }

        // =========================================================================
        // MODDED FOOD AUTO-CLASSIFIER
        // =========================================================================

        private static FoodProfile AutoClassify(string prefabName, ItemDrop.ItemData.SharedData shared)
        {
            float hp = Mathf.Max(0f, shared.m_food);
            float stam = Mathf.Max(0f, shared.m_foodStamina);
            float eitr = Mathf.Max(0f, shared.m_foodEitr);
            float totalPool = hp + stam + eitr;
            float burnTime = Mathf.Max(0f, shared.m_foodBurnTime);
            string lower = prefabName.ToLowerInvariant();

            // 1. Infer Biome Tier from total vanilla pool (matches VALHEIM_BALANCE_BENCHMARKS curve)
            FoodBiomeTier biome = totalPool switch
            {
                <= 48f => FoodBiomeTier.Meadows,
                <= 64f => FoodBiomeTier.BlackForest,
                <= 76f => FoodBiomeTier.Swamp,
                <= 90f => FoodBiomeTier.Mountain,
                <= 104f => FoodBiomeTier.Plains,
                <= 124f => FoodBiomeTier.Mistlands,
                <= 142f => FoodBiomeTier.Ashlands,
                _ => FoodBiomeTier.DeepNorth
            };

            // 2. Infer Categories via name & stat heuristics
            FoodCategoryFlags cats = FoodCategoryFlags.None;
            if (lower.Contains("feast") || lower.Contains("banquet") || burnTime >= 2700f)
                cats |= FoodCategoryFlags.Feast;
            if (lower.Contains("jerky") || lower.Contains("ration") || lower.Contains("pemmican"))
                cats |= FoodCategoryFlags.Jerky | FoodCategoryFlags.Meat;
            if (lower.Contains("fish") || lower.Contains("serpent") || lower.Contains("salmon") || lower.Contains("cod") || lower.Contains("tuna") || lower.Contains("sushi"))
                cats |= FoodCategoryFlags.Fish;
            if (lower.Contains("soup") || lower.Contains("stew") || lower.Contains("broth") || lower.Contains("porridge") || lower.Contains("chowder") || lower.Contains("sauce"))
                cats |= FoodCategoryFlags.SoupStew;
            if (lower.Contains("pie") || lower.Contains("bread") || lower.Contains("cake") || lower.Contains("bun") || lower.Contains("tart") || lower.Contains("wrap") || lower.Contains("baked") || lower.Contains("pancake") || lower.Contains("omelette"))
                cats |= FoodCategoryFlags.Baked;
            if (lower.Contains("jam") || lower.Contains("honey") || lower.Contains("berry") || lower.Contains("sweet") || lower.Contains("smoothie") || lower.Contains("shake") || lower.Contains("candy") || lower.Contains("marmalade") || lower.Contains("cream") || lower.Contains("jelly"))
                cats |= FoodCategoryFlags.Sweet;
            if (lower.Contains("meat") || lower.Contains("steak") || lower.Contains("sausage") || lower.Contains("skewer") || lower.Contains("roast") || lower.Contains("kebab") || lower.Contains("boar") || lower.Contains("deer") || lower.Contains("wolf") || lower.Contains("lox") || lower.Contains("chicken") || lower.Contains("hare") || lower.Contains("bear") || lower.Contains("moose"))
                cats |= FoodCategoryFlags.Meat;
            if (eitr >= 15f)
                cats |= FoodCategoryFlags.Eitr;

            bool looksRawSnack =
                (burnTime <= 900f && shared.m_foodRegen <= 1f && totalPool <= 65f && (cats & (FoodCategoryFlags.Feast | FoodCategoryFlags.Baked | FoodCategoryFlags.SoupStew | FoodCategoryFlags.Jerky)) == 0)
                || lower.StartsWith("raw")
                || (lower.Contains("berry") && !lower.Contains("jam") && !lower.Contains("pie") && !lower.Contains("broth") && !lower.Contains("smoothie") && !lower.Contains("dricka") && !lower.Contains("cake"))
                || (lower.Contains("mushroom") && !lower.Contains("soup") && !lower.Contains("omelette") && !lower.Contains("stuffed") && !lower.Contains("shake") && !lower.Contains("stew"));

            if (looksRawSnack)
            {
                cats |= FoodCategoryFlags.Raw;
                return new FoodProfile(
                    prefabName,
                    biome,
                    cats,
                    signatureStat: null,
                    signatureValue: 0f,
                    longTermStrength: 0f,
                    longTermDurationMultiplier: 1.0f,
                    isAutoClassified: true);
            }

            // 3. Assign 1 grounded signature stat based on category / primary pool
            CharacterStatType sigStat;
            if ((cats & FoodCategoryFlags.Eitr) != 0)
            {
                sigStat = eitr >= hp ? CharacterStatType.DamageMagic : CharacterStatType.EitrRegen;
            }
            else if ((cats & FoodCategoryFlags.Fish) != 0)
            {
                sigStat = CharacterStatType.SwimSpeed;
            }
            else if ((cats & FoodCategoryFlags.Jerky) != 0)
            {
                sigStat = CharacterStatType.SprintEfficiency;
            }
            else if ((cats & FoodCategoryFlags.Feast) != 0)
            {
                sigStat = CharacterStatType.DamageAgainstBosses;
            }
            else if ((cats & FoodCategoryFlags.Sweet) != 0)
            {
                sigStat = CharacterStatType.StaminaRegen;
            }
            else if ((cats & FoodCategoryFlags.SoupStew) != 0)
            {
                sigStat = hp >= stam ? CharacterStatType.HealthRegen : CharacterStatType.SprintEfficiency;
            }
            else if (hp > stam * 1.25f)
            {
                sigStat = (cats & FoodCategoryFlags.Baked) != 0
                    ? CharacterStatType.BodyArmor
                    : CharacterStatType.DamageMelee;
            }
            else if (stam > hp * 1.25f)
            {
                sigStat = (cats & FoodCategoryFlags.Baked) != 0
                    ? CharacterStatType.RunSpeed
                    : CharacterStatType.AttackSpeed;
            }
            else
            {
                sigStat = CharacterStatType.StaminaRegen;
            }

            // 4. Magnitude smoothly proportional to effective trimmed pool
            float biomeMult = biome switch
            {
                FoodBiomeTier.Meadows => 0.85f,
                FoodBiomeTier.BlackForest or FoodBiomeTier.Ocean => 0.82f,
                FoodBiomeTier.Swamp => 0.79f,
                FoodBiomeTier.Mountain => 0.75f,
                FoodBiomeTier.Plains => 0.71f,
                FoodBiomeTier.Mistlands => 0.67f,
                FoodBiomeTier.Ashlands => 0.63f,
                _ => 0.60f
            };
            float effPool = totalPool * biomeMult;
            float tierProgress = Mathf.Clamp01((effPool - 25f) / 75f); // 0 at Meadows -> 1 at Deep North

            float sigVal = sigStat switch
            {
                CharacterStatType.BodyArmor => Mathf.Lerp(1.5f, 4.5f, tierProgress),
                CharacterStatType.HealthRegen => Mathf.Lerp(0.10f, 0.35f, tierProgress),
                CharacterStatType.ResistancePhysical or
                CharacterStatType.ResistanceElemental or
                CharacterStatType.ResistancePoison => Mathf.Lerp(0.03f, 0.07f, tierProgress),
                _ => Mathf.Lerp(0.03f, 0.075f, tierProgress)
            };

            // Round to crisp 0.5% / 0.5 armor / 0.05 HP/s increments
            sigVal = sigStat switch
            {
                CharacterStatType.BodyArmor => Mathf.Round(sigVal * 2f) / 2f,
                CharacterStatType.HealthRegen => Mathf.Round(sigVal * 20f) / 20f,
                _ => Mathf.Round(sigVal * 200f) / 200f
            };

            float ltStrength = (cats & FoodCategoryFlags.Feast) != 0
                ? 0.13f
                : ((cats & FoodCategoryFlags.Jerky) != 0 ? 0.02f : 0.10f);

            return new FoodProfile(
                prefabName,
                biome,
                cats,
                sigStat,
                sigVal,
                ltStrength,
                longTermDurationMultiplier: 1.0f,
                isAutoClassified: true);
        }

        // =========================================================================
        // CURATED 97-FOOD CATALOG (88 Vanilla/Deep North + 9 Bog Witch Feasts)
        // =========================================================================

        private static void Add(
            string prefab,
            FoodBiomeTier biome,
            FoodCategoryFlags cats,
            CharacterStatType? sigStat,
            float sigVal,
            float ltStrength = 0.10f,
            float ltDurMult = 1.0f)
        {
            _profiles[prefab] = new FoodProfile(prefab, biome, cats, sigStat, sigVal, ltStrength, ltDurMult);
        }

        private static void PopulateCuratedCatalog()
        {
            // -----------------------------------------------------------------
            // 1. MEADOWS (9 items)
            // -----------------------------------------------------------------
            Add("Raspberry",        FoodBiomeTier.Meadows, FoodCategoryFlags.Raw | FoodCategoryFlags.Sweet, null, 0f, 0f);
            Add("Mushroom",         FoodBiomeTier.Meadows, FoodCategoryFlags.Raw, null, 0f, 0f);
            Add("Honey",            FoodBiomeTier.Meadows, FoodCategoryFlags.Raw | FoodCategoryFlags.Sweet, null, 0f, 0f);
            Add("NeckTailGrilled",  FoodBiomeTier.Meadows, FoodCategoryFlags.Meat, CharacterStatType.SwimSpeed, 0.035f);
            Add("CookedMeat",       FoodBiomeTier.Meadows, FoodCategoryFlags.Meat, CharacterStatType.DamageMelee, 0.025f);
            Add("CookedDeerMeat",   FoodBiomeTier.Meadows, FoodCategoryFlags.Meat, CharacterStatType.RunSpeed, 0.030f);
            Add("CookedEgg",        FoodBiomeTier.Meadows, FoodCategoryFlags.Meat, CharacterStatType.HealthRegen, 0.10f);
            Add("BoarJerky",        FoodBiomeTier.Meadows, FoodCategoryFlags.Jerky | FoodCategoryFlags.Meat, CharacterStatType.SprintEfficiency, 0.035f, ltStrength: 0.02f);
            Add("FeastMeadows",     FoodBiomeTier.Meadows, FoodCategoryFlags.Feast | FoodCategoryFlags.Meat | FoodCategoryFlags.Sweet, CharacterStatType.ToolStaminaEfficiency, 0.050f, ltStrength: 0.13f);

            // -----------------------------------------------------------------
            // 2. BLACK FOREST (12 items)
            // -----------------------------------------------------------------
            Add("Blueberries",      FoodBiomeTier.BlackForest, FoodCategoryFlags.Raw | FoodCategoryFlags.Sweet, null, 0f, 0f);
            Add("MushroomYellow",   FoodBiomeTier.BlackForest, FoodCategoryFlags.Raw, null, 0f, 0f);
            Add("MushroomBlue",     FoodBiomeTier.BlackForest, FoodCategoryFlags.Raw, null, 0f, 0f);
            Add("Carrot",           FoodBiomeTier.BlackForest, FoodCategoryFlags.Raw, null, 0f, 0f);
            Add("CookedBjornMeat",  FoodBiomeTier.BlackForest, FoodCategoryFlags.Meat, CharacterStatType.StaggerDamage, 0.040f);
            Add("PulledBear",       FoodBiomeTier.BlackForest, FoodCategoryFlags.Meat, CharacterStatType.BodyArmor, 2.0f);
            Add("MinceMeatSauce",   FoodBiomeTier.BlackForest, FoodCategoryFlags.Meat | FoodCategoryFlags.SoupStew, CharacterStatType.DamageMelee, 0.035f);
            Add("QueensJam",        FoodBiomeTier.BlackForest, FoodCategoryFlags.Sweet, CharacterStatType.StaminaRegen, 0.040f);
            Add("CarrotSoup",       FoodBiomeTier.BlackForest, FoodCategoryFlags.SoupStew, CharacterStatType.SprintEfficiency, 0.045f);
            Add("FishCooked",       FoodBiomeTier.BlackForest, FoodCategoryFlags.Fish, CharacterStatType.SwimSpeed, 0.045f);
            Add("DeerStew",         FoodBiomeTier.BlackForest, FoodCategoryFlags.Meat | FoodCategoryFlags.SoupStew, CharacterStatType.HealthRegen, 0.15f);
            Add("FeastBlackforest", FoodBiomeTier.BlackForest, FoodCategoryFlags.Feast | FoodCategoryFlags.Meat | FoodCategoryFlags.SoupStew, CharacterStatType.ResistancePhysical, 0.040f, ltStrength: 0.13f);

            // -----------------------------------------------------------------
            // 3. OCEAN (3 items)
            // -----------------------------------------------------------------
            Add("SerpentMeatCooked", FoodBiomeTier.Ocean, FoodCategoryFlags.Fish | FoodCategoryFlags.Meat, CharacterStatType.SwimSpeed, 0.060f);
            Add("SerpentStew",       FoodBiomeTier.Ocean, FoodCategoryFlags.Fish | FoodCategoryFlags.SoupStew, CharacterStatType.DamageAgainstBosses, 0.065f);
            Add("FeastOceans",       FoodBiomeTier.Ocean, FoodCategoryFlags.Feast | FoodCategoryFlags.Fish, CharacterStatType.SwimSpeed, 0.070f, ltStrength: 0.13f);

            // -----------------------------------------------------------------
            // 4. SWAMP (5 items)
            // -----------------------------------------------------------------
            Add("ShocklateSmoothie", FoodBiomeTier.Swamp, FoodCategoryFlags.Sweet, CharacterStatType.RunSpeed, 0.045f);
            Add("BlackSoup",         FoodBiomeTier.Swamp, FoodCategoryFlags.Meat | FoodCategoryFlags.SoupStew, CharacterStatType.ResistancePoison, 0.050f);
            Add("TurnipStew",        FoodBiomeTier.Swamp, FoodCategoryFlags.Meat | FoodCategoryFlags.SoupStew, CharacterStatType.ToolStaminaEfficiency, 0.055f);
            Add("Sausages",          FoodBiomeTier.Swamp, FoodCategoryFlags.Meat, CharacterStatType.DamageMelee, 0.045f);
            Add("FeastSwamps",       FoodBiomeTier.Swamp, FoodCategoryFlags.Feast | FoodCategoryFlags.Meat | FoodCategoryFlags.SoupStew, CharacterStatType.ResistancePoison, 0.065f, ltStrength: 0.13f);

            // -----------------------------------------------------------------
            // 5. MOUNTAIN (8 items)
            // -----------------------------------------------------------------
            Add("Onion",            FoodBiomeTier.Mountain, FoodCategoryFlags.Raw, null, 0f, 0f);
            Add("CookedWolfMeat",   FoodBiomeTier.Mountain, FoodCategoryFlags.Meat, CharacterStatType.AttackSpeed, 0.040f);
            Add("WolfJerky",        FoodBiomeTier.Mountain, FoodCategoryFlags.Jerky | FoodCategoryFlags.Meat, CharacterStatType.SprintEfficiency, 0.045f, ltStrength: 0.02f);
            Add("OnionSoup",        FoodBiomeTier.Mountain, FoodCategoryFlags.SoupStew, CharacterStatType.StaminaRegen, 0.055f);
            Add("WolfMeatSkewer",   FoodBiomeTier.Mountain, FoodCategoryFlags.Meat, CharacterStatType.DamageRanged, 0.050f);
            Add("VikingCupcake",    FoodBiomeTier.Mountain, FoodCategoryFlags.Baked | FoodCategoryFlags.Sweet, CharacterStatType.HealthRegen, 0.20f);
            Add("Eyescream",        FoodBiomeTier.Mountain, FoodCategoryFlags.Sweet, CharacterStatType.ResistanceElemental, 0.050f);
            Add("FeastMountains",   FoodBiomeTier.Mountain, FoodCategoryFlags.Feast | FoodCategoryFlags.Meat, CharacterStatType.StaggerDamage, 0.060f, ltStrength: 0.13f);

            // -----------------------------------------------------------------
            // 6. PLAINS (7 items)
            // -----------------------------------------------------------------
            Add("Cloudberry",       FoodBiomeTier.Plains, FoodCategoryFlags.Raw | FoodCategoryFlags.Sweet, null, 0f, 0f);
            Add("CookedLoxMeat",    FoodBiomeTier.Plains, FoodCategoryFlags.Meat, CharacterStatType.BodyArmor, 3.0f);
            Add("Bread",            FoodBiomeTier.Plains, FoodCategoryFlags.Baked, CharacterStatType.SprintEfficiency, 0.060f);
            Add("FishWraps",        FoodBiomeTier.Plains, FoodCategoryFlags.Fish | FoodCategoryFlags.Baked, CharacterStatType.AttackSpeed, 0.055f);
            Add("LoxPie",           FoodBiomeTier.Plains, FoodCategoryFlags.Meat | FoodCategoryFlags.Baked, CharacterStatType.ResistancePhysical, 0.055f);
            Add("BloodPudding",     FoodBiomeTier.Plains, FoodCategoryFlags.Meat | FoodCategoryFlags.Baked, CharacterStatType.RunSpeed, 0.055f);
            Add("FeastPlains",      FoodBiomeTier.Plains, FoodCategoryFlags.Feast | FoodCategoryFlags.Meat | FoodCategoryFlags.Baked, CharacterStatType.DamageAgainstBosses, 0.065f, ltStrength: 0.13f);

            // -----------------------------------------------------------------
            // 7. MISTLANDS (16 items)
            // -----------------------------------------------------------------
            Add("RoyalJelly",             FoodBiomeTier.Mistlands, FoodCategoryFlags.Raw | FoodCategoryFlags.Sweet, null, 0f, 0f);
            Add("MushroomJotunPuffs",     FoodBiomeTier.Mistlands, FoodCategoryFlags.Raw, null, 0f, 0f);
            Add("MushroomMagecap",        FoodBiomeTier.Mistlands, FoodCategoryFlags.Raw | FoodCategoryFlags.Eitr, null, 0f, 0f);
            Add("CookedChickenMeat",      FoodBiomeTier.Mistlands, FoodCategoryFlags.Meat, CharacterStatType.HealthRegen, 0.25f);
            Add("CookedBugMeat",          FoodBiomeTier.Mistlands, FoodCategoryFlags.Meat, CharacterStatType.BodyArmor, 3.5f);
            Add("CookedHareMeat",         FoodBiomeTier.Mistlands, FoodCategoryFlags.Meat, CharacterStatType.RunSpeed, 0.055f);
            Add("MeatPlatter",            FoodBiomeTier.Mistlands, FoodCategoryFlags.Meat | FoodCategoryFlags.Baked, CharacterStatType.DamageMelee, 0.065f);
            Add("HoneyGlazedChicken",     FoodBiomeTier.Mistlands, FoodCategoryFlags.Meat | FoodCategoryFlags.Sweet | FoodCategoryFlags.Baked, CharacterStatType.HealthRegen, 0.30f);
            Add("Salad",                  FoodBiomeTier.Mistlands, FoodCategoryFlags.None, CharacterStatType.StaminaRegen, 0.065f);
            Add("MagicallyStuffedShroom", FoodBiomeTier.Mistlands, FoodCategoryFlags.Eitr | FoodCategoryFlags.Baked, CharacterStatType.DamageMagic, 0.065f);
            Add("MisthareSupreme",        FoodBiomeTier.Mistlands, FoodCategoryFlags.Meat | FoodCategoryFlags.Baked, CharacterStatType.DamageRanged, 0.065f);
            Add("MushroomOmelette",       FoodBiomeTier.Mistlands, FoodCategoryFlags.Baked, CharacterStatType.ToolStaminaEfficiency, 0.070f);
            Add("FishAndBread",           FoodBiomeTier.Mistlands, FoodCategoryFlags.Fish | FoodCategoryFlags.Baked, CharacterStatType.SprintEfficiency, 0.070f);
            Add("YggdrasilPorridge",      FoodBiomeTier.Mistlands, FoodCategoryFlags.Eitr | FoodCategoryFlags.SoupStew, CharacterStatType.EitrRegen, 0.065f);
            Add("SeekerAspic",            FoodBiomeTier.Mistlands, FoodCategoryFlags.Eitr | FoodCategoryFlags.Meat, CharacterStatType.ResistanceElemental, 0.065f);
            Add("FeastMistlands",         FoodBiomeTier.Mistlands, FoodCategoryFlags.Feast | FoodCategoryFlags.Meat | FoodCategoryFlags.Eitr, CharacterStatType.EitrRegen, 0.075f, ltStrength: 0.13f);

            // -----------------------------------------------------------------
            // 8. ASHLANDS (16 items)
            // -----------------------------------------------------------------
            Add("MushroomSmokePuff",         FoodBiomeTier.Ashlands, FoodCategoryFlags.Raw, null, 0f, 0f);
            Add("Fiddleheadfern",            FoodBiomeTier.Ashlands, FoodCategoryFlags.Raw, null, 0f, 0f);
            Add("Vineberry",                 FoodBiomeTier.Ashlands, FoodCategoryFlags.Raw | FoodCategoryFlags.Sweet | FoodCategoryFlags.Eitr, null, 0f, 0f);
            Add("CookedVoltureMeat",         FoodBiomeTier.Ashlands, FoodCategoryFlags.Meat, CharacterStatType.DamageRanged, 0.065f);
            Add("CookedAsksvinMeat",         FoodBiomeTier.Ashlands, FoodCategoryFlags.Meat, CharacterStatType.StaggerDamage, 0.065f);
            Add("CookedBoneMawSerpentMeat",  FoodBiomeTier.Ashlands, FoodCategoryFlags.Fish | FoodCategoryFlags.Meat, CharacterStatType.SwimSpeed, 0.075f);
            Add("SpicyMarmalade",            FoodBiomeTier.Ashlands, FoodCategoryFlags.Sweet, CharacterStatType.AttackSpeed, 0.065f);
            Add("ScorchingMedley",           FoodBiomeTier.Ashlands, FoodCategoryFlags.SoupStew, CharacterStatType.RunSpeed, 0.070f);
            Add("SizzlingBerryBroth",        FoodBiomeTier.Ashlands, FoodCategoryFlags.Eitr | FoodCategoryFlags.SoupStew | FoodCategoryFlags.Sweet, CharacterStatType.DamageMagic, 0.075f);
            Add("FierySvinstew",             FoodBiomeTier.Ashlands, FoodCategoryFlags.Meat | FoodCategoryFlags.SoupStew, CharacterStatType.DamageMelee, 0.075f);
            Add("RoastedCrustPie",           FoodBiomeTier.Ashlands, FoodCategoryFlags.Baked, CharacterStatType.StaminaRegen, 0.075f);
            Add("MashedMeat",                FoodBiomeTier.Ashlands, FoodCategoryFlags.Meat, CharacterStatType.BodyArmor, 4.5f);
            Add("SparklingShroomshake",      FoodBiomeTier.Ashlands, FoodCategoryFlags.Eitr | FoodCategoryFlags.Sweet, CharacterStatType.EitrRegen, 0.075f);
            Add("PiquantPie",                FoodBiomeTier.Ashlands, FoodCategoryFlags.Meat | FoodCategoryFlags.Baked, CharacterStatType.DamageAgainstBosses, 0.075f);
            Add("MarinatedGreens",           FoodBiomeTier.Ashlands, FoodCategoryFlags.Eitr, CharacterStatType.ResistanceElemental, 0.070f);
            Add("FeastAshlands",             FoodBiomeTier.Ashlands, FoodCategoryFlags.Feast | FoodCategoryFlags.Meat | FoodCategoryFlags.Eitr, CharacterStatType.ResistancePhysical, 0.070f, ltStrength: 0.13f);

            // -----------------------------------------------------------------
            // 9. DEEP NORTH (21 items)
            // -----------------------------------------------------------------
            Add("GlowWorm",                  FoodBiomeTier.DeepNorth, FoodCategoryFlags.Raw, null, 0f, 0f);
            Add("Oat",                       FoodBiomeTier.DeepNorth, FoodCategoryFlags.Raw, null, 0f, 0f);
            Add("Lingonberry",               FoodBiomeTier.DeepNorth, FoodCategoryFlags.Raw | FoodCategoryFlags.Sweet, null, 0f, 0f);
            Add("Kale",                      FoodBiomeTier.DeepNorth, FoodCategoryFlags.Raw, null, 0f, 0f);
            Add("Poteitr",                   FoodBiomeTier.DeepNorth, FoodCategoryFlags.Raw | FoodCategoryFlags.Eitr, null, 0f, 0f);
            Add("CookedSealBlubber",         FoodBiomeTier.DeepNorth, FoodCategoryFlags.Meat, CharacterStatType.ResistanceElemental, 0.065f);
            Add("CookedMooseMeat",           FoodBiomeTier.DeepNorth, FoodCategoryFlags.Meat, CharacterStatType.StaggerDamage, 0.070f);
            Add("KaleChips",                 FoodBiomeTier.DeepNorth, FoodCategoryFlags.Baked, CharacterStatType.SprintEfficiency, 0.080f);
            Add("SmokedMooseMeat",           FoodBiomeTier.DeepNorth, FoodCategoryFlags.Meat, CharacterStatType.BodyArmor, 5.0f);
            Add("Lingondricka",              FoodBiomeTier.DeepNorth, FoodCategoryFlags.Sweet, CharacterStatType.StaminaRegen, 0.080f);
            Add("SmokedFish",                FoodBiomeTier.DeepNorth, FoodCategoryFlags.Fish | FoodCategoryFlags.Eitr, CharacterStatType.DamageMagic, 0.080f);
            Add("MooseKebab",                FoodBiomeTier.DeepNorth, FoodCategoryFlags.Meat, CharacterStatType.DamageMelee, 0.085f);
            Add("OatMilk",                   FoodBiomeTier.DeepNorth, FoodCategoryFlags.Sweet, CharacterStatType.ToolStaminaEfficiency, 0.085f);
            Add("SealSoup",                  FoodBiomeTier.DeepNorth, FoodCategoryFlags.Meat | FoodCategoryFlags.SoupStew, CharacterStatType.HealthRegen, 0.40f);
            Add("BakedPoteitr",              FoodBiomeTier.DeepNorth, FoodCategoryFlags.Eitr | FoodCategoryFlags.Baked, CharacterStatType.EitrRegen, 0.085f);
            Add("Pancakes",                  FoodBiomeTier.DeepNorth, FoodCategoryFlags.Baked | FoodCategoryFlags.Sweet, CharacterStatType.RunSpeed, 0.080f);
            Add("MeatballsMashedPoteitr",    FoodBiomeTier.DeepNorth, FoodCategoryFlags.Meat | FoodCategoryFlags.Eitr, CharacterStatType.DamageRanged, 0.085f);
            Add("FishSoup",                  FoodBiomeTier.DeepNorth, FoodCategoryFlags.Fish | FoodCategoryFlags.SoupStew | FoodCategoryFlags.Eitr, CharacterStatType.SwimSpeed, 0.085f);
            Add("OvenPancake",               FoodBiomeTier.DeepNorth, FoodCategoryFlags.Baked | FoodCategoryFlags.Eitr | FoodCategoryFlags.Sweet, CharacterStatType.AttackSpeed, 0.080f);
            Add("OatmealLingonberryJam",     FoodBiomeTier.DeepNorth, FoodCategoryFlags.SoupStew | FoodCategoryFlags.Sweet | FoodCategoryFlags.Eitr, CharacterStatType.DamageAgainstBosses, 0.090f);
            Add("FeastDeepNorth",            FoodBiomeTier.DeepNorth, FoodCategoryFlags.Feast | FoodCategoryFlags.Meat | FoodCategoryFlags.Eitr, CharacterStatType.ResistanceElemental, 0.075f, ltStrength: 0.13f);
        }
    }
}
