using System;
using System.Collections.Generic;
using UnityEngine;

namespace HaldorOverhaul
{
    internal static partial class UIManager
    {
        private static List<NavigationEntry> BuildBuyNavigation(List<GameObject> buyList)
        {
            List<NavigationEntry> entries = new List<NavigationEntry>();
            if (buyList == null || buyList.Count == 0) return entries;

            foreach (string category in _buyCategoryOrder)
            {
                if (_buyHeaderLookup.TryGetValue(category, out GameObject header) && header != null)
                {
                    entries.Add(new NavigationEntry { Category = category, Index = -1, IsHeader = true });
                }

                bool collapsed = _buyCategoryCollapsed.TryGetValue(category, out bool state) && state;
                if (collapsed) continue;

                for (int i = 0; i < buyList.Count; i++)
                {
                    if (!IsBuyIndexVisible(i, buyList.Count)) continue;
                    string itemCategory = GetBuyCategoryForIndex(i);
                    if (!string.Equals(itemCategory, category, StringComparison.OrdinalIgnoreCase)) continue;

                    entries.Add(new NavigationEntry { Category = category, Index = i, IsHeader = false });
                }
            }

            return entries;
        }

        private static List<NavigationEntry> BuildSellNavigation()
        {
            List<NavigationEntry> entries = new List<NavigationEntry>();

            foreach (string category in _sellCategoryOrder)
            {
                if (_sellHeaderLookup.TryGetValue(category, out GameObject header) && header != null)
                {
                    entries.Add(new NavigationEntry { Category = category, Index = -1, IsHeader = true });
                }

                bool collapsed = _sellCategoryCollapsed.TryGetValue(category, out bool state) && state;
                for (int i = 0; i < SellRows.Count; i++)
                {
                    SellRow row = SellRows[i];
                    if (row == null) continue;
                    if (!string.Equals(row.Category, category, StringComparison.OrdinalIgnoreCase)) continue;
                    if (collapsed) continue;

                    entries.Add(new NavigationEntry { Category = category, Index = i, IsHeader = false });
                }
            }

            return entries;
        }

        private static int FindCurrentBuyNavigationIndex(List<NavigationEntry> entries, List<GameObject> buyList)
        {
            if (entries == null || entries.Count == 0) return -1;

            if (!string.IsNullOrEmpty(_focusedBuyHeader))
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    NavigationEntry entry = entries[i];
                    if (entry.IsHeader && string.Equals(entry.Category, _focusedBuyHeader, StringComparison.OrdinalIgnoreCase))
                        return i;
                }
            }

            if (_focusedBuyIndex >= 0)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    NavigationEntry entry = entries[i];
                    if (!entry.IsHeader && entry.Index == _focusedBuyIndex)
                        return i;
                }
            }

            int selected = FindSelectedBuyIndex(buyList);
            if (selected >= 0)
            {
                _focusedBuyIndex = selected;
                for (int i = 0; i < entries.Count; i++)
                {
                    NavigationEntry entry = entries[i];
                    if (!entry.IsHeader && entry.Index == selected)
                        return i;
                }
            }

            return -1;
        }

        private static int FindCurrentSellNavigationIndex(List<NavigationEntry> entries)
        {
            if (entries == null || entries.Count == 0) return -1;

            if (!string.IsNullOrEmpty(_focusedSellHeader))
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    NavigationEntry entry = entries[i];
                    if (entry.IsHeader && string.Equals(entry.Category, _focusedSellHeader, StringComparison.OrdinalIgnoreCase))
                        return i;
                }
            }

            if (_selectedSellIndex >= 0)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    NavigationEntry entry = entries[i];
                    if (!entry.IsHeader && entry.Index == _selectedSellIndex)
                        return i;
                }
            }

            return -1;
        }

        private static void FocusBuyEntry(StoreGui gui, NavigationEntry entry, bool center)
        {
            if (entry == null || gui == null) return;

            SetActiveTab(ActiveTab.Buy);

            if (entry.IsHeader)
            {
                _focusedBuyHeader = entry.Category;
                _focusedBuyIndex = -1;
                MarkHeaderSelected(_buyHeaderLookup, entry.Category);
                ClearBuyItemSelection(StoreGuiPatches.GetItemList(gui));
            }
            else
            {
                _focusedBuyHeader = null;
                _focusedBuyIndex = entry.Index;
                MarkHeaderSelected(_buyHeaderLookup, null);
                StoreGuiPatches.InvokeSelectItem(gui, entry.Index, center);
                NormalizeBuySelection(StoreGuiPatches.GetItemList(gui), entry.Index);
            }
        }

        private static void FocusSellEntry(NavigationEntry entry, bool center)
        {
            if (entry == null) return;

            SetActiveTab(ActiveTab.Sell);

            if (entry.IsHeader)
            {
                _focusedSellHeader = entry.Category;
                MarkHeaderSelected(_sellHeaderLookup, entry.Category);
                SelectSellItemInternal(-1, center);
            }
            else
            {
                _focusedSellHeader = null;
                MarkHeaderSelected(_sellHeaderLookup, null);
                SelectSellItem(entry.Index, center);
            }
        }

        internal static void SwitchToBuyTab(StoreGui gui, List<GameObject> buyList, bool centerOnSelect)
        {
            DeselectSellSide();
            SetActiveTab(ActiveTab.Buy);
            EnsureBuyTabFocus(gui, buyList);

            if (_focusedBuyIndex >= 0)
            {
                StoreGuiPatches.InvokeSelectItem(gui, _focusedBuyIndex, centerOnSelect);
                NormalizeBuySelection(buyList, _focusedBuyIndex);
            }
            else if (!string.IsNullOrEmpty(_focusedBuyHeader))
                MarkHeaderSelected(_buyHeaderLookup, _focusedBuyHeader);
        }

        internal static void SwitchToSellTab(bool centerOnSelect)
        {
            DeselectBuySide();
            SetActiveTab(ActiveTab.Sell);
            EnsureSellTabFocus();

            if (_selectedSellIndex >= 0)
                SelectSellItemInternal(_selectedSellIndex, centerOnSelect);
            else if (!string.IsNullOrEmpty(_focusedSellHeader))
                MarkHeaderSelected(_sellHeaderLookup, _focusedSellHeader);
        }

        internal static void EnsureTabFocus(StoreGui gui, List<GameObject> buyList)
        {
            if (_activeTab == ActiveTab.Sell)
                EnsureSellTabFocus();
            else
            {
                MarkHeaderSelected(_sellHeaderLookup, null);
                _focusedSellHeader = null;
                _selectedSellIndex = -1;
                EnsureBuyTabFocus(gui, buyList);
            }
        }

        private static void EnsureBuyTabFocus(StoreGui gui, List<GameObject> buyList)
        {
            List<NavigationEntry> entries = BuildBuyNavigation(buyList);
            if (entries.Count == 0) return;

            int currentIndex = FindCurrentBuyNavigationIndex(entries, buyList);
            if (currentIndex >= 0)
            {
                FocusBuyEntry(gui, entries[currentIndex], false);
                return;
            }

            FocusBuyEntry(gui, entries[0], false);
        }

        private static void EnsureSellTabFocus()
        {
            List<NavigationEntry> entries = BuildSellNavigation();
            if (entries.Count == 0) return;

            int currentIndex = FindCurrentSellNavigationIndex(entries);
            if (currentIndex >= 0)
            {
                FocusSellEntry(entries[currentIndex], false);
                return;
            }

            FocusSellEntry(entries[0], false);
        }

        internal static void MoveActiveFocus(StoreGui gui, List<GameObject> buyList, int direction)
        {
            if (direction == 0) return;

            List<NavigationEntry> entries = _activeTab == ActiveTab.Sell
                ? BuildSellNavigation()
                : BuildBuyNavigation(buyList);

            if (entries.Count == 0) return;

            int currentIndex = _activeTab == ActiveTab.Sell
                ? FindCurrentSellNavigationIndex(entries)
                : FindCurrentBuyNavigationIndex(entries, buyList);

            int targetIndex = currentIndex;
            if (currentIndex < 0)
            {
                targetIndex = direction > 0 ? 0 : entries.Count - 1;
            }
            else
            {
                targetIndex = Mathf.Clamp(currentIndex + direction, 0, entries.Count - 1);
                if (targetIndex == currentIndex)
                    return;
            }

            NavigationEntry target = entries[targetIndex];
            if (_activeTab == ActiveTab.Sell)
                FocusSellEntry(target, true);
            else
                FocusBuyEntry(gui, target, true);
        }

        internal static void ToggleFocusedCategory(StoreGui gui, List<GameObject> buyList)
        {
            if (_activeTab == ActiveTab.Sell)
            {
                string category = _focusedSellHeader;
                if (string.IsNullOrEmpty(category) && _selectedSellIndex >= 0 && _selectedSellIndex < SellRows.Count)
                    category = SellRows[_selectedSellIndex]?.Category;

                if (!string.IsNullOrEmpty(category))
                    ToggleSellCategory(category);
                return;
            }

            // Always clear sell-side highlight when acting on buy tab
            MarkHeaderSelected(_sellHeaderLookup, null);
            _selectedSellIndex = -1;
            _focusedSellHeader = null;

            string buyCategory = _focusedBuyHeader;
            if (string.IsNullOrEmpty(buyCategory))
            {
                int index = _focusedBuyIndex >= 0 ? _focusedBuyIndex : FindSelectedBuyIndex(buyList);
                buyCategory = GetBuyCategoryForIndex(index);
            }

            if (!string.IsNullOrEmpty(buyCategory))
                ToggleBuyCategory(buyCategory);
        }

        internal static void ActivateFocused(StoreGui gui)
        {
            if (_activeTab == ActiveTab.Sell)
            {
                if (_selectedSellIndex >= 0)
                    SellSelectedItem(gui);
                return;
            }

            if (_buyInProgress) return;

            MarkHeaderSelected(_sellHeaderLookup, null);
            _selectedSellIndex = -1;
            _focusedSellHeader = null;

            int selected = _focusedBuyIndex >= 0 ? _focusedBuyIndex : FindSelectedBuyIndex(StoreGuiPatches.GetItemList(gui));
            if (selected < 0)
                return;

            _buyInProgress = true;
            try
            {
                _focusedBuyIndex = selected;
                MarkHeaderSelected(_buyHeaderLookup, null);
                StoreGuiPatches.InvokeSelectItem(gui, selected, false);
                StoreGuiPatches.InvokeBuySelectedItem(gui);
                NormalizeBuySelection(StoreGuiPatches.GetItemList(gui), selected);
            }
            finally
            {
                _buyInProgress = false;
            }
        }
    }
}
