#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using VikingLib.Stats;
using VikingLib.UI.Hub;
using VikingLib.UI.Hub.Core;
using VikingLib.UI.Hub.Rendering;
using VikingNutrition.Achievements;
using VikingNutrition.Configuration;
using VikingNutrition.Core;
using VikingNutrition.Data;

namespace VikingNutrition.UI
{
    /// <summary>
    /// Unified <c>Nutrition</c> tab hosted inside VikingLib's <see cref="VikingHubDialog"/>.
    /// Implements <see cref="IStructuredHubTab"/> with two sub-views:
    /// 1. Nourishment Ledger (Active Meals, Combined Nourishment Bonuses, and Long-Horizon Echoes)
    /// 2. Spice of Life Achievements (Category Filter Chips &amp; 2-column Bento progress cards)
    /// </summary>
    public sealed class NutritionHubTab : IStructuredHubTab, IDisposable
    {
        public const string TabId = "nutrition";

        public string Id => TabId;
        public string DisplayName => "Nutrition";
        public int SortOrder => 30;
        public Sprite? HubIcon => _hubIcon ??= VikingHubTheme.LoadEmbeddedSprite(typeof(NutritionHubTab).Assembly, "hub_nutrition.png");

        private static Sprite? _hubIcon;

        private enum SubView
        {
            Ledger = 0,
            Achievements = 1
        }

        private SubView _activeSubView = SubView.Ledger;

        // Reusable scratch containers for combined stats aggregation
        private readonly Dictionary<CharacterStatType, float> _combinedAdditive = new();
        private readonly Dictionary<CharacterStatType, float> _combinedResistMult = new();

        public HubPortalSummary GetPortalSummary()
        {
            Player? player = Player.m_localPlayer;
            if (player == null)
            {
                return new HubPortalSummary(
                    statusLine: "No active character",
                    subtitle: "Active meals, nourishment & culinary achievements.");
            }

            var activeMeals = NutritionManager.GetActiveMeals(player);
            var activeEchoes = NutritionManager.GetActiveEchoes(player);
            int uniqueDigested = NutritionManager.GetUniqueDigestedCount(player, excludeTrivialRaw: false);

            var pips = new List<HubPortalPip>(3);
            for (int i = 0; i < 3; i++)
            {
                bool filled = i < activeMeals.Count;
                string label = filled ? activeMeals[i].DisplayName : $"Slot {i + 1}";
                pips.Add(new HubPortalPip(label, isFilled: filled, toneKey: filled ? "positive" : null));
            }

            string dishWord = uniqueDigested == 1 ? "Unique Dish" : "Unique Dishes";
            return new HubPortalSummary(
                statusLine: $"{activeMeals.Count}/3 Active Meals  •  {uniqueDigested} {dishWord}",
                alertBadge: activeEchoes.Count > 0 ? $"{activeEchoes.Count} Nourishment" : null,
                subtitle: "Active meals, nourishment & culinary achievements.",
                pips: pips);
        }

        public HubView BuildView(HubViewContext ctx)
        {
            var view = new HubView
            {
                ViewTitle = "Nutrition",
                ShowBackToHub = true
            };

            Player? player = Player.m_localPlayer;
            int totalAchievements = AchievementCatalog.Count;
            int unlockedAchievements = player != null ? AchievementManager.GetUnlockedCount(player) : 0;

            var activeMeals = NutritionManager.GetActiveMeals(player);
            var activeEchoes = NutritionManager.GetActiveEchoes(player);
            int uniqueDigested = NutritionManager.GetUniqueDigestedCount(player, excludeTrivialRaw: false);

            var subTabBar = new SubTabBarNode
            {
                Id = "NutritionSubTabs",
                SummaryText = player == null
                    ? "No active character"
                    : $"{activeMeals.Count}/3 Active  •  {activeEchoes.Count} Nourishment  •  {uniqueDigested} {(uniqueDigested == 1 ? "Unique Dish" : "Unique Dishes")}",
                OnTabSelected = tabId =>
                {
                    SubView next = string.Equals(tabId, "achievements", StringComparison.OrdinalIgnoreCase)
                        ? SubView.Achievements
                        : SubView.Ledger;
                    if (_activeSubView != next)
                    {
                        _activeSubView = next;
                        ctx.ActiveCategory = "all";
                    }
                }
            };
            subTabBar.Tabs.Add(new FilterChip("ledger", "Nourishment Ledger", _activeSubView == SubView.Ledger));
            subTabBar.Tabs.Add(new FilterChip("achievements", $"Achievements ({unlockedAchievements}/{totalAchievements})", _activeSubView == SubView.Achievements));

            HubNode body = _activeSubView == SubView.Ledger
                ? BuildLedgerView(player, activeMeals, activeEchoes)
                : BuildAchievementsView(player, ctx);

            view.Root = new SplitPaneNode
            {
                Id = "NutritionRoot",
                Horizontal = false,
                SplitRatio = 0.001f,
                First = subTabBar,
                Second = body
            };

            return view;
        }

        // Legacy IVikingHubTab fallback (unused by VikingHubDialog for IStructuredHubTab)
        public void BuildContent(RectTransform container) { }
        public void OnShow() { }
        public void OnHide() { }
        public void OnRefresh() { }
        public bool HandleBack() => false;
        public void Dispose() { }

        private HubNode BuildLedgerView(
            Player? player,
            IReadOnlyList<ActiveMealSnapshot> activeMeals,
            IReadOnlyList<LongTermEchoEntry> activeEchoes)
        {
            var ledgerScroll = new ScrollColumnNode { Id = "LedgerScroll", ItemGap = 14f };

            // 1. Active Meals (3-column)
            ledgerScroll.Children.Add(BuildActiveMealsCard(activeMeals));

            // 2. Long-Term Nourishment Bonuses (Echoes + Unlocked Achievements ONLY)
            ledgerScroll.Children.Add(BuildNourishmentBonusesCard(player, activeEchoes));

            // 3. Active Nourishment (Filter-free 5-column compact grid)
            var nourishCard = new CardNode
            {
                Id = "ActiveNourishmentCard",
                Title = "Active Nourishment",
                HeaderBadge = ModConfig.EnableLongHorizonEchoes.Value ? $"{activeEchoes.Count}" : null
            };

            if (!ModConfig.EnableLongHorizonEchoes.Value)
            {
                nourishCard.Children.Add(new TextNode("Long-term nourishment is currently disabled in server configuration.", TextStyle.Muted));
            }
            else if (activeEchoes.Count == 0)
            {
                nourishCard.Children.Add(new TextNode("Eat prepared meals past their digestion gate to build long-term nourishment.", TextStyle.Muted));
            }
            else
            {
                var bento = new BentoGridNode { Id = "EchoesBento", Columns = 5 };
                for (int i = 0; i < activeEchoes.Count; i++)
                {
                    bento.Items.Add(BuildEchoTile(activeEchoes[i]));
                }
                nourishCard.Children.Add(bento);
            }

            ledgerScroll.Children.Add(nourishCard);
            return ledgerScroll;
        }

        private static CardNode BuildActiveMealsCard(IReadOnlyList<ActiveMealSnapshot> activeMeals)
        {
            var card = new CardNode
            {
                Id = "ActiveMealsCard",
                Title = "Active Meals",
                HeaderBadge = $"{activeMeals.Count}/3"
            };

            var mealsGrid = new BentoGridNode
            {
                Id = "ActiveMealsGrid",
                Columns = 3
            };

            for (int i = 0; i < 3; i++)
            {
                if (i < activeMeals.Count)
                {
                    ActiveMealSnapshot meal = activeMeals[i];
                    string? iconKey = null;
                    if (meal.Icon != null)
                    {
                        iconKey = $"vn_food_{i}_{meal.DisplayName}";
                        HubSpriteAtlas.RegisterExternalSprite(iconKey, meal.Icon);
                    }

                    bool isNoEcho = FoodCatalog.GetEffectiveLongTermStrength(meal.Profile) <= 0.0001f;
                    string statusText;
                    string barTone;
                    if (isNoEcho)
                    {
                        statusText = meal.IsEchoLocked ? "No Nourishment • Digested" : "No Nourishment";
                        barTone = "weight";
                    }
                    else if (meal.IsEchoLocked)
                    {
                        statusText = "✓ Nourishment Locked";
                        barTone = "eitr";
                    }
                    else
                    {
                        statusText = "Digestion";
                        barTone = "stamina";
                    }

                    var mealCard = new SelectableCardNode
                    {
                        Id = $"MealSlot_{i}",
                        IconKey = iconKey,
                        Title = meal.DisplayName,
                        AlertBadge = NutritionStatHelper.FormatDuration(meal.TimeRemaining),
                        MinHeight = 104f
                    };

                    float ratio = meal.IsEchoLocked ? 1f : meal.DigestionGateProgress;
                    mealCard.Children.Add(new ProgressBarNode
                    {
                        Id = $"MealBar_{i}",
                        Label = statusText,
                        Value = ratio,
                        Max = 1f,
                        ValueText = $"{Mathf.RoundToInt(ratio * 100f)}%",
                        ToneKey = barTone
                    });

                    string vitalsSummary = FormatVitalsCompact(meal.EffectiveHealth, meal.EffectiveStamina, meal.EffectiveEitr, useDecimals: false);
                    mealCard.Children.Add(new StatRowNode
                    {
                        Id = $"MealVitals_{i}",
                        Label = "Vitals",
                        Value = vitalsSummary
                    });

                    if (ModConfig.EnableSignatureStats.Value && meal.SignatureStat.HasValue && Mathf.Abs(meal.LiveSignatureValue) > 0.0001f)
                    {
                        mealCard.Children.Add(new StatRowNode
                        {
                            Id = $"MealSig_{i}",
                            Label = NutritionStatHelper.GetDisplayName(meal.SignatureStat.Value),
                            Value = NutritionStatHelper.FormatStatValueOnly(meal.SignatureStat.Value, meal.LiveSignatureValue),
                            Highlight = true,
                            ToneKey = "positive"
                        });
                    }

                    mealsGrid.Items.Add(mealCard);
                }
                else
                {
                    mealsGrid.Items.Add(new SelectableCardNode
                    {
                        Id = $"MealSlotEmpty_{i}",
                        Title = $"Slot {i + 1} — Empty",
                        IsDimmed = true,
                        MinHeight = 104f
                    });
                }
            }

            card.Children.Add(mealsGrid);
            return card;
        }

        private CardNode BuildNourishmentBonusesCard(
            Player? player,
            IReadOnlyList<LongTermEchoEntry> activeEchoes)
        {
            var card = new CardNode
            {
                Id = "NourishmentBonusesCard",
                Title = "Long-Term Nourishment Bonuses"
            };

            _combinedAdditive.Clear();
            _combinedResistMult.Clear();

            if (ModConfig.EnableLongHorizonEchoes.Value)
            {
                bool sigEnabled = ModConfig.EnableSignatureStats.Value;
                for (int i = 0; i < activeEchoes.Count; i++)
                {
                    var e = activeEchoes[i];
                    if (e.LiveHealth > 0.001f) AccumulateCombinedStat(CharacterStatType.MaxHealth, e.LiveHealth);
                    if (e.LiveStamina > 0.001f) AccumulateCombinedStat(CharacterStatType.MaxStamina, e.LiveStamina);
                    if (e.LiveEitr > 0.001f) AccumulateCombinedStat(CharacterStatType.MaxEitr, e.LiveEitr);

                    if (sigEnabled && e.SignatureStat.HasValue && Mathf.Abs(e.LiveSignatureValue) > 0.0001f)
                    {
                        AccumulateCombinedStat(e.SignatureStat.Value, e.LiveSignatureValue);
                    }
                }
            }

            AchievementManager.CollectActiveBonuses(player, _combinedAdditive, _combinedResistMult);

            _combinedAdditive.TryGetValue(CharacterStatType.MaxHealth, out float bonusHp);
            _combinedAdditive.TryGetValue(CharacterStatType.MaxStamina, out float bonusStam);
            _combinedAdditive.TryGetValue(CharacterStatType.MaxEitr, out float bonusEitr);

            if (bonusHp > 0.05f) card.Children.Add(new StatRowNode { Id = "Bonus_HP", Label = "Bonus Health", Value = $"+{bonusHp:0.#} HP", Highlight = true, ToneKey = "positive" });
            if (bonusStam > 0.05f) card.Children.Add(new StatRowNode { Id = "Bonus_Stam", Label = "Bonus Stamina", Value = $"+{bonusStam:0.#} pts", Highlight = true, ToneKey = "positive" });
            if (bonusEitr > 0.05f) card.Children.Add(new StatRowNode { Id = "Bonus_Eitr", Label = "Bonus Eitr", Value = $"+{bonusEitr:0.#} pts", Highlight = true, ToneKey = "positive" });

            var statEntries = new List<(string Label, string Value)>();
            foreach (var kv in _combinedAdditive)
            {
                if (kv.Key == CharacterStatType.MaxHealth ||
                    kv.Key == CharacterStatType.MaxStamina ||
                    kv.Key == CharacterStatType.MaxEitr)
                {
                    continue;
                }
                if (Mathf.Abs(kv.Value) <= 0.0005f) continue;
                statEntries.Add((NutritionStatHelper.GetDisplayName(kv.Key), NutritionStatHelper.FormatStatValueOnly(kv.Key, kv.Value)));
            }

            foreach (var kv in _combinedResistMult)
            {
                float reduction = 1f - kv.Value;
                if (reduction <= 0.0005f) continue;
                statEntries.Add((NutritionStatHelper.GetDisplayName(kv.Key), NutritionStatHelper.FormatStatValueOnly(kv.Key, reduction)));
            }

            statEntries.Sort((a, b) => string.Compare(a.Label, b.Label, StringComparison.OrdinalIgnoreCase));

            for (int i = 0; i < statEntries.Count; i++)
            {
                card.Children.Add(new StatRowNode
                {
                    Id = $"Bonus_Stat_{i}",
                    Label = statEntries[i].Label,
                    Value = statEntries[i].Value,
                    Highlight = true,
                    ToneKey = "positive"
                });
            }

            if (card.Children.Count == 0)
            {
                card.Children.Add(new TextNode("No long-term bonuses active yet. Digest meals past their nourishment gate or unlock culinary achievements to earn permanent bonuses.", TextStyle.Muted));
            }

            return card;
        }

        private static SelectableCardNode BuildEchoTile(LongTermEchoEntry entry)
        {
            string displayName = NutritionManager.GetLocalizedFoodName(entry.PrefabName);
            string? iconKey = null;
            Sprite? icon = NutritionManager.GetFoodIcon(entry.PrefabName);
            if (icon != null)
            {
                iconKey = $"vn_echo_{entry.PrefabName}";
                HubSpriteAtlas.RegisterExternalSprite(iconKey, icon);
            }

            var tile = new SelectableCardNode
            {
                Id = $"Echo_{entry.PrefabName}",
                IconKey = iconKey,
                Title = displayName,
                AlertBadge = NutritionStatHelper.FormatDuration(entry.RemainingTime)
            };

            if (entry.LiveHealth >= 0.05f)
            {
                tile.Children.Add(new StatRowNode { Id = $"EchoHP_{entry.PrefabName}", Label = "Health", Value = $"+{entry.LiveHealth:0.0} HP", ToneKey = "positive" });
            }
            if (entry.LiveStamina >= 0.05f)
            {
                tile.Children.Add(new StatRowNode { Id = $"EchoStam_{entry.PrefabName}", Label = "Stamina", Value = $"+{entry.LiveStamina:0.0} pts", ToneKey = "positive" });
            }
            if (entry.LiveEitr >= 0.05f)
            {
                tile.Children.Add(new StatRowNode { Id = $"EchoEitr_{entry.PrefabName}", Label = "Eitr", Value = $"+{entry.LiveEitr:0.0} pts", ToneKey = "positive" });
            }
            if (ModConfig.EnableSignatureStats.Value &&
                entry.SignatureStat.HasValue &&
                Mathf.Abs(entry.LiveSignatureValue) >= 0.0005f)
            {
                tile.Children.Add(new StatRowNode
                {
                    Id = $"EchoSig_{entry.PrefabName}",
                    Label = NutritionStatHelper.GetDisplayName(entry.SignatureStat.Value),
                    Value = NutritionStatHelper.FormatStatValueOnly(entry.SignatureStat.Value, entry.LiveSignatureValue),
                    Highlight = true,
                    ToneKey = "positive"
                });
            }

            return tile;
        }

        private static HubNode BuildAchievementsView(Player? player, HubViewContext ctx)
        {
            var filterBar = new FilterBarNode
            {
                Id = "AchFilterBar",
                ShowSearch = false,
                Placeholder = string.Empty
            };
            string activeCat = ctx.ActiveCategory;
            filterBar.Chips.Add(new FilterChip("all", "All", IsCat(activeCat, "all")));
            filterBar.Chips.Add(new FilterChip("unlocked", "Unlocked", IsCat(activeCat, "unlocked")));
            filterBar.Chips.Add(new FilterChip("biomes", "Biomes", IsCat(activeCat, "biomes")));
            filterBar.Chips.Add(new FilterChip("culinary", "Culinary Sets", IsCat(activeCat, "culinary")));
            filterBar.Chips.Add(new FilterChip("milestones", "Milestones", IsCat(activeCat, "milestones")));
            filterBar.Chips.Add(new FilterChip("iconic", "Iconic", IsCat(activeCat, "iconic")));

            var scroll = new ScrollColumnNode { Id = "AchievementsScroll", ItemGap = 12f };

            if (!ModConfig.EnableAchievements.Value)
            {
                var disabledCard = new CardNode { Id = "AchDisabled", Title = "Culinary Achievements" };
                disabledCard.Children.Add(new TextNode("Spice of Life Achievements are currently disabled in server configuration.", TextStyle.Muted));
                scroll.Children.Add(disabledCard);
            }
            else
            {
                var allProgress = AchievementManager.GetAllProgress(player);
                float rewardScale = ModConfig.AchievementRewardScale.Value;

                var bento = new BentoGridNode { Id = "AchievementsBento", Columns = 2 };
                for (int i = 0; i < allProgress.Count; i++)
                {
                    AchievementProgress progress = allProgress[i];
                    if (MatchesAchievementFilter(progress, activeCat))
                    {
                        bento.Items.Add(BuildAchievementCard(progress, rewardScale));
                    }
                }

                if (bento.Items.Count == 0)
                {
                    var emptyCard = new CardNode { Id = "AchEmpty", Title = "Culinary Achievements" };
                    emptyCard.Children.Add(new TextNode("No achievements match the selected filter.", TextStyle.Muted));
                    scroll.Children.Add(emptyCard);
                }
                else
                {
                    scroll.Children.Add(bento);
                }
            }

            return new SplitPaneNode
            {
                Id = "AchievementsRoot",
                Horizontal = false,
                SplitRatio = 0.001f,
                First = filterBar,
                Second = scroll
            };
        }

        private static CardNode BuildAchievementCard(AchievementProgress progress, float rewardScale)
        {
            AchievementDefinition def = progress.Definition;
            bool unlocked = progress.IsUnlocked;
            string badge = unlocked ? "UNLOCKED" : AchievementCatalog.GetCategoryShortTag(def.Category);

            var card = new CardNode
            {
                Id = $"Ach_{def.Id}",
                Title = def.Title,
                HeaderBadge = badge
            };

            card.Children.Add(new TextNode(def.FormatDescription(), TextStyle.Muted));

            if (progress.HasSecondaryRequirement)
            {
                card.Children.Add(new ProgressBarNode
                {
                    Id = $"AchPrimary_{def.Id}",
                    Label = "Servings",
                    Value = unlocked ? progress.PrimaryTarget : Mathf.Min(progress.PrimaryCurrent, progress.PrimaryTarget),
                    Max = Mathf.Max(1, progress.PrimaryTarget),
                    ValueText = $"{Mathf.Min(progress.PrimaryCurrent, progress.PrimaryTarget)} / {progress.PrimaryTarget} {progress.PrimaryUnit}",
                    ToneKey = unlocked ? "eitr" : "stamina"
                });

                card.Children.Add(new ProgressBarNode
                {
                    Id = $"AchSecondary_{def.Id}",
                    Label = "Unique Dishes",
                    Value = unlocked ? progress.SecondaryTarget : Mathf.Min(progress.SecondaryCurrent, progress.SecondaryTarget),
                    Max = Mathf.Max(1, progress.SecondaryTarget),
                    ValueText = $"{Mathf.Min(progress.SecondaryCurrent, progress.SecondaryTarget)} / {progress.SecondaryTarget} {progress.SecondaryUnit}",
                    ToneKey = "eitr"
                });
            }
            else
            {
                card.Children.Add(new ProgressBarNode
                {
                    Id = $"AchPrimary_{def.Id}",
                    Label = "Progress",
                    Value = unlocked ? progress.PrimaryTarget : Mathf.Min(progress.PrimaryCurrent, progress.PrimaryTarget),
                    Max = Mathf.Max(1, progress.PrimaryTarget),
                    ValueText = progress.ProgressSummary,
                    ToneKey = unlocked ? "eitr" : "stamina"
                });
            }

            card.Children.Add(new StatRowNode
            {
                Id = $"AchReward_{def.Id}",
                Label = unlocked ? "Active Bonus" : "Reward",
                Value = def.FormatRewardsSummary(rewardScale),
                Highlight = unlocked,
                ToneKey = unlocked ? "positive" : "accent"
            });

            if (!string.IsNullOrWhiteSpace(progress.HintText))
            {
                card.Children.Add(new TextNode(progress.HintText, TextStyle.Caption));
            }

            return card;
        }

        private void AccumulateCombinedStat(CharacterStatType stat, float magnitude)
        {
            if (NutritionStatHelper.IsResistanceStat(stat))
            {
                float cur = _combinedResistMult.TryGetValue(stat, out float prev) ? prev : 1f;
                float factor = Mathf.Clamp(1f - magnitude, 0.20f, 1f);
                _combinedResistMult[stat] = cur * factor;
            }
            else
            {
                _combinedAdditive.TryGetValue(stat, out float prev);
                _combinedAdditive[stat] = prev + magnitude;
            }
        }

        private static bool MatchesAchievementFilter(AchievementProgress progress, string filter)
        {
            if (IsCat(filter, "all")) return true;
            if (IsCat(filter, "unlocked")) return progress.IsUnlocked;
            return filter.ToLowerInvariant() switch
            {
                "biomes" => progress.Definition.Category == AchievementCategory.Biomes,
                "culinary" => progress.Definition.Category == AchievementCategory.CulinarySets,
                "milestones" => progress.Definition.Category == AchievementCategory.Milestones,
                "iconic" => progress.Definition.Category == AchievementCategory.Iconic,
                _ => true
            };
        }

        private static bool IsCat(string active, string candidate)
            => string.Equals(active, candidate, StringComparison.OrdinalIgnoreCase);

        private static string FormatVitalsCompact(float hp, float stam, float eitr, bool useDecimals)
        {
            var parts = new List<string>(3);
            if (hp >= 0.05f) parts.Add(useDecimals ? $"+{hp:0.0} HP" : $"+{Mathf.RoundToInt(hp)} HP");
            if (stam >= 0.05f) parts.Add(useDecimals ? $"+{stam:0.0} Stam" : $"+{Mathf.RoundToInt(stam)} Stam");
            if (eitr >= 0.05f) parts.Add(useDecimals ? $"+{eitr:0.0} Eitr" : $"+{Mathf.RoundToInt(eitr)} Eitr");
            return parts.Count > 0 ? string.Join(" • ", parts) : "No active pools";
        }
    }
}
