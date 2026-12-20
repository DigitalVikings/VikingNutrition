using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using VikingLib.Prefabs;
using VikingLib.Stats;
using VikingLib.UI.Hub;
using VikingLib.UI.Hub.Core;
using VikingLib.UI.Tooltip;
using VikingNutrition.Achievements;
using VikingNutrition.Configuration;
using VikingNutrition.Core;
using VikingNutrition.Data;
using VikingNutrition.UI;

namespace VikingNutrition
{
    [BepInPlugin(ModGuid, ModName, ModVersion)]
    [BepInDependency("com.digitalvikings.vikinglib")]
    [BepInDependency(Jotunn.Main.ModGuid)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string ModGuid = "com.digitalvikings.vikingnutrition";
        public const string ModName = "VikingNutrition";
        public const string ModVersion = "0.1.1";

        public static ManualLogSource Log { get; private set; } = null!;

        private Harmony? _harmony;
        private NutritionFoodBaseModifier? _foodBaseModifier;
        private NutritionHubTab? _nutritionHubTab;
        private NutritionTooltipContributor? _tooltipContributor;
        private bool _openedInventoryForHotkey;

        private void Awake()
        {
            Log = Logger;

            ModConfig.Init(Config);
            ModConfig.OnConfigChanged += HandleConfigChanged;

            FoodCatalog.Initialize();
            AchievementManager.Initialize();

            _foodBaseModifier = new NutritionFoodBaseModifier();
            FoodModifierRegistry.Register(_foodBaseModifier, priority: 0);

            _nutritionHubTab = new NutritionHubTab();
            SyncHubTabRegistration();

            _tooltipContributor = new NutritionTooltipContributor();
            TooltipDocumentPipeline.RegisterContributor(_tooltipContributor);

            CharacterStatsHubTab.OnCollectVitalSources += HandleCollectVitalSources;
            PrefabModifierRegistry.OnObjectDBReady += FoodCatalog.ScanObjectDB;

            _harmony = new Harmony(ModGuid);
            _harmony.PatchAll();

            Log.LogInfo($"[{ModName}] v{ModVersion} initialized ({FoodCatalog.Count} curated foods, {AchievementCatalog.Count} achievements loaded).");
        }

        private void Update()
        {
            if (ModConfig.Enabled == null || !ModConfig.Enabled.Value) return;
            if (ModConfig.HubHotkey == null) return;

            KeyCode hotkey = ModConfig.HubHotkey.Value;
            if (hotkey == KeyCode.None || !Input.GetKeyDown(hotkey)) return;

            if (Player.m_localPlayer == null) return;
            if (Chat.instance != null && Chat.instance.HasFocus()) return;
            if (Console.IsVisible() || TextInput.IsVisible()) return;
            if (Menu.IsVisible() || Minimap.IsOpen()) return;

            if (VikingHubRegistry.IsOpen)
            {
                if (string.Equals(VikingHubRegistry.ActiveTabId, NutritionHubTab.TabId, StringComparison.OrdinalIgnoreCase))
                {
                    VikingHubRegistry.CloseHub();
                    if (_openedInventoryForHotkey)
                    {
                        _openedInventoryForHotkey = false;
                        InventoryGui.instance?.Hide();
                    }
                }
                else
                {
                    VikingHubRegistry.SwitchTab(NutritionHubTab.TabId);
                }
            }
            else
            {
                bool inventoryWasOpen = InventoryGui.IsVisible();
                if (!inventoryWasOpen && InventoryGui.instance != null)
                {
                    InventoryGui.instance.Show(null);
                    _openedInventoryForHotkey = true;
                }
                else
                {
                    _openedInventoryForHotkey = false;
                }

                VikingHubRegistry.OpenHub(NutritionHubTab.TabId);
            }
        }

        private void OnDestroy()
        {
            CharacterStatsHubTab.OnCollectVitalSources -= HandleCollectVitalSources;
            ModConfig.OnConfigChanged -= HandleConfigChanged;

            VikingHubRegistry.UnregisterTab(NutritionHubTab.TabId);
            _nutritionHubTab?.Dispose();
            _nutritionHubTab = null;

            if (_tooltipContributor != null)
            {
                TooltipDocumentPipeline.UnregisterContributor(_tooltipContributor);
                _tooltipContributor = null;
            }

            AchievementManager.Shutdown();

            if (_foodBaseModifier != null)
            {
                FoodModifierRegistry.Unregister(_foodBaseModifier);
                _foodBaseModifier = null;
            }

            if (Player.m_localPlayer != null)
            {
                NutritionManager.ClearAllNutritionModifiers(Player.m_localPlayer);
            }

            _harmony?.UnpatchSelf();
            _harmony = null;
        }

        private void SyncHubTabRegistration()
        {
            if (_nutritionHubTab == null) return;

            if (ModConfig.Enabled.Value)
            {
                VikingHubRegistry.RegisterTab(_nutritionHubTab);
            }
            else
            {
                VikingHubRegistry.UnregisterTab(NutritionHubTab.TabId);
            }
        }

        private static void HandleCollectVitalSources(Player player, string vitalKey, List<StatBreakdownEntry> entries)
        {
            if (player == null || !ModConfig.Enabled.Value) return;

            float bonus = 0f;
            var activeEchoes = NutritionManager.GetActiveEchoes(player);
            var achAdditive = new Dictionary<CharacterStatType, float>();
            var achResist = new Dictionary<CharacterStatType, float>();
            AchievementManager.CollectActiveBonuses(player, achAdditive, achResist);

            string unit;
            switch (vitalKey)
            {
                case "Health":
                    unit = "HP";
                    if (ModConfig.EnableLongHorizonEchoes.Value)
                    {
                        for (int i = 0; i < activeEchoes.Count; i++) bonus += activeEchoes[i].LiveHealth;
                    }
                    if (achAdditive.TryGetValue(CharacterStatType.MaxHealth, out float achHp)) bonus += achHp;
                    break;

                case "Stamina":
                    unit = "pts";
                    if (ModConfig.EnableLongHorizonEchoes.Value)
                    {
                        for (int i = 0; i < activeEchoes.Count; i++) bonus += activeEchoes[i].LiveStamina;
                    }
                    if (achAdditive.TryGetValue(CharacterStatType.MaxStamina, out float achStam)) bonus += achStam;
                    break;

                case "Eitr":
                    unit = "pts";
                    if (ModConfig.EnableLongHorizonEchoes.Value)
                    {
                        for (int i = 0; i < activeEchoes.Count; i++) bonus += activeEchoes[i].LiveEitr;
                    }
                    if (achAdditive.TryGetValue(CharacterStatType.MaxEitr, out float achEitr)) bonus += achEitr;
                    break;

                default:
                    return;
            }

            if (bonus >= 0.05f)
            {
                entries.Add(new StatBreakdownEntry("Nourishment", $"+{bonus:F0} {unit}", "positive"));
            }
        }

        private void HandleConfigChanged()
        {
            SyncHubTabRegistration();

            var player = Player.m_localPlayer;
            if (player != null)
            {
                NutritionManager.ForceRefresh(player);
                if (ModConfig.Enabled.Value && ModConfig.EnableAchievements.Value)
                {
                    AchievementManager.EvaluatePlayer(player, allowToasts: false);
                }
                else
                {
                    AchievementManager.ClearModifiers(player);
                }
            }

            if (VikingHubRegistry.IsOpen)
            {
                VikingHubRegistry.RefreshActiveTab();
            }
        }
    }
}
