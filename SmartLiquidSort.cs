using System;
using System.Collections.Generic;
using HarmonyLib;
using Qud.UI;
using UnityEngine;
using XRL.UI;
using XRL.UI.Framework;
using XRL.World;
using XRL.World.Parts;

namespace SmartLiquidSort
{
    [HarmonyPatch(typeof(InventoryAndEquipmentStatusScreen))]
    public static class InventorySortPatches
    {
        private const string PrefKey = "SmartLiquidSort_Mode";
        private const InventoryAndEquipmentStatusScreen.SortMode SmartMode = (InventoryAndEquipmentStatusScreen.SortMode)2;

        // Словарь обработчиков сортировки для конкретных категорий инвентаря
        private static readonly Dictionary<string, Comparison<InventoryLineData>> CategoryComparers =
            new Dictionary<string, Comparison<InventoryLineData>>(StringComparer.OrdinalIgnoreCase)
            {
                { "Water Containers", CompareWaterContainers },
                { "Armor", CompareArmorAndClothes },
                { "Clothes", CompareArmorAndClothes },
                { "Shields", CompareArmorAndClothes },
                { "Melee Weapons", CompareMeleeWeapons },
                { "Missile Weapons", CompareMissileWeapons }
            };

        // 1. Восстанавливаем сохраненный режим сортировки при открытии экрана инвентаря
        [HarmonyPrefix]
        [HarmonyPatch(nameof(InventoryAndEquipmentStatusScreen.ShowScreen))]
        public static void ShowScreen_Prefix(InventoryAndEquipmentStatusScreen __instance)
        {
            int saved = PlayerPrefs.GetInt(PrefKey, (int)InventoryAndEquipmentStatusScreen.SortMode.Category);
            if (saved >= 0 && saved <= 2)
            {
                __instance.sortMode = (InventoryAndEquipmentStatusScreen.SortMode)saved;
            }
        }

        // 2. Перехватываем меню опций (Tab) и добавляем третий пункт Smart
        [HarmonyPrefix]
        [HarmonyPatch(nameof(InventoryAndEquipmentStatusScreen.HandleShowOptions))]
        public static bool HandleShowOptions_Prefix(InventoryAndEquipmentStatusScreen __instance)
        {
            ShowOptionsAsync(__instance);
            return false;
        }

        private static async void ShowOptionsAsync(InventoryAndEquipmentStatusScreen screen)
        {
            string equipOption = (screen.EquipmentMode == InventoryAndEquipmentStatusScreen.EQUIPMENT_MODE_PAPERDOLL)
                ? "Equipment View: {{W|Paperdoll}}/List"
                : "Equipment View: Paperdoll/{{W|List}}";

            string sortOption;
            if (screen.sortMode == InventoryAndEquipmentStatusScreen.SortMode.Category)
                sortOption = "Sort Mode: {{W|Category}}/A-Z/Smart";
            else if (screen.sortMode == InventoryAndEquipmentStatusScreen.SortMode.AZ)
                sortOption = "Sort Mode: Category/{{W|A-Z}}/Smart";
            else
                sortOption = "Sort Mode: Category/A-Z/{{W|Smart}}";

            string searchOption = (screen.SearchMode == InventoryAndEquipmentStatusScreen.SEARCH_MODE_STRICT)
                ? "Search Mode: {{W|Strict}}/Fuzzy"
                : "Search Mode: Strict/{{W|Fuzzy}}";

            int num = await Popup.PickOptionAsync(
                "Options",
                null,
                "",
                new string[] { equipOption, sortOption, searchOption },
                null, null, null, null, 0, 60, 0, -1, false, true, false, true
            );

            if (num == 0)
                screen.HandleToggleEquipmentMode();
            else if (num == 1)
                screen.HandleToggleSortMode();
            else if (num == 2)
                screen.HandleToggleSearchMode();
        }

        // 3. Циклическое переключение: Category -> A-Z -> Smart -> Category + сохранение
        [HarmonyPrefix]
        [HarmonyPatch(nameof(InventoryAndEquipmentStatusScreen.HandleToggleSortMode))]
        public static bool HandleToggleSortMode_Prefix(InventoryAndEquipmentStatusScreen __instance)
        {
            if (__instance.sortMode == InventoryAndEquipmentStatusScreen.SortMode.Category)
                __instance.sortMode = InventoryAndEquipmentStatusScreen.SortMode.AZ;
            else if (__instance.sortMode == InventoryAndEquipmentStatusScreen.SortMode.AZ)
                __instance.sortMode = SmartMode;
            else
                __instance.sortMode = InventoryAndEquipmentStatusScreen.SortMode.Category;

            PlayerPrefs.SetInt(PrefKey, (int)__instance.sortMode);
            PlayerPrefs.Save();

            __instance.UpdateViewFromData();
            return false;
        }

        // 4. Подменяем режим на Category перед построением списка, чтобы игра собрала категории и веса
        [HarmonyPrefix]
        [HarmonyPatch(nameof(InventoryAndEquipmentStatusScreen.UpdateViewFromData))]
        public static void UpdateViewFromData_Prefix(InventoryAndEquipmentStatusScreen __instance, out bool __state)
        {
            __state = (__instance.sortMode == SmartMode);
            if (__state)
            {
                __instance.sortMode = InventoryAndEquipmentStatusScreen.SortMode.Category;
            }
        }

        // 5. После построения списка пересортировываем все поддерживаемые категории и обновляем listItems
        [HarmonyPostfix]
        [HarmonyPatch(nameof(InventoryAndEquipmentStatusScreen.UpdateViewFromData))]
        public static void UpdateViewFromData_Postfix(
            InventoryAndEquipmentStatusScreen __instance,
            bool __state,
            Dictionary<string, List<InventoryLineData>> ___objectCategories,
            List<InventoryLineData> ___listItems)
        {
            if (!__state)
                return;

            __instance.sortMode = SmartMode;
            bool anyListUpdated = false;

            foreach (var kvp in CategoryComparers)
            {
                string categoryName = kvp.Key;
                Comparison<InventoryLineData> comparer = kvp.Value;

                List<InventoryLineData> lines;
                if (!___objectCategories.TryGetValue(categoryName, out lines) || lines.Count <= 1)
                    continue;

                lines.Sort(comparer);

                if (!__instance.isCollapsed(categoryName))
                {
                    int headerIndex = -1;
                    for (int i = 0; i < ___listItems.Count; i++)
                    {
                        if (___listItems[i].category && ___listItems[i].categoryName == categoryName)
                        {
                            headerIndex = i;
                            break;
                        }
                    }

                    if (headerIndex >= 0 && headerIndex + lines.Count < ___listItems.Count)
                    {
                        for (int i = 0; i < lines.Count; i++)
                        {
                            lines[i].categoryOffset = i + 1;
                            ___listItems[headerIndex + 1 + i] = lines[i];
                        }
                        anyListUpdated = true;
                    }
                }
            }

            if (anyListUpdated)
            {
                __instance.inventoryController.BeforeShow(___listItems);
            }
        }

        // ==================== 1. ЖИДКОСТИ (Water Containers) ====================

        private static int CompareWaterContainers(InventoryLineData a, InventoryLineData b)
        {
            XRL.World.GameObject goA = a?.go;
            XRL.World.GameObject goB = b?.go;

            if (goA == goB) return 0;
            if (goA == null) return 1;
            if (goB == null) return -1;

            LiquidVolume lvA = goA.LiquidVolume;
            LiquidVolume lvB = goB.LiquidVolume;

            if (lvA == null && lvB == null)
                return string.Compare(a.displayName, b.displayName, StringComparison.OrdinalIgnoreCase);
            if (lvA == null) return 1;
            if (lvB == null) return -1;

            int groupA = GetLiquidGroup(goA, lvA);
            int groupB = GetLiquidGroup(goB, lvB);
            if (groupA != groupB)
                return groupA.CompareTo(groupB);

            if (groupA == 0)
            {
                string primaryA = GetPrimaryLiquidSortName(lvA);
                string primaryB = GetPrimaryLiquidSortName(lvB);
                int primaryCmp = string.Compare(primaryA, primaryB, StringComparison.OrdinalIgnoreCase);
                if (primaryCmp != 0)
                    return primaryCmp;

                bool pureA = lvA.IsPure();
                bool pureB = lvB.IsPure();
                if (pureA != pureB)
                    return pureB.CompareTo(pureA);

                if (!pureA && !pureB)
                {
                    string fullA = lvA.GetLiquidName().Strip();
                    string fullB = lvB.GetLiquidName().Strip();
                    int fullCmp = string.Compare(fullA, fullB, StringComparison.OrdinalIgnoreCase);
                    if (fullCmp != 0)
                        return fullCmp;
                }
            }

            int volCmp = lvA.Volume.CompareTo(lvB.Volume);
            if (volCmp != 0)
                return volCmp;

            string containerA = goA.BaseDisplayNameStripped ?? goA.Blueprint ?? "";
            string containerB = goB.BaseDisplayNameStripped ?? goB.Blueprint ?? "";
            int containerCmp = string.Compare(containerA, containerB, StringComparison.OrdinalIgnoreCase);
            if (containerCmp != 0)
                return containerCmp;

            return string.Compare(a.displayName, b.displayName, StringComparison.OrdinalIgnoreCase);
        }

        private static int GetLiquidGroup(XRL.World.GameObject go, LiquidVolume lv)
        {
            if (lv.Volume <= 0)
                return 2;
            if (go.GetEpistemicStatus() == 0)
                return 1;
            return 0;
        }

        private static string GetPrimaryLiquidSortName(LiquidVolume lv)
        {
            var primary = lv.GetPrimaryLiquid();
            if (primary != null)
            {
                return primary.GetName(lv).Strip();
            }
            return lv.GetLiquidName().Strip();
        }

        // ==================== 2. БРОНЯ, ОДЕЖДА И ЩИТЫ ====================

        private static int CompareArmorAndClothes(InventoryLineData a, InventoryLineData b)
        {
            XRL.World.GameObject goA = a?.go;
            XRL.World.GameObject goB = b?.go;

            if (goA == goB) return 0;
            if (goA == null) return 1;
            if (goB == null) return -1;

            // Шаг 1: Слот надевания (Body, Head, Hands, Feet, Back, Arm, Face, Floating Nearby...)
            string slotA = GetArmorSlot(goA);
            string slotB = GetArmorSlot(goB);
            int slotCmp = string.Compare(slotA, slotB, StringComparison.OrdinalIgnoreCase);
            if (slotCmp != 0)
                return slotCmp;

            // Шаг 2: Базовый предмет без модов (группирует по материалу и типу: leather boots, steel boots, carbide boots)
            return CompareBaseAndMods(goA, goB, a.displayName, b.displayName);
        }

        private static string GetArmorSlot(XRL.World.GameObject go)
        {
            Armor armor = go.GetPart<Armor>();
            if (armor != null && !string.IsNullOrEmpty(armor.WornOn))
                return armor.WornOn;

            Shield shield = go.GetPart<Shield>();
            if (shield != null && !string.IsNullOrEmpty(shield.WornOn))
                return shield.WornOn;

            if (!string.IsNullOrEmpty(go.UsesSlots))
                return go.UsesSlots;

            return "Body";
        }

        // ==================== 3. ОРУЖИЕ (Ближний и дальний бой) ====================

        private static int CompareMeleeWeapons(InventoryLineData a, InventoryLineData b)
        {
            XRL.World.GameObject goA = a?.go;
            XRL.World.GameObject goB = b?.go;

            if (goA == goB) return 0;
            if (goA == null) return 1;
            if (goB == null) return -1;

            // Шаг 1: Класс оружия по навыку (Axe, Cudgel, LongBlades, ShortBlades)
            MeleeWeapon mwA = goA.GetPart<MeleeWeapon>();
            MeleeWeapon mwB = goB.GetPart<MeleeWeapon>();
            string skillA = mwA?.Skill ?? "Other";
            string skillB = mwB?.Skill ?? "Other";
            int skillCmp = string.Compare(skillA, skillB, StringComparison.OrdinalIgnoreCase);
            if (skillCmp != 0)
                return skillCmp;

            // Шаг 2: Базовый предмет без модов (материал + тип), затем моды (sharp, painted, engraved...)
            return CompareBaseAndMods(goA, goB, a.displayName, b.displayName);
        }

        private static int CompareMissileWeapons(InventoryLineData a, InventoryLineData b)
        {
            XRL.World.GameObject goA = a?.go;
            XRL.World.GameObject goB = b?.go;

            if (goA == goB) return 0;
            if (goA == null) return 1;
            if (goB == null) return -1;

            // Шаг 1: Класс стрелкового оружия (Bow, HeavyWeapons, Pistol, Rifle)
            MissileWeapon rwA = goA.GetPart<MissileWeapon>();
            MissileWeapon rwB = goB.GetPart<MissileWeapon>();
            string skillA = rwA?.Skill ?? "Other";
            string skillB = rwB?.Skill ?? "Other";
            int skillCmp = string.Compare(skillA, skillB, StringComparison.OrdinalIgnoreCase);
            if (skillCmp != 0)
                return skillCmp;

            // Шаг 2: Базовый предмет без модов, затем моды
            return CompareBaseAndMods(goA, goB, a.displayName, b.displayName);
        }

        // Общее сравнение: сначала по базовому названию (материал + тип без модов),
        // затем по полному имени с модами (обычный предмет -> sharp / painted / engraved)
        private static int CompareBaseAndMods(XRL.World.GameObject goA, XRL.World.GameObject goB, string rawDisplayA, string rawDisplayB)
        {
            string baseA = goA.BaseDisplayNameStripped ?? goA.Blueprint ?? "";
            string baseB = goB.BaseDisplayNameStripped ?? goB.Blueprint ?? "";
            int baseCmp = string.Compare(baseA, baseB, StringComparison.OrdinalIgnoreCase);
            if (baseCmp != 0)
                return baseCmp;

            string fullA = goA.DisplayNameStripped ?? rawDisplayA ?? "";
            string fullB = goB.DisplayNameStripped ?? rawDisplayB ?? "";
            return string.Compare(fullA, fullB, StringComparison.OrdinalIgnoreCase);
        }
    }
}
