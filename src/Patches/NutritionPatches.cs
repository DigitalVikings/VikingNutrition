using HarmonyLib;
using VikingNutrition.Core;

namespace VikingNutrition.Patches
{
    /// <summary>
    /// Surgical Harmony patches wiring VikingNutrition into Player food lifecycle
    /// and Player save/load.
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
    }
}
