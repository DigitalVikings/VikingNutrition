using VikingLib.Stats;
using VikingNutrition.Configuration;
using VikingNutrition.Data;

namespace VikingNutrition.Core
{
    /// <summary>
    /// Non-destructive <see cref="IFoodBaseModifier"/> registered with <see cref="FoodModifierRegistry"/>.
    /// Applies VikingNutrition's biome base scaling (and Jerky / JSON overrides) to food HP, Stamina, and Eitr
    /// without ever mutating <see cref="ItemDrop.ItemData.m_shared"/>. Health regen is intentionally preserved.
    /// </summary>
    public sealed class NutritionFoodBaseModifier : IFoodBaseModifier
    {
        public void ModifyFoodBase(ItemDrop.ItemData item, ref float health, ref float stamina, ref float eitr, ref float regen)
        {
            if (item?.m_shared == null) return;
            if (ModConfig.Enabled == null || !ModConfig.Enabled.Value) return;
            if (ModConfig.EnableBiomeTrim == null || !ModConfig.EnableBiomeTrim.Value) return;

            var profile = FoodCatalog.GetOrClassify(item);
            if (profile == null) return;

            float mult = FoodCatalog.GetEffectiveBaseMultiplier(profile);
            if (mult <= 0.001f || System.Math.Abs(mult - 1f) <= 0.0001f) return;

            health *= mult;
            stamina *= mult;
            eitr *= mult;
            // Intentionally leave regen untouched so continuous HP recovery stays crisp
        }
    }
}
