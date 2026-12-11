using System;
using System.Text;
using HarmonyLib;
using UnityEngine;
using VikingNutrition.Configuration;
using VikingNutrition.Core;
using VikingNutrition.Data;

namespace VikingNutrition.Patches
{
    /// <summary>
    /// Surgical Harmony patches wiring VikingNutrition into ObjectDB, Player food lifecycle,
    /// Player save/load, and ItemDrop food tooltips.
    /// Every patch targets the exact declaring type.
    /// </summary>
    [HarmonyPatch]
    public static class NutritionPatches
    {
        // =====================================================================
        // PLAYER FOOD LIFECYCLE & PERSISTENCE
        // =====================================================================

        [HarmonyPatch(typeof(Player), "UpdateFood", new[] { typeof(float), typeof(bool) })]
        [HarmonyPostfix]
        public static void PostfixPlayerUpdateFood(Player __instance, float dt, bool forceUpdate)
        {
            NutritionManager.OnUpdateFood(__instance, dt, forceUpdate);
        }

        [HarmonyPatch(typeof(Player), nameof(Player.EatFood), new[] { typeof(ItemDrop.ItemData) })]
        [HarmonyPrefix]
        public static void PrefixPlayerEatFood(Player __instance)
        {
            NutritionManager.OnBeforeEatFood(__instance);
        }

        [HarmonyPatch(typeof(Player), nameof(Player.EatFood), new[] { typeof(ItemDrop.ItemData) })]
        [HarmonyPostfix]
        public static void PostfixPlayerEatFood(Player __instance, ItemDrop.ItemData item, bool __result)
        {
            NutritionManager.OnAfterEatFood(__instance, item, __result);
        }

        [HarmonyPatch(typeof(Player), nameof(Player.RemoveOneFood))]
        [HarmonyPostfix]
        public static void PostfixPlayerRemoveOneFood(Player __instance, bool __result)
        {
            NutritionManager.OnRemoveOneFood(__instance, __result);
        }

        [HarmonyPatch(typeof(Player), nameof(Player.ClearFood))]
        [HarmonyPostfix]
        public static void PostfixPlayerClearFood(Player __instance)
        {
            NutritionManager.OnClearFood(__instance);
        }

        [HarmonyPatch(typeof(Player), nameof(Player.OnDeath))]
        [HarmonyPostfix]
        public static void PostfixPlayerOnDeath(Player __instance)
        {
            NutritionManager.OnPlayerDeath(__instance);
        }

        [HarmonyPatch(typeof(Player), nameof(Player.Save), new[] { typeof(ZPackage) })]
        [HarmonyPrefix]
        public static void PrefixPlayerSave(Player __instance)
        {
            NutritionManager.OnPlayerSave(__instance);
        }

        [HarmonyPatch(typeof(Player), nameof(Player.Load), new[] { typeof(ZPackage) })]
        [HarmonyPostfix]
        public static void PostfixPlayerLoad(Player __instance)
        {
            NutritionManager.OnPlayerLoad(__instance);
        }

        [HarmonyPatch(typeof(Player), nameof(Player.OnSpawned), new[] { typeof(bool) })]
        [HarmonyPostfix]
        public static void PostfixPlayerOnSpawned(Player __instance)
        {
            NutritionManager.OnPlayerSpawned(__instance);
        }

        // =====================================================================
        // FOOD TOOLTIP INTEGRATION
        // =====================================================================

        [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetTooltip),
            new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(bool), typeof(float), typeof(int), typeof(bool) })]
        [HarmonyPostfix]
        public static void PostfixGetTooltip(ItemDrop.ItemData item, ref string __result)
        {
            if (item?.m_shared == null || string.IsNullOrEmpty(__result)) return;
            if (ModConfig.Enabled == null || !ModConfig.Enabled.Value) return;
            if (!FoodCatalog.IsEdibleFood(item.m_shared)) return;

            var profile = FoodCatalog.GetOrClassify(item);
            if (profile == null) return;

            var sb = new StringBuilder(__result.Length + 160);
            sb.Append(__result);

            // 1. Signature Stat line (if enabled and food carries a signature stat)
            if (ModConfig.EnableSignatureStats.Value && profile.SignatureStat.HasValue)
            {
                float sigVal = FoodCatalog.GetEffectiveSignatureValue(profile);
                if (Mathf.Abs(sigVal) > 0.0001f)
                {
                    string formatted = NutritionStatHelper.FormatStatBonus(profile.SignatureStat.Value, sigVal);
                    sb.Append("\n<color=#E5A93C>Signature:</color> <color=#F4D38B>");
                    sb.Append(formatted);
                    sb.Append("</color>");
                }
            }

            // 2. Discovery / Servings Eaten count
            var localPlayer = Player.m_localPlayer;
            if (localPlayer != null)
            {
                int digestedCount = NutritionManager.GetDigestedCount(localPlayer, profile.PrefabName);
                if (digestedCount <= 0)
                {
                    sb.Append("\n<color=#F59E0B>Servings Eaten: 0 (New Dish)</color>");
                }
                else
                {
                    sb.Append("\n<color=#8FBC8F>Servings Eaten: ");
                    sb.Append(digestedCount);
                    sb.Append("</color>");
                }
            }

            __result = sb.ToString();
        }
    }
}
