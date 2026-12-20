using System.Linq;
using UnityEngine;
using VikingLib.UI.Tooltip.Model;
using VikingNutrition.Configuration;
using VikingNutrition.Core;
using VikingNutrition.Data;

namespace VikingNutrition.UI
{
    /// <summary>
    /// Enriches food <see cref="TooltipDocument"/> instances with VikingNutrition's
    /// signature stat inside the <c>core_stats</c> metric grid.
    /// </summary>
    public sealed class NutritionTooltipContributor : ITooltipContributor
    {
        public int Priority => 50;

        public bool CanContribute(ITooltipContext context)
        {
            if (context == null) return false;
            if (ModConfig.Enabled == null || !ModConfig.Enabled.Value) return false;
            if (ModConfig.EnableSignatureStats == null || !ModConfig.EnableSignatureStats.Value) return false;

            return context.TryGetSubject<ItemDrop.ItemData>(out var item)
                && item?.m_shared != null
                && FoodCatalog.IsEdibleFood(item.m_shared);
        }

        public void Contribute(TooltipDocument document, ITooltipContext context)
        {
            if (document == null || context == null) return;
            if (ModConfig.Enabled == null || !ModConfig.Enabled.Value) return;
            if (ModConfig.EnableSignatureStats == null || !ModConfig.EnableSignatureStats.Value) return;

            if (!context.TryGetSubject<ItemDrop.ItemData>(out var item) || item?.m_shared == null) return;
            if (!FoodCatalog.IsEdibleFood(item.m_shared)) return;

            var profile = FoodCatalog.GetOrClassify(item);
            if (profile == null || !profile.SignatureStat.HasValue) return;

            float sigVal = FoodCatalog.GetEffectiveSignatureValue(profile);
            if (Mathf.Abs(sigVal) <= 0.0001f) return;

            var coreStats = document.Blocks
                .OfType<MetricGridBlock>()
                .FirstOrDefault(b => b.Id == TooltipDocumentBuilder.CoreStatsBlockId);
            if (coreStats == null) return;

            coreStats.Metrics.Add(new TooltipMetric(
                label: NutritionStatHelper.GetDisplayName(profile.SignatureStat.Value),
                value: NutritionStatHelper.FormatStatValueOnly(profile.SignatureStat.Value, sigVal),
                subText: null,
                tone: TooltipTone.Accent,
                meter01: null,
                iconId: "nutrition",
                order: 40,
                inlineBadge: "Nourishing",
                inlineBadgeIconId: "nutrition"));
        }
    }
}
