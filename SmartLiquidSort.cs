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
            return false; // отменяем оригинальный метод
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

        // 5. После построения списка пересортировываем "Water Containers" и обновляем listItems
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

            // Возвращаем наш режим обратно в поле класса
            __instance.sortMode = SmartMode;

            const string targetCategory = "Water Containers";
            List<InventoryLineData> containerLines;
            if (!___objectCategories.TryGetValue(targetCategory, out containerLines) || containerLines.Count <= 1)
                return;

            // Сортируем элементы внутри категории "Water Containers" по нашему алгоритму
            containerLines.Sort(CompareWaterContainers);

            // Если категория развернута в UI, перезаписываем ее элементы в общем списке listItems
            if (!__instance.isCollapsed(targetCategory))
            {
                int headerIndex = -1;
                for (int i = 0; i < ___listItems.Count; i++)
                {
                    if (___listItems[i].category && ___listItems[i].categoryName == targetCategory)
                    {
                        headerIndex = i;
                        break;
                    }
                }

                if (headerIndex >= 0 && headerIndex + containerLines.Count < ___listItems.Count)
                {
                    for (int i = 0; i < containerLines.Count; i++)
                    {
                        containerLines[i].categoryOffset = i + 1;
                        ___listItems[headerIndex + 1 + i] = containerLines[i];
                    }

                    // Передаем обновленный список контроллеру прокрутки
                    __instance.inventoryController.BeforeShow(___listItems);
                }
            }
        }

        private static int CompareWaterContainers(InventoryLineData a, InventoryLineData b)
        {
            XRL.World.GameObject goA = a?.go;
            XRL.World.GameObject goB = b?.go;

            if (goA == goB) return 0;
            if (goA == null) return 1;
            if (goB == null) return -1;

            LiquidVolume lvA = goA.LiquidVolume;
            LiquidVolume lvB = goB.LiquidVolume;

            // Предметы без LiquidVolume (если вдруг попали в категорию) отправляем в самый низ
            if (lvA == null && lvB == null)
                return string.Compare(a.displayName, b.displayName, StringComparison.OrdinalIgnoreCase);
            if (lvA == null) return 1;
            if (lvB == null) return -1;

            // Шаг 1: Группа статуса (0 = опознанная жидкость, 1 = неопознанная, 2 = пустая тара)
            int groupA = GetLiquidGroup(goA, lvA);
            int groupB = GetLiquidGroup(goB, lvB);
            if (groupA != groupB)
                return groupA.CompareTo(groupB);

            // Шаг 2: Для опознанных жидкостей (группа 0) — группировка по типу жидкости
            if (groupA == 0)
            {
                string primaryA = GetPrimaryLiquidSortName(lvA);
                string primaryB = GetPrimaryLiquidSortName(lvB);
                int primaryCmp = string.Compare(primaryA, primaryB, StringComparison.OrdinalIgnoreCase);
                if (primaryCmp != 0)
                    return primaryCmp;

                // Чистые жидкости идут перед смесями на той же основе (water перед salty water)
                bool pureA = lvA.IsPure();
                bool pureB = lvB.IsPure();
                if (pureA != pureB)
                    return pureB.CompareTo(pureA); // true (-1) выше false (1)

                // Разные смеси с одинаковой основой группируем по полному названию смеси
                if (!pureA && !pureB)
                {
                    string fullA = lvA.GetLiquidName().Strip();
                    string fullB = lvB.GetLiquidName().Strip();
                    int fullCmp = string.Compare(fullA, fullB, StringComparison.OrdinalIgnoreCase);
                    if (fullCmp != 0)
                        return fullCmp;
                }
            }

            // Шаг 3: Объем жидкости по возрастанию (1 -> 32 -> 64; полные ниже)
            int volCmp = lvA.Volume.CompareTo(lvB.Volume);
            if (volCmp != 0)
                return volCmp;

            // Шаг 4: Тип контейнера по алфавиту (canteen, phial, waterskin и т.д.)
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
                return 2; // Пустые емкости
            if (go.GetEpistemicStatus() == 0)
                return 1; // Неопознанные емкости с жидкостью
            return 0;     // Опознанные емкости с жидкостью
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
    }
}
