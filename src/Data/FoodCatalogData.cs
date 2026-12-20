#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using VikingLib.Stats;

namespace VikingNutrition.Data
{
    /// <summary>
    /// Pure-C# curated 97-food VikingNutrition catalog and stat display formatter (zero Unity/BepInEx dependencies).
    /// Compiled directly by both VikingNutrition (at runtime via <see cref="FoodCatalog"/>) and
    /// VikingLib's TooltipPreviewer so per-food nutritional bonuses never drift.
    /// </summary>
    public static class FoodCatalogData
    {
        private static Dictionary<string, FoodProfile>? _curatedCache;

        public static void PopulateCurated(Dictionary<string, FoodProfile> target)
        {
            void Add(
                string prefab,
                FoodBiomeTier biome,
                FoodCategoryFlags cats,
                CharacterStatType? sigStat,
                float sigVal,
                float ltStrength = 0.10f,
                float ltDurMult = 1.0f)
            {
                target[prefab] = new FoodProfile(prefab, biome, cats, sigStat, sigVal, ltStrength, ltDurMult);
            }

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

        public static FoodProfile? TryGetCuratedProfile(string? prefabName)
        {
            if (string.IsNullOrWhiteSpace(prefabName)) return null;
            if (_curatedCache == null)
            {
                var dict = new Dictionary<string, FoodProfile>(StringComparer.OrdinalIgnoreCase);
                PopulateCurated(dict);
                _curatedCache = dict;
            }
            return _curatedCache.TryGetValue(prefabName!, out var profile) ? profile : null;
        }

        public static string GetStatDisplayName(CharacterStatType stat) => stat switch
        {
            CharacterStatType.MaxHealth => "Max Health",
            CharacterStatType.MaxStamina => "Max Stamina",
            CharacterStatType.MaxEitr => "Max Eitr",
            CharacterStatType.DamageMelee => "Melee Damage",
            CharacterStatType.DamageRanged => "Ranged Damage",
            CharacterStatType.DamageMagic => "Magic Damage",
            CharacterStatType.AttackSpeed => "Attack Speed",
            CharacterStatType.DamageAgainstBosses => "Boss Damage",
            CharacterStatType.StaggerDamage => "Stagger Power",
            CharacterStatType.RunSpeed => "Sprint Speed",
            CharacterStatType.SwimSpeed => "Swim Speed",
            CharacterStatType.SprintEfficiency => "Sprint Efficiency",
            CharacterStatType.ResistancePhysical => "Physical Resistance",
            CharacterStatType.ResistanceElemental => "Elemental Resistance",
            CharacterStatType.ResistancePoison => "Poison Resistance",
            CharacterStatType.BodyArmor => "Body Armor",
            CharacterStatType.HealthRegen => "Health Regen",
            CharacterStatType.StaminaRegen => "Stamina Regen",
            CharacterStatType.EitrRegen => "Eitr Regen",
            CharacterStatType.ToolStaminaEfficiency => "Tool Stamina Efficiency",
            _ => stat.ToString()
        };

        public static string FormatStatValueOnly(CharacterStatType stat, float magnitude)
        {
            string sign = magnitude >= 0f ? "+" : string.Empty;
            if (stat == CharacterStatType.HealthRegen)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0}{1:0.00} hp/s", sign, magnitude);
            }

            if (stat is CharacterStatType.MaxHealth or CharacterStatType.MaxStamina or CharacterStatType.MaxEitr or CharacterStatType.BodyArmor)
            {
                float rounded = (float)Math.Round(magnitude);
                return Math.Abs(magnitude - rounded) < 0.05f
                    ? string.Format(CultureInfo.InvariantCulture, "{0}{1:0}", sign, rounded)
                    : string.Format(CultureInfo.InvariantCulture, "{0}{1:0.0}", sign, magnitude);
            }

            float pct = magnitude * 100f;
            float roundedPct = (float)Math.Round(pct);
            return Math.Abs(pct - roundedPct) < 0.05f
                ? string.Format(CultureInfo.InvariantCulture, "{0}{1:0}%", sign, roundedPct)
                : string.Format(CultureInfo.InvariantCulture, "{0}{1:0.0}%", sign, pct);
        }
    }
}
