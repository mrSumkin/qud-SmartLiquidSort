using System;
using System.Collections.Generic;
using ConsoleLib.Console;
using HarmonyLib;
using Qud.UI;
using UnityEngine;
using XRL.UI;
using XRL.UI.Framework;
using XRL.World;
using XRL.World.Parts;


namespace SmartLiquidSort
{
    // ����� ���������� ��� GameObject, ������������ � � ���������, � � ��������/��������
    public static class SmartItemComparer
    {
        private static readonly Dictionary<string, Comparison<XRL.World.GameObject>> CategoryComparers =
            new Dictionary<string, Comparison<XRL.World.GameObject>>(StringComparer.OrdinalIgnoreCase)
            {
                { "Water Containers", CompareWaterContainers },
                { "Armor", CompareArmorAndClothes },
                { "Clothes", CompareArmorAndClothes },
                { "Shields", CompareArmorAndClothes },
                { "Melee Weapons", CompareMeleeWeapons },
                { "Missile Weapons", CompareMissileWeapons },
                { "Food", CompareFood }
            };

        public static bool HasCustomSort(string categoryName)
        {
            return !string.IsNullOrEmpty(categoryName) && CategoryComparers.ContainsKey(categoryName);
        }

        public static int CompareInCategory(string categoryName, XRL.World.GameObject goA, XRL.World.GameObject goB)
        {
            if (goA == goB) return 0;
            if (goA == null) return 1;
            if (goB == null) return -1;

            Comparison<XRL.World.GameObject> comparer;
            if (!string.IsNullOrEmpty(categoryName) && CategoryComparers.TryGetValue(categoryName, out comparer))
            {
                return comparer(goA, goB);
            }

            // ��� ���� ��������� ��������� � ����������� ���������� �� ������������� �����
            return string.Compare(goA.DisplayName, goB.DisplayName, StringComparison.Ordinal);
        }

        // ==================== 1. �������� (Water Containers) ====================

        private static int CompareWaterContainers(XRL.World.GameObject goA, XRL.World.GameObject goB)
        {
            LiquidVolume lvA = goA.LiquidVolume;
            LiquidVolume lvB = goB.LiquidVolume;

            if (lvA == null && lvB == null)
                return string.Compare(goA.DisplayName, goB.DisplayName, StringComparison.OrdinalIgnoreCase);
            if (lvA == null) return 1;
            if (lvB == null) return -1;

            // ��� 1: ������ ������� (0 = ����������, 1 = ������������, 2 = ������)
            int groupA = GetLiquidGroup(goA, lvA);
            int groupB = GetLiquidGroup(goB, lvB);
            if (groupA != groupB)
                return groupA.CompareTo(groupB);

            // ��� 2: ��� �������� ��� ���������� ��������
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

            // ��� 3: ����� �������� �� ����������� (1 -> 32 -> 64)
            int volCmp = lvA.Volume.CompareTo(lvB.Volume);
            if (volCmp != 0)
                return volCmp;

            // ��� 4: ��� ���������� �� ��������
            string containerA = goA.BaseDisplayNameStripped ?? goA.Blueprint ?? "";
            string containerB = goB.BaseDisplayNameStripped ?? goB.Blueprint ?? "";
            int containerCmp = string.Compare(containerA, containerB, StringComparison.OrdinalIgnoreCase);
            if (containerCmp != 0)
                return containerCmp;

            return string.Compare(goA.DisplayName, goB.DisplayName, StringComparison.OrdinalIgnoreCase);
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

        // ==================== 2. �����, ������ � ���� ====================

        private static int CompareArmorAndClothes(XRL.World.GameObject goA, XRL.World.GameObject goB)
        {
            string slotA = GetArmorSlot(goA);
            string slotB = GetArmorSlot(goB);
            int slotCmp = string.Compare(slotA, slotB, StringComparison.OrdinalIgnoreCase);
            if (slotCmp != 0)
                return slotCmp;

            return CompareBaseAndMods(goA, goB);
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

        // ==================== 3. ������ (������� � ������� ���) ====================

        private static int CompareMeleeWeapons(XRL.World.GameObject goA, XRL.World.GameObject goB)
        {
            MeleeWeapon mwA = goA.GetPart<MeleeWeapon>();
            MeleeWeapon mwB = goB.GetPart<MeleeWeapon>();
            string skillA = mwA?.Skill ?? "Other";
            string skillB = mwB?.Skill ?? "Other";
            int skillCmp = string.Compare(skillA, skillB, StringComparison.OrdinalIgnoreCase);
            if (skillCmp != 0)
                return skillCmp;

            return CompareBaseAndMods(goA, goB);
        }

        private static int CompareMissileWeapons(XRL.World.GameObject goA, XRL.World.GameObject goB)
        {
            MissileWeapon rwA = goA.GetPart<MissileWeapon>();
            MissileWeapon rwB = goB.GetPart<MissileWeapon>();
            string skillA = rwA?.Skill ?? "Other";
            string skillB = rwB?.Skill ?? "Other";
            int skillCmp = string.Compare(skillA, skillB, StringComparison.OrdinalIgnoreCase);
            if (skillCmp != 0)
                return skillCmp;

            return CompareBaseAndMods(goA, goB);
        }

        private static int CompareBaseAndMods(XRL.World.GameObject goA, XRL.World.GameObject goB)
        {
            string baseA = goA.BaseDisplayNameStripped ?? goA.Blueprint ?? "";
            string baseB = goB.BaseDisplayNameStripped ?? goB.Blueprint ?? "";
            int baseCmp = string.Compare(baseA, baseB, StringComparison.OrdinalIgnoreCase);
            if (baseCmp != 0)
                return baseCmp;

            string fullA = goA.DisplayNameStripped ?? goA.DisplayName ?? "";
            string fullB = goB.DisplayNameStripped ?? goB.DisplayName ?? "";
            return string.Compare(fullA, fullB, StringComparison.OrdinalIgnoreCase);
        }

        // ==================== 4. ЕДА И ИНГРЕДИЕНТЫ (Food) ====================
        private static int CompareFood(XRL.World.GameObject goA, XRL.World.GameObject goB)
        {
            PreparedCookingIngredient ingA = goA.GetPart<PreparedCookingIngredient>();
            PreparedCookingIngredient ingB = goB.GetPart<PreparedCookingIngredient>();

            bool hasDomainA = ingA != null && !string.IsNullOrEmpty(ingA.type);
            bool hasDomainB = ingB != null && !string.IsNullOrEmpty(ingB.type);

            // Шаг 1: Кулинарные ингредиенты идут выше обычной еды
            if (hasDomainA != hasDomainB)
                return hasDomainB.CompareTo(hasDomainA);

            // Шаг 2: Группировка по кулинарному домену/эффекту (PreparedCookingIngredient.type)
            if (hasDomainA && hasDomainB)
            {
                int domainCmp = string.Compare(ingA.type, ingB.type, StringComparison.OrdinalIgnoreCase);
                if (domainCmp != 0)
                    return domainCmp;
            }

            // Шаг 3: Подтип заготовки (0 = jerky, 1 = сырое мясо, 2 = остальное)
            int subTypeA = GetFoodSubType(goA);
            int subTypeB = GetFoodSubType(goB);
            if (subTypeA != subTypeB)
                return subTypeA.CompareTo(subTypeB);

            // Шаг 4: Базовое имя без цветовых тегов и количества порций
            return CompareBaseAndMods(goA, goB);
        }

        private static int GetFoodSubType(XRL.World.GameObject go)
        {
            string baseName = go.BaseDisplayNameStripped ?? "";
            if (baseName.IndexOf("jerky", StringComparison.OrdinalIgnoreCase) >= 0)
                return 0;
            if (baseName.StartsWith("raw ", StringComparison.OrdinalIgnoreCase) || go.HasPart<PreservableItem>())
                return 1;
            return 2;
        }

    }

    // ==================== ����� ��� ������ ��������� ====================

    [HarmonyPatch(typeof(InventoryAndEquipmentStatusScreen))]
    public static class InventorySortPatches
    {
        private const string PrefKey = "SmartLiquidSort_Mode";
        private const InventoryAndEquipmentStatusScreen.SortMode SmartMode = (InventoryAndEquipmentStatusScreen.SortMode)2;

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

            foreach (var kvp in ___objectCategories)
            {
                string categoryName = kvp.Key;
                List<InventoryLineData> lines = kvp.Value;

                if (!SmartItemComparer.HasCustomSort(categoryName) || lines.Count <= 1)
                    continue;

                lines.Sort((a, b) => SmartItemComparer.CompareInCategory(categoryName, a?.go, b?.go));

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
    }

    // ==================== ����� ��� ���� �������� � �������� ====================

    [HarmonyPatch(typeof(TradeScreen))]
    public static class TradeSortPatches
    {
        private const string TradePrefKey = "SmartLiquidSort_TradeMode";
        private const TradeScreen.SortMode SmartMode = (TradeScreen.SortMode)2;

        // 1. ��������������� ����������� ����� ��� �������� ���� �������� / �������
        [HarmonyPrefix]
        [HarmonyPatch("showScreen")]
        public static void showScreen_Prefix(TradeScreen __instance)
        {
            int saved = PlayerPrefs.GetInt(TradePrefKey, (int)TradeScreen.SortMode.Category);
            if (saved >= 0 && saved <= 2)
            {
                __instance.sortMode = (TradeScreen.SortMode)saved;
            }
        }

        // 2. ��������� ������� ������ ���������� � ������ ������: sort: a-z/by class/smart
        [HarmonyPrefix]
        [HarmonyPatch(nameof(TradeScreen.sortModeDescription), MethodType.Getter)]
        public static bool sortModeDescription_Prefix(ref string __result)
        {
            var mode = SingletonWindowBase<TradeScreen>.instance.sortMode;
            __result = "sort: "
                + Markup.Color((mode == TradeScreen.SortMode.AZ) ? "w" : "y", "a-z") + "/"
                + Markup.Color((mode == TradeScreen.SortMode.Category) ? "w" : "y", "by class") + "/"
                + Markup.Color((mode == SmartMode) ? "w" : "y", "smart");
            return false;
        }

        // 3. ������������� ������� TOGGLE_SORT (Ctrl+Tab) � ������ 3 ������ � �����������
        [HarmonyPrefix]
        [HarmonyPatch(nameof(TradeScreen.HandleMenuOption))]
        public static bool HandleMenuOption_Prefix(TradeScreen __instance, FrameworkDataElement element)
        {
            if (element == TradeScreen.TOGGLE_SORT)
            {
                if (__instance.sortMode == TradeScreen.SortMode.Category)
                    __instance.sortMode = TradeScreen.SortMode.AZ;
                else if (__instance.sortMode == TradeScreen.SortMode.AZ)
                    __instance.sortMode = SmartMode;
                else
                    __instance.sortMode = TradeScreen.SortMode.Category;

                PlayerPrefs.SetInt(TradePrefKey, (int)__instance.sortMode);
                PlayerPrefs.Save();

                __instance.BeforeShow();
                return false;
            }
            return true;
        }

        // 4. ��������� ����� �� Category ����� ����������� ����� �������
        [HarmonyPrefix]
        [HarmonyPatch(nameof(TradeScreen.UpdateViewFromData))]
        public static void UpdateViewFromData_Prefix(TradeScreen __instance, out bool __state)
        {
            __state = (__instance.sortMode == SmartMode);
            if (__state)
            {
                __instance.sortMode = TradeScreen.SortMode.Category;
            }
        }

        // 5. ����� ���������� ����������������� �������� � ����� ������� (j = 0 ������/��������, j = 1 �����)
        [HarmonyPostfix]
        [HarmonyPatch(nameof(TradeScreen.UpdateViewFromData))]
        public static void UpdateViewFromData_Postfix(TradeScreen __instance, bool __state)
        {
            if (!__state)
                return;

            __instance.sortMode = SmartMode;

            for (int side = 0; side < 2; side++)
            {
                var dictionary = __instance.objectCategories[side];
                var listItems = __instance.listItems[side];
                bool sideUpdated = false;

                foreach (var kvp in dictionary)
                {
                    string categoryName = kvp.Key;
                    List<TradeEntry> entries = kvp.Value;

                    if (entries.Count <= 1)
                        continue;

                    // ��������� ��� ��������� � ������ Smart:
                    // ���� ������� ��������� � �� SmartItemComparer, ��������� � �� �������� (������ ���������� ����)
                    entries.Sort((a, b) => SmartItemComparer.CompareInCategory(categoryName, a?.GO, b?.GO));

                    if (!__instance.isCollapsed(side, categoryName))
                    {
                        int headerIndex = -1;
                        for (int i = 0; i < listItems.Count; i++)
                        {
                            if (listItems[i].type == TradeLineDataType.Category && listItems[i].category == categoryName)
                            {
                                headerIndex = i;
                                break;
                            }
                        }

                        if (headerIndex >= 0 && headerIndex + entries.Count < listItems.Count)
                        {
                            for (int i = 0; i < entries.Count; i++)
                            {
                                TradeLineData lineData = listItems[headerIndex + 1 + i];
                                TradeEntry entry = entries[i];

                                lineData.set(
                                    side,
                                    TradeLineDataType.Item,
                                    TradeLineDataStyle.Interact,
                                    entry.GO,
                                    entry,
                                    side == 0,
                                    __instance.howManySelected(entry.GO),
                                    categoryName,
                                    false,
                                    true,
                                    '\0',
                                    null
                                );
                            }
                            sideUpdated = true;
                        }
                    }
                }

                if (sideUpdated)
                {
                    var scroller = __instance.scrollerControllers[side];
                    scroller.BeforeShow(listItems);
                    foreach (var child in scroller.selectionClones)
                    {
                        var tradeLine = child.GetComponent<TradeLine>();
                        if (tradeLine != null)
                        {
                            tradeLine.screen = __instance;
                        }
                    }
                }
            }

            // ��������� ����� ������ ���������� �� ������ ������
            TradeScreen.TOGGLE_SORT.Description = TradeScreen.sortModeDescription;
            __instance.UpdateMenuBars();
        }
    }

    // ==================== ПАТЧИ ДЛЯ ОКНА ВЫБОРА ПРЕДМЕТОВ И СУНДУКОВ ====================

    [HarmonyPatch(typeof(PickGameObjectScreen))]
    public static class PickGameObjectSortPatches
    {
        private const string PickLootPrefKey = "SmartLiquidSort_PickLootMode";
        private const string PickEquipPrefKey = "SmartLiquidSort_PickEquipMode";
        private const PickGameObjectScreen.SortMode SmartMode = (PickGameObjectScreen.SortMode)2;

        private static string GetPrefKey(PickItem.PickItemDialogStyle style)
        {
            return (style == PickItem.PickItemDialogStyle.GetItemDialog) ? PickLootPrefKey : PickEquipPrefKey;
        }

        // 1. Восстанавливаем сохраненный режим при открытии окна
        [HarmonyPrefix]
        [HarmonyPatch("showScreen")]
        public static void showScreen_Prefix(PickGameObjectScreen __instance, PickItem.PickItemDialogStyle Style)
        {
            int saved = PlayerPrefs.GetInt(GetPrefKey(Style), (int)PickGameObjectScreen.SortMode.Category);
            if (saved >= 0 && saved <= 2)
            {
                __instance.sortMode = (PickGameObjectScreen.SortMode)saved;
            }
        }

        // 2. Обновляем подпись кнопки сортировки в нижней панели: sort: a-z/by class/smart (или list/by class/smart)
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PickGameObjectScreen.sortModeDescription), MethodType.Getter)]
        public static bool sortModeDescription_Prefix(ref string __result)
        {
            var mode = SingletonWindowBase<PickGameObjectScreen>.instance.sortMode;
            __result = "sort: "
                + Markup.Color((mode == PickGameObjectScreen.SortMode.AZ) ? "w" : "y", PickGameObjectScreen.PreserveOrder ? "list" : "a-z") + "/"
                + Markup.Color((mode == PickGameObjectScreen.SortMode.Category) ? "w" : "y", "by class") + "/"
                + Markup.Color((mode == SmartMode) ? "w" : "y", "smart");
            return false;
        }

        // 3. Перехватываем кнопку TOGGLE_SORT (Num 7 / Page Left) и крутим 3 режима с сохранением
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PickGameObjectScreen.HandleMenuOption))]
        public static bool HandleMenuOption_Prefix(PickGameObjectScreen __instance, FrameworkDataElement element)
        {
            if (element == PickGameObjectScreen.TOGGLE_SORT)
            {
                if (__instance.sortMode == PickGameObjectScreen.SortMode.Category)
                    __instance.sortMode = PickGameObjectScreen.SortMode.AZ;
                else if (__instance.sortMode == PickGameObjectScreen.SortMode.AZ)
                    __instance.sortMode = SmartMode;
                else
                    __instance.sortMode = PickGameObjectScreen.SortMode.Category;

                PlayerPrefs.SetInt(GetPrefKey(__instance.style), (int)__instance.sortMode);
                PlayerPrefs.Save();

                __instance.BeforeShow(false);
                return false;
            }
            return true;
        }

        // 4. Формируем список в режиме Smart: группировка по категориям + SmartItemComparer + корректные горячие клавиши
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PickGameObjectScreen.UpdateViewFromData))]
        public static bool UpdateViewFromData_Prefix(
            PickGameObjectScreen __instance,
            bool Reentry,
            List<UnityEngine.KeyCode> ___hotkeySpread)
        {
            if (__instance.sortMode != SmartMode)
                return true;

            int selectedPosition = __instance.itemScrollerController.selectedPosition;
            if (__instance.listItems == null)
            {
                __instance.listItems = new List<PickGameObjectLineData>();
            }
            __instance.listItems.ForEach(delegate(PickGameObjectLineData i)
            {
                i.free();
            });
            __instance.listItems.Clear();
            __instance.nameCache.Clear();
            __instance.categoryCache.Clear();
            __instance.usedCategories.Clear();

            foreach (KeyValuePair<string, List<XRL.World.GameObject>> kvp in __instance.objectCategories)
            {
                kvp.Value.Clear();
            }

            foreach (XRL.World.GameObject go in __instance.rawGameObjects)
            {
                string inventoryCategory = go.GetInventoryCategory(false);
                if (!__instance.categoryCache.ContainsKey(go))
                {
                    __instance.categoryCache.Add(go, inventoryCategory);
                }
                if (!__instance.objectCategories.ContainsKey(inventoryCategory))
                {
                    __instance.objectCategories.Add(inventoryCategory, new List<XRL.World.GameObject>());
                }
                __instance.objectCategories[inventoryCategory].Add(go);
                if (!__instance.usedCategories.Contains(inventoryCategory))
                {
                    __instance.usedCategories.Add(inventoryCategory);
                }
            }

            if (!PickGameObjectScreen.PreserveOrder)
            {
                __instance.usedCategories.Sort();
            }

            int num = 0;
            foreach (string categoryName in __instance.usedCategories)
            {
                char catHotkey = (___hotkeySpread.Count <= num) ? '\0' : Keyboard.ConvertKeycodeToLowercaseChar(___hotkeySpread[num]);
                string catHotkeyDesc = (catHotkey == '\0') ? "" : catHotkey.ToString();

                __instance.listItems.Add(PooledFrameworkDataElement<PickGameObjectLineData>.next().set(
                    PickGameObjectLineDataType.Category,
                    PickGameObjectLineDataStyle.Interact,
                    null,
                    categoryName,
                    __instance.isCollapsed(categoryName),
                    false,
                    catHotkey,
                    catHotkeyDesc
                ));
                num++;

                if (!__instance.isCollapsed(categoryName))
                {
                    List<XRL.World.GameObject> itemsInCategory = __instance.objectCategories[categoryName];
                    if (itemsInCategory.Count > 1)
                    {
                        itemsInCategory.Sort((a, b) => SmartItemComparer.CompareInCategory(categoryName, a, b));
                    }

                    foreach (XRL.World.GameObject go in itemsInCategory)
                    {
                        char itemHotkey = (___hotkeySpread.Count <= num) ? '\0' : Keyboard.ConvertKeycodeToLowercaseChar(___hotkeySpread[num]);
                        string itemHotkeyDesc = (itemHotkey == '\0') ? "" : itemHotkey.ToString();

                        __instance.listItems.Add(PooledFrameworkDataElement<PickGameObjectLineData>.next().set(
                            PickGameObjectLineDataType.Item,
                            PickGameObjectLineDataStyle.Interact,
                            go,
                            categoryName,
                            false,
                            true,
                            itemHotkey,
                            itemHotkeyDesc
                        ));
                        num++;
                    }
                }
            }

            __instance.itemScrollerController.BeforeShow(__instance.listItems);

            if (Reentry)
            {
                int pos = Math.Max(0, Math.Min(selectedPosition, __instance.listItems.Count - 1));
                __instance.itemScrollerController.selectedPosition = pos;
                __instance.itemScrollerController.scrollContext.SelectIndex(pos);
                __instance.itemScrollerController.ScrollSelectedIntoView();
            }
            else if (__instance.listItems.Count > 0)
            {
                int firstItemIndex = __instance.listItems.FindIndex((PickGameObjectLineData i) => i.go != null);
                firstItemIndex = Math.Max(0, Math.Min(firstItemIndex, __instance.listItems.Count - 1));
                __instance.itemScrollerController.selectedPosition = firstItemIndex;
                __instance.itemScrollerController.scrollContext.SelectIndex(firstItemIndex);
                __instance.itemScrollerController.ScrollSelectedIntoView();
            }

            foreach (FrameworkUnityScrollChild child in __instance.itemScrollerController.selectionClones)
            {
                child.GetComponent<PickGameObjectLine>().screen = __instance;
            }

            return false;
        }
    }

}
