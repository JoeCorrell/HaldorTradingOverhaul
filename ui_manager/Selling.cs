using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HaldorOverhaul
{
    internal static partial class UIManager
    {
        internal static void FillSellableList()
        {
            Vector2? scrollPos = GetSellScrollPosition();
            float? scrollNorm = GetSellScrollNormalized();
            // CRITICAL: Save selection BEFORE clearing
            int savedSelectionIndex = _selectedSellIndex;

            ClearSellList();

            if (_sellListRoot == null || _sellListElementPrefab == null || _currentStore == null)
            {
                HaldorOverhaul.Log.LogWarning($"[UIManager] FillSellableList aborted: listRoot={_sellListRoot != null}, prefab={_sellListElementPrefab != null}, store={_currentStore != null}");
                return;
            }

            Player player = Player.m_localPlayer;
            if (player == null)
            {
                HaldorOverhaul.Log.LogWarning("[UIManager] FillSellableList aborted: local player missing");
                return;
            }

            Inventory inv = ((Humanoid)player).GetInventory();
            if (inv == null)
            {
                HaldorOverhaul.Log.LogWarning("[UIManager] FillSellableList aborted: inventory missing");
                return;
            }

            List<ItemDrop.ItemData> allItems = inv.GetAllItems();
            int inventoryHash = CalculateInventoryHash(allItems);

            if (allItems == null || allItems.Count == 0)
            {
                _lastInventoryHash = inventoryHash;
                return;
            }

            string coinName = _currentStore.m_coinPrefab?.m_itemData?.m_shared?.m_name;

            var sellConfigByPrefab = ConfigLoader.SellEntries
                .Where(e => !string.IsNullOrEmpty(e.prefab))
                .GroupBy(e => e.prefab, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            List<SellCandidate> candidates = new List<SellCandidate>();

            foreach (ItemDrop.ItemData item in allItems)
            {
                if (item == null || item.m_shared == null) continue;
                if (!string.IsNullOrEmpty(coinName) && item.m_shared.m_name == coinName) continue;

                string prefabName = item.m_dropPrefab != null ? item.m_dropPrefab.name : null;

                if (string.IsNullOrEmpty(prefabName))
                {
                    string sharedName = item.m_shared.m_name;
                    if (!string.IsNullOrEmpty(sharedName))
                    {
                        if (sharedName.StartsWith("$item_"))
                            prefabName = sharedName.Substring(6);
                        else if (sharedName.StartsWith("$"))
                            prefabName = sharedName.Substring(1);
                        else
                            prefabName = sharedName;
                    }
                }

                if (string.IsNullOrEmpty(prefabName)) continue;
                if (!sellConfigByPrefab.TryGetValue(prefabName, out TradeEntry entry)) continue;

                // Only show if player has at least the config stack amount
                if (item.m_stack < entry.stack) continue;
                if (entry.price <= 0) continue;

                candidates.Add(new SellCandidate
                {
                    Item = item,
                    Price = entry.price,
                    ConfigStack = entry.stack,
                    Category = GetItemCategory(item)
                });
            }


            foreach (SellCandidate candidate in candidates)
            {
                AddSellRow(candidate.Item, candidate.Price, candidate.ConfigStack, candidate.Category);
            }

            RelayoutSellList(true);

            if (savedSelectionIndex >= 0 && SellRows.Count > 0)
            {
                int restoredIndex = Mathf.Min(savedSelectionIndex, SellRows.Count - 1);
                SelectSellItemInternal(restoredIndex, false);
            }

            _lastInventoryHash = inventoryHash;

            if (scrollPos.HasValue || scrollNorm.HasValue)
                RestoreSellScroll(scrollPos, scrollNorm);
        }

        private static void AddSellRow(ItemDrop.ItemData item, int price, int configStack, string category)
        {
            if (_sellListElementPrefab == null || _sellListRoot == null || _currentStore == null) return;

            GameObject element = UnityEngine.Object.Instantiate(_sellListElementPrefab, _sellListRoot);
            element.SetActive(true);

            RectTransform rowRect = element.transform as RectTransform;
            int index = SellRows.Count;

            float listWidth = _currentStore.m_listRoot.rect.width;
            float rowWidth = rowRect.rect.width;
            float offset = (listWidth - rowWidth) / 2f;
            rowRect.anchoredPosition = new Vector2(offset, index * -_itemSpacing - offset);

            Transform iconTransform = element.transform.Find("icon");
            if (iconTransform != null)
            {
                Image icon = iconTransform.GetComponent<Image>();
                if (icon != null)
                {
                    try { icon.sprite = item.GetIcon(); }
                    catch { }
                }
            }

            Transform nameTransform = element.transform.Find("name");
            if (nameTransform != null)
            {
                TMP_Text nameText = nameTransform.GetComponent<TMP_Text>();
                if (nameText != null)
                {
                    string text = Localize(item.m_shared.m_name);
                    // Display the config stack amount, not the inventory amount
                    if (configStack > 1)
                        text += " x" + configStack;
                    nameText.text = text;
                }
            }

            Transform priceTransform = element.transform.Find("coin_bkg/price");
            if (priceTransform != null)
            {
                TMP_Text priceText = priceTransform.GetComponent<TMP_Text>();
                if (priceText != null)
                    priceText.text = price.ToString();
            }

            Component tooltip = element.GetComponent("UITooltip");
            if (tooltip != null)
                UnityEngine.Object.Destroy(tooltip);

            Button button = element.GetComponent<Button>();
            if (button != null)
            {
                button.onClick.RemoveAllListeners();
                int capturedIndex = index;
                button.onClick.AddListener(() => OnSellItemClicked(capturedIndex));
            }

            SellItemList.Add(element);
            SellRows.Add(new SellRow
            {
                Item = item,
                TotalPrice = price,
                Stack = item.m_stack,
                ConfigStack = configStack,
                RowObject = element,
                Category = category
            });
        }

        private static bool IsSellIndexVisible(int index) =>
            index >= 0 && index < SellRows.Count &&
            !(_sellCategoryCollapsed.TryGetValue(SellRows[index]?.Category ?? "", out bool state) && state);

        private static int FindNearestVisibleSellIndex(int index)
        {
            if (SellRows.Count == 0) return -1;
            if (IsSellIndexVisible(index)) return index;

            for (int offset = 1; offset < SellRows.Count; offset++)
            {
                int down = index + offset;
                if (down < SellRows.Count && IsSellIndexVisible(down))
                    return down;

                int up = index - offset;
                if (up >= 0 && IsSellIndexVisible(up))
                    return up;
            }

            return -1;
        }

        private static void RelayoutSellList(bool rebuildHeaders)
        {
            if (_sellListRoot == null || _sellListElementPrefab == null) return;

            if (rebuildHeaders)
            {
                ClearCategoryHeaders(_sellCategoryHeaders, _sellHeaderLookup);
                _sellCategoryOrder.Clear();

                foreach (string bucket in _categoryBuckets)
                {
                    if (!_sellCategoryCollapsed.ContainsKey(bucket))
                        _sellCategoryCollapsed[bucket] = true;
                    _sellCategoryOrder.Add(bucket);
                }

                foreach (SellRow row in SellRows)
                {
                    if (row == null || string.IsNullOrEmpty(row.Category)) continue;
                    if (!_sellCategoryCollapsed.ContainsKey(row.Category))
                        _sellCategoryCollapsed[row.Category] = true;
                    if (!_sellCategoryOrder.Contains(row.Category))
                        _sellCategoryOrder.Add(row.Category);
                }


                foreach (string category in _sellCategoryOrder)
                {
                    bool collapsed = _sellCategoryCollapsed.TryGetValue(category, out bool state) && state;
                    GameObject header = CreateCategoryHeader(_sellListElementPrefab, _sellListRoot, category, collapsed, true);
                    if (header != null)
                    {
                        _sellCategoryHeaders.Add(header);
                        _sellHeaderLookup[category] = header;
                    }
                    else
                    {
                        HaldorOverhaul.Log.LogWarning($"[UIManager] RelayoutSellList failed to create header for {category}");
                    }
                }
            }

            float listWidth = _currentStore != null && _currentStore.m_listRoot != null
                ? _currentStore.m_listRoot.rect.width
                : _sellListRoot.rect.width;

            RectTransform prefabRect = _sellListElementPrefab.GetComponent<RectTransform>();
            float rowWidth = prefabRect != null ? prefabRect.rect.width : listWidth;
            float offset = (listWidth - rowWidth) / 2f;

            int visualIndex = 0;

            foreach (string category in _sellCategoryOrder)
            {
                bool collapsed = _sellCategoryCollapsed.TryGetValue(category, out bool state) && state;
                if (_sellHeaderLookup.TryGetValue(category, out GameObject header) && header != null)
                {
                    header.SetActive(true);
                    UpdateHeaderLabel(header, category, collapsed);
                    PositionRow(header.transform as RectTransform, offset, visualIndex);
                    visualIndex++;
                }

                for (int i = 0; i < SellRows.Count; i++)
                {
                    SellRow row = SellRows[i];
                    if (row == null || string.IsNullOrEmpty(row.Category)) continue;
                    if (!string.Equals(row.Category, category, StringComparison.OrdinalIgnoreCase)) continue;

                    GameObject go = row.RowObject;
                    if (go == null) continue;

                    bool visible = !collapsed;
                    go.SetActive(visible);

                    Transform selected = go.transform.Find("selected");
                    if (selected != null)
                        selected.gameObject.SetActive(visible && i == _selectedSellIndex);

                    if (visible)
                    {
                        PositionRow(go.transform as RectTransform, offset, visualIndex);
                        visualIndex++;
                    }
                }
            }

            float contentHeight = visualIndex * _itemSpacing;
            float listHeight = Mathf.Max(_itemListBaseSize, contentHeight);
            _sellListRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, listHeight);

            // Skip selection manipulation if a header is focused (user just toggled a category)
            if (!string.IsNullOrEmpty(_focusedSellHeader))
            {
                // Header is focused - just ensure header stays selected
                MarkHeaderSelected(_sellHeaderLookup, _focusedSellHeader);
            }
            else
            {
                // Normal case - handle item selection
                if (_selectedSellIndex >= 0 && !IsSellIndexVisible(_selectedSellIndex))
                {
                    int nextIndex = FindNearestVisibleSellIndex(_selectedSellIndex);
                    SelectSellItemInternal(nextIndex, false);
                }

                if (_selectedSellIndex >= 0)
                {
                    MarkHeaderSelected(_sellHeaderLookup, null);
                }
            }
        }

        private static void ClearSellList()
        {
            foreach (GameObject go in SellItemList)
            {
                if (go != null)
                    UnityEngine.Object.Destroy(go);
            }

            SellItemList.Clear();
            SellRows.Clear();
            ClearCategoryHeaders(_sellCategoryHeaders, _sellHeaderLookup);
            _sellCategoryOrder.Clear();
            // Keep collapse state so user choice persists while UI is open
            _selectedSellIndex = -1;
            _focusedSellHeader = null;
            MarkHeaderSelected(_sellHeaderLookup, null);

            if (_sellButton != null)
                _sellButton.interactable = false;
        }

        private static void OnSellItemClicked(int index) => SelectSellItem(index, false);

        internal static void SelectSellItem(int index, bool center)
        {
            if (index >= 0)
            {
                DeselectBuySide();
            }

            SelectSellItemInternal(index, center);
        }

        private static void SelectSellItemInternal(int index, bool center)
        {
            if (SellItemList.Count == 0)
                index = -1;
            else if (index >= 0)
            {
                index = Mathf.Clamp(index, 0, SellItemList.Count - 1);
                index = FindNearestVisibleSellIndex(index);
            }

            center = center || index == 0;
            _selectedSellIndex = index;

            if (index >= 0)
            {
                _focusedSellHeader = null;
                MarkHeaderSelected(_sellHeaderLookup, null);
                SetActiveTab(ActiveTab.Sell);
            }

            for (int i = 0; i < SellItemList.Count; i++)
            {
                GameObject row = SellItemList[i];
                if (row == null) continue;

                Transform selected = row.transform.Find("selected");
                if (selected != null)
                    selected.gameObject.SetActive(i == index);
            }

            if (center && index >= 0 && index < SellItemList.Count && _sellItemEnsureVisible != null)
            {
                RectTransform itemRect = SellItemList[index].transform as RectTransform;
                if (itemRect != null)
                    _sellItemEnsureVisible.CenterOnItem(itemRect);
            }

            if (_sellButton != null)
                _sellButton.interactable = index >= 0;

        }

        internal static void DeselectSellSide()
        {
            _selectedSellIndex = -1;
            _focusedSellHeader = null;
            MarkHeaderSelected(_sellHeaderLookup, null);

            for (int i = 0; i < SellItemList.Count; i++)
            {
                GameObject row = SellItemList[i];
                if (row == null) continue;

                Transform selected = row.transform.Find("selected");
                if (selected != null)
                    selected.gameObject.SetActive(false);
            }

            if (_sellButton != null)
                _sellButton.interactable = false;
        }

        internal static void DeselectBuySide()
        {
            if (_currentStore == null) return;
            _focusedBuyHeader = null;
            _focusedBuyIndex = -1;
            MarkHeaderSelected(_buyHeaderLookup, null);
            ClearBuyItemSelection();
            StoreGuiPatches.InvokeSelectItem(_currentStore, -1, false);
        }

        internal static void OnBuyItemSelected(int index)
        {
            _focusedBuyHeader = null;
            _focusedBuyIndex = index;
            MarkHeaderSelected(_buyHeaderLookup, null);
            if (index >= 0)
                SetActiveTab(ActiveTab.Buy);
        }

        private static void OnSellButtonClicked() => SellSelectedItem(_currentStore);

        internal static void SellSelectedItem(StoreGui store)
        {
            if (store == null) return;
            if (SellRows.Count == 0) return;
            if (_sellInProgress) return;

            SetActiveTab(ActiveTab.Sell);
            int index = _selectedSellIndex;

            if (index < 0 || index >= SellRows.Count)
            {
                for (int i = 0; i < SellItemList.Count; i++)
                {
                    GameObject rowGo = SellItemList[i];
                    if (rowGo == null) continue;

                    Transform selected = rowGo.transform.Find("selected");
                    if (selected != null && selected.gameObject.activeSelf)
                    {
                        index = i;
                        break;
                    }
                }
            }

            if (index < 0 || index >= SellRows.Count)
            {
                HaldorOverhaul.Log.LogWarning($"[UIManager] Invalid sell index: {index}");
                return;
            }

            SellRow row = SellRows[index];
            if (row == null || row.Item == null) return;

            Player player = Player.m_localPlayer;
            if (player == null) return;

            Inventory inv = ((Humanoid)player).GetInventory();
            if (inv == null) return;

            ItemDrop coinPrefab = store.m_coinPrefab;
            if (coinPrefab == null) return;

            int previousIndex = index;
            string itemName = Localize(row.Item.m_shared.m_name);
            int sellPrice = row.TotalPrice;
            int sellAmount = row.ConfigStack;

            // Verify player still has enough
            if (row.Item.m_stack < sellAmount)
            {
                HaldorOverhaul.Log.LogWarning($"[UIManager] Not enough items to sell: have {row.Item.m_stack}, need {sellAmount}");
                FillSellableList();
                return;
            }

            Sprite itemIcon = null;
            try { itemIcon = row.Item.GetIcon(); }
            catch { }

            _sellInProgress = true;
            try
            {
                // Only remove the config amount, not the entire stack
                if (row.Item.m_stack <= sellAmount)
                {
                    // Remove entire item if stack equals or is less than sell amount
                    bool removed = inv.RemoveItem(row.Item);
                    if (!removed)
                    {
                        HaldorOverhaul.Log.LogWarning("[UIManager] Failed to remove item");
                        return;
                    }
                }
                else
                {
                    // Remove only the sell amount from the stack
                    row.Item.m_stack -= sellAmount;
                }

                string coinPrefabName = coinPrefab.gameObject.name;
                inv.AddItem(coinPrefabName, sellPrice, coinPrefab.m_itemData.m_quality,
                    coinPrefab.m_itemData.m_variant, 0L, "", false);

                if (store.m_sellEffects != null)
                    store.m_sellEffects.Create(store.transform.position, Quaternion.identity, null, 1f, -1);

                string soldText = Localize("$msg_sold");
                string displayName = sellAmount > 1 ? $"{itemName} x{sellAmount}" : itemName;
                ((Character)player).Message(MessageHud.MessageType.TopLeft, soldText + " " + displayName, sellPrice, itemIcon);

                FillSellableList();

                if (SellRows.Count > 0)
                    SelectSellItemInternal(Mathf.Min(previousIndex, SellRows.Count - 1), false);
            }
            finally
            {
                _sellInProgress = false;
            }
        }

        internal static void UpdateCoinsDisplay(StoreGui gui)
        {
            if (_playerCoinsText != null && gui != null)
            {
                try { _playerCoinsText.text = StoreGuiPatches.GetPlayerCoins(gui).ToString(); }
                catch { }
            }
        }

        internal static void RefreshSellListIfInventoryChanged()
        {
            if (!IsOpen())
                return;

            Player player = Player.m_localPlayer;
            if (player == null) return;

            Inventory inv = ((Humanoid)player).GetInventory();
            if (inv == null) return;

            List<ItemDrop.ItemData> items = inv.GetAllItems();
            int hash = CalculateInventoryHash(items);

            if (hash != _lastInventoryHash)
            {
                FillSellableList();
            }
        }
    }
}
