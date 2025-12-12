using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HaldorOverhaul
{
    internal static partial class UIManager
    {
        #region Category Helpers

        private static void ClearCategoryHeaders(List<GameObject> headers, Dictionary<string, GameObject> lookup)
        {
            if (headers != null)
            {
                foreach (GameObject header in headers)
                {
                    if (header != null)
                        UnityEngine.Object.Destroy(header);
                }
                headers.Clear();
            }
            lookup?.Clear();
        }

        private static string GetItemCategory(ItemDrop.ItemData item)
        {
            if (item == null || item.m_shared == null)
                return "Misc";

            string typeName = item.m_shared.m_itemType.ToString();
            if (string.IsNullOrEmpty(typeName))
                return "Misc";

            string category = typeName switch
            {
                "OneHandedWeapon" => "Weapons",
                "TwoHandedWeapon" => "Weapons",
                "Bow" => "Weapons",
                "Tool" => "Utility",
                "Shield" => "Shields",
                "Helmet" => "Armor",
                "Chest" => "Armor",
                "Legs" => "Armor",
                "Shoulder" => "Armor",
                "Utility" => "Utility",
                "Ammo" => "Ammo",
                "Consumable" => "Consumables",
                "Trophie" => "Trophies",
                _ => typeName
            };

            if (category.IndexOf("Weapon", StringComparison.OrdinalIgnoreCase) >= 0)
                category = "Weapons";
            else if (category.IndexOf("Armor", StringComparison.OrdinalIgnoreCase) >= 0)
                category = "Armor";
            else if (category.IndexOf("Shield", StringComparison.OrdinalIgnoreCase) >= 0)
                category = "Shields";
            else if (category.IndexOf("Ammo", StringComparison.OrdinalIgnoreCase) >= 0)
                category = "Ammo";
            else if (category.IndexOf("Consum", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     category.IndexOf("Food", StringComparison.OrdinalIgnoreCase) >= 0)
                category = "Consumables";
            else if (category.IndexOf("Material", StringComparison.OrdinalIgnoreCase) >= 0)
                category = "Materials";
            else if (category.IndexOf("Utility", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     category.IndexOf("Tool", StringComparison.OrdinalIgnoreCase) >= 0)
                category = "Utility";
            else if (category.IndexOf("Troph", StringComparison.OrdinalIgnoreCase) >= 0)
                category = "Trophies";

            foreach (string bucket in _categoryBuckets)
            {
                if (string.Equals(category, bucket, StringComparison.OrdinalIgnoreCase))
                    return bucket;
            }

            return "Misc";
        }

        private static string GetCategoryHeaderLabel(string category, bool collapsed) =>
            (collapsed ? "[+] " : "[-] ") + category;

        private static Sprite GetCategoryIcon(string category)
        {
            if (string.IsNullOrEmpty(category)) return null;

            if (_categoryIconCache.TryGetValue(category, out Sprite cached))
                return cached;

            if (ObjectDB.instance == null) return null;

            if (_categoryIconPrefabs.TryGetValue(category, out string[] prefabNames))
            {
                foreach (string prefabName in prefabNames)
                {
                    try
                    {
                        GameObject prefabObj = ObjectDB.instance.GetItemPrefab(prefabName);
                        if (prefabObj == null) continue;

                        ItemDrop itemDrop = prefabObj.GetComponent<ItemDrop>();
                        if (itemDrop?.m_itemData == null) continue;

                        Sprite icon = itemDrop.m_itemData.GetIcon();
                        if (icon != null)
                        {
                            _categoryIconCache[category] = icon;
                            return icon;
                        }
                    }
                    catch { }
                }
            }

            return null;
        }

        private static GameObject CreateCategoryHeader(GameObject prefab, Transform parent, string category,
            bool collapsed, bool isSell)
        {
            if (prefab == null || parent == null) return null;

            GameObject header = UnityEngine.Object.Instantiate(prefab, parent);
            header.SetActive(true);
            header.name = (isSell ? "SellCategory_" : "BuyCategory_") + category;

            Image headerBg = header.GetComponent<Image>();
            if (headerBg == null)
                headerBg = header.AddComponent<Image>();
            headerBg.color = new Color(0.4f, 0.35f, 0.2f, 0.5f);

            Transform iconTransform = header.transform.Find("icon");
            if (iconTransform != null)
            {
                Sprite categoryIcon = GetCategoryIcon(category);
                if (categoryIcon != null)
                {
                    iconTransform.gameObject.SetActive(true);
                    Image iconImage = iconTransform.GetComponent<Image>();
                    if (iconImage != null)
                    {
                        iconImage.sprite = categoryIcon;
                        iconImage.color = new Color(1f, 0.85f, 0.5f, 1f);
                    }
                }
                else
                {
                    iconTransform.gameObject.SetActive(false);
                }
            }

            Transform coinTransform = header.transform.Find("coin_bkg");
            if (coinTransform != null)
                coinTransform.gameObject.SetActive(false);

            Transform quality = header.transform.Find("quality");
            if (quality != null)
                quality.gameObject.SetActive(false);

            Transform selected = header.transform.Find("selected");
            if (selected != null)
                selected.gameObject.SetActive(false);

            TMP_Text nameText = header.transform.Find("name")?.GetComponent<TMP_Text>();
            if (nameText != null)
            {
                nameText.text = GetCategoryHeaderLabel(category, collapsed);
                nameText.color = new Color(1f, 0.85f, 0.4f, 1f);
                nameText.fontStyle = FontStyles.Bold;
                nameText.fontSize = nameText.fontSize * 1.1f;
            }
            else
                HaldorOverhaul.Log.LogWarning($"[UIManager] CreateCategoryHeader: name text missing for {category}");

            Button button = header.GetComponent<Button>();
            if (button != null)
            {
                button.onClick.RemoveAllListeners();
                if (isSell)
                    button.onClick.AddListener(() => ToggleSellCategory(category));
                else
                    button.onClick.AddListener(() => ToggleBuyCategory(category));
                button.interactable = true;
            }

            return header;
        }

        private static void UpdateHeaderLabel(GameObject header, string category, bool collapsed)
        {
            TMP_Text nameText = header?.transform.Find("name")?.GetComponent<TMP_Text>();
            if (nameText != null)
                nameText.text = GetCategoryHeaderLabel(category, collapsed);
        }

        private static void PositionRow(RectTransform rect, float offset, int visualIndex)
        {
            if (rect == null) return;
            rect.anchoredPosition = new Vector2(offset, visualIndex * -_itemSpacing - offset);
        }

        private static void MarkHeaderSelected(Dictionary<string, GameObject> lookup, string category)
        {
            if (lookup == null) return;

            foreach (KeyValuePair<string, GameObject> kvp in lookup)
            {
                GameObject header = kvp.Value;
                if (header == null) continue;

                Transform selected = header.transform.Find("selected");
                if (selected != null)
                {
                    bool match = !string.IsNullOrEmpty(category) &&
                                 string.Equals(category, kvp.Key, StringComparison.OrdinalIgnoreCase);
                    selected.gameObject.SetActive(match);
                }
            }
        }

        #endregion

        #region Category Toggle

        private static void ToggleSellCategory(string category)
        {
            if (string.IsNullOrEmpty(category)) return;

            bool wasCollapsed = _sellCategoryCollapsed.TryGetValue(category, out bool state) && state;
            _sellCategoryCollapsed[category] = !wasCollapsed;

            SetActiveTab(ActiveTab.Sell);
            _selectedSellIndex = -1;
            _focusedSellHeader = category;
            MarkHeaderSelected(_sellHeaderLookup, category);
            RelayoutSellList(false);

            // After rebuilding, scroll to keep the header visible at top
            // Get scroll rect from sell panel the same way buy panel works
            ScrollRect scroll = _sellPanel?.transform.Find("ItemList/Items")?.GetComponent<ScrollRect>();

            if (scroll != null && scroll.content != null && _sellHeaderLookup.TryGetValue(category, out GameObject header) && header != null)
            {
                // Force layout rebuild to ensure rect values are current after SetSizeWithCurrentAnchors
                LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
                
                int headerIndex = header.transform.GetSiblingIndex();

                // Use scroll.content.rect.height (same as buy panel) for accurate content size
                float contentHeight = scroll.content.rect.height;
                float viewportHeight = scroll.viewport != null ? scroll.viewport.rect.height : 300f;

                if (contentHeight > viewportHeight)
                {
                    float headerY = headerIndex * _itemSpacing;
                    float scrollableHeight = contentHeight - viewportHeight;
                    float normalizedPos = 1f - (headerY / scrollableHeight);
                    normalizedPos = Mathf.Clamp01(normalizedPos);

                    scroll.verticalNormalizedPosition = normalizedPos;
                }
                scroll.velocity = Vector2.zero;
            }
        }

        private static void ToggleBuyCategory(string category)
        {
            if (string.IsNullOrEmpty(category) || _currentStore == null) return;

            bool wasCollapsed = _buyCategoryCollapsed.TryGetValue(category, out bool state) && state;
            _buyCategoryCollapsed[category] = !wasCollapsed;

            // Save the current scroll normalized position BEFORE rebuilding
            ScrollRect scroll = _currentStore.m_rootPanel?.transform.Find("ItemList/Items")?.GetComponent<ScrollRect>();
            float? savedNormalized = scroll?.verticalNormalizedPosition;

            SetActiveTab(ActiveTab.Buy);
            _focusedBuyHeader = category;
            _focusedBuyIndex = -1;

            List<GameObject> buyList = StoreGuiPatches.GetItemList(_currentStore);
            List<Trader.TradeItem> tradeItems = StoreGuiPatches.GetTradeItems(_currentStore);

            MarkHeaderSelected(_buyHeaderLookup, category);
            ClearBuyItemSelection(buyList);
            ApplyBuyCategories(_currentStore, buyList, tradeItems);

            // After rebuilding, scroll to keep the header visible at top
            if (scroll != null && _buyHeaderLookup.TryGetValue(category, out GameObject header) && header != null)
            {
                // Get header's position in the list (sibling index)
                int headerIndex = header.transform.GetSiblingIndex();
                float contentHeight = scroll.content.rect.height;
                float viewportHeight = scroll.viewport != null ? scroll.viewport.rect.height : 300f;

                if (contentHeight > viewportHeight)
                {
                    // Calculate normalized position to show header at top
                    // normalized 1 = top of content, 0 = bottom of content
                    float headerY = headerIndex * _itemSpacing;
                    float scrollableHeight = contentHeight - viewportHeight;
                    float normalizedPos = 1f - (headerY / scrollableHeight);
                    normalizedPos = Mathf.Clamp01(normalizedPos);

                    scroll.verticalNormalizedPosition = normalizedPos;
                }
                scroll.velocity = Vector2.zero;
            }
        }

        #endregion

        #region Buy Index Helpers

        private static string GetBuyCategoryForIndex(int index) =>
            index >= 0 && index < _buyIndexCategories?.Count ? _buyIndexCategories[index] : null;

        internal static bool IsBuyIndexVisible(int index, int totalCount) =>
            index >= 0 && index < totalCount && !_hiddenBuyIndices.Contains(index);

        internal static int FindNearestVisibleBuyIndex(int index, int totalCount)
        {
            if (totalCount <= 0) return -1;

            index = Mathf.Clamp(index, 0, totalCount - 1);
            if (!_hiddenBuyIndices.Contains(index))
                return index;

            for (int offset = 1; offset < totalCount; offset++)
            {
                int down = index + offset;
                if (down < totalCount && !_hiddenBuyIndices.Contains(down))
                    return down;

                int up = index - offset;
                if (up >= 0 && !_hiddenBuyIndices.Contains(up))
                    return up;
            }

            return -1;
        }

        internal static int GetNextVisibleBuyIndex(int index, int direction, int totalCount)
        {
            if (totalCount <= 0) return -1;
            if (direction == 0) direction = 1;

            int start = index;
            int step = Math.Sign(direction);

            if (start < 0)
                start = step > 0 ? -1 : totalCount;

            for (int i = start + step; i >= 0 && i < totalCount; i += step)
            {
                if (!_hiddenBuyIndices.Contains(i))
                    return i;
            }

            return -1;
        }

        #endregion

        #region Buy Categories

        internal static void RefreshBuyCategories(StoreGui gui)
        {
            if (gui == null) return;

            List<GameObject> buyList = StoreGuiPatches.GetItemList(gui);
            List<Trader.TradeItem> tradeItems = StoreGuiPatches.GetTradeItems(gui);

            ApplyBuyCategories(gui, buyList, tradeItems);
        }

        internal static void ApplyBuyCategories(StoreGui gui, List<GameObject> buyList, List<Trader.TradeItem> tradeItems, RectTransform explicitListRoot = null)
        {

            if (gui == null) return;
            if (buyList == null || buyList.Count == 0)
            {
                HaldorOverhaul.Log.LogWarning("[UIManager] ApplyBuyCategories skipped: buyList empty");
                return;
            }

            if (_itemSpacing <= 0f)
            {
                _itemSpacing = gui.m_itemSpacing;
                if (_itemSpacing <= 0f)
                {
                    HaldorOverhaul.Log.LogWarning("[UIManager] Buy category build skipped: itemSpacing is 0");
                    return;
                }
            }

            RectTransform listRoot = explicitListRoot ?? gui.m_listRoot;
            if (listRoot == null)
            {
                Transform parent = buyList[0]?.transform?.parent;
                listRoot = parent as RectTransform;
            }

            if (listRoot == null)
            {
                HaldorOverhaul.Log.LogWarning("[UIManager] Buy category build skipped: no list root found.");
                return;
            }

            if (tradeItems == null || tradeItems.Count != buyList.Count)
            {
                Trader trader = StoreGuiPatches.GetTrader(gui);
                if (trader != null)
                {
                    try
                    {
                        List<Trader.TradeItem> fallback = trader.GetAvailableItems();
                        if (fallback != null && fallback.Count > 0)
                        {
                            tradeItems = fallback;
                        }
                    }
                    catch (Exception ex)
                    {
                        HaldorOverhaul.Log.LogWarning($"[UIManager] Failed to fetch fallback trade items: {ex.Message}");
                    }
                }
            }


            VerticalLayoutGroup vlg = listRoot.GetComponent<VerticalLayoutGroup>();
            if (vlg != null) vlg.enabled = false;
            ContentSizeFitter csf = listRoot.GetComponent<ContentSizeFitter>();
            if (csf != null) csf.enabled = false;
            Transform listParent = listRoot.parent;
            if (listParent != null)
            {
                VerticalLayoutGroup parentVlg = listParent.GetComponent<VerticalLayoutGroup>();
                if (parentVlg != null) parentVlg.enabled = false;
                ContentSizeFitter parentCsf = listParent.GetComponent<ContentSizeFitter>();
                if (parentCsf != null) parentCsf.enabled = false;
            }


            ClearCategoryHeaders(_buyCategoryHeaders, _buyHeaderLookup);
            _buyCategoryOrder.Clear();
            _hiddenBuyIndices.Clear();

            int count = tradeItems != null ? tradeItems.Count : buyList.Count;
            string[] categories = new string[count];

            foreach (string bucket in _categoryBuckets)
            {
                if (!_buyCategoryCollapsed.ContainsKey(bucket))
                    _buyCategoryCollapsed[bucket] = true;
                _buyCategoryOrder.Add(bucket);
            }

            for (int i = 0; i < count; i++)
            {
                ItemDrop.ItemData itemData = tradeItems != null && i < tradeItems.Count
                    ? tradeItems[i]?.m_prefab?.m_itemData
                    : null;
                string category = GetItemCategory(itemData);
                categories[i] = category;

                if (!_buyCategoryCollapsed.ContainsKey(category))
                    _buyCategoryCollapsed[category] = false;
            }

            _buyIndexCategories.Clear();
            _buyIndexCategories.AddRange(categories);

            float listWidth = listRoot.rect.width;
            GameObject prefab = gui.m_listElement != null ? gui.m_listElement : buyList[0];
            RectTransform prefabRect = prefab != null ? prefab.GetComponent<RectTransform>() : null;
            float rowWidth = prefabRect != null ? prefabRect.rect.width : listWidth;
            float offset = (listWidth - rowWidth) / 2f;
            LayoutElement prefabLayout = prefab != null ? prefab.GetComponent<LayoutElement>() : null;


            foreach (string category in _buyCategoryOrder)
            {
                bool collapsed = _buyCategoryCollapsed.TryGetValue(category, out bool state) && state;
                GameObject header = CreateCategoryHeader(prefab, listRoot, category, collapsed, false);
                if (header != null)
                {
                    if (prefabLayout != null)
                    {
                        LayoutElement layout = header.GetComponent<LayoutElement>() ?? header.AddComponent<LayoutElement>();
                        layout.minHeight = prefabLayout.minHeight;
                        layout.preferredHeight = prefabLayout.preferredHeight;
                        layout.flexibleHeight = prefabLayout.flexibleHeight;
                        layout.minWidth = prefabLayout.minWidth;
                        layout.preferredWidth = prefabLayout.preferredWidth;
                        layout.flexibleWidth = prefabLayout.flexibleWidth;
                        layout.ignoreLayout = true;
                    }
                    else
                    {
                        LayoutElement layout = header.GetComponent<LayoutElement>() ?? header.AddComponent<LayoutElement>();
                        layout.ignoreLayout = true;
                    }

                    _buyCategoryHeaders.Add(header);
                    _buyHeaderLookup[category] = header;
                }
                else
                {
                    HaldorOverhaul.Log.LogWarning($"[UIManager] Failed to create buy header for: {category}");
                }
            }

            int selectedIndex = FindSelectedBuyIndex(buyList);
            int visualIndex = 0;
            List<GameObject> ordered = new List<GameObject>();

            for (int clearIdx = 0; clearIdx < buyList.Count; clearIdx++)
            {
                if (buyList[clearIdx] == null) continue;
                Transform selClear = buyList[clearIdx].transform.Find("selected");
                if (selClear != null)
                    selClear.gameObject.SetActive(false);
            }

            foreach (string category in _buyCategoryOrder)
            {
                bool collapsed = _buyCategoryCollapsed.TryGetValue(category, out bool state) && state;

                if (_buyHeaderLookup.TryGetValue(category, out GameObject header) && header != null)
                {
                    header.SetActive(true);
                    UpdateHeaderLabel(header, category, collapsed);
                    ordered.Add(header);
                }

                for (int i = 0; i < buyList.Count; i++)
                {
                    if (i >= count)
                    {
                        buyList[i]?.SetActive(false);
                        continue;
                    }

                    if (!string.Equals(categories[i], category, StringComparison.OrdinalIgnoreCase)) continue;

                    GameObject row = buyList[i];
                    if (row == null) continue;

                    LayoutElement rowLayout = row.GetComponent<LayoutElement>() ?? row.AddComponent<LayoutElement>();
                    rowLayout.ignoreLayout = true;

                    bool visible = !collapsed;
                    row.SetActive(visible);

                    Button button = row.GetComponent<Button>();
                    if (button != null)
                        button.interactable = visible;

                    Transform selected = row.transform.Find("selected");
                    if (!visible && selected != null)
                        selected.gameObject.SetActive(false);

                    if (!visible)
                    {
                        _hiddenBuyIndices.Add(i);
                    }
                    else
                    {
                        if (selected != null)
                            selected.gameObject.SetActive(i == selectedIndex);

                        ordered.Add(row);
                    }
                }
            }

            for (int i = 0; i < ordered.Count; i++)
            {
                GameObject go = ordered[i];
                if (go == null) continue;
                go.transform.SetSiblingIndex(i);
                PositionRow(go.transform as RectTransform, offset, i);
                go.SetActive(true);
            }

            visualIndex = ordered.Count;

            HashSet<GameObject> used = new HashSet<GameObject>(ordered);
            for (int i = 0; i < listRoot.childCount; i++)
            {
                Transform child = listRoot.GetChild(i);
                if (child == null) continue;
                if (used.Contains(child.gameObject)) continue;
                child.gameObject.SetActive(false);
                child.SetSiblingIndex(listRoot.childCount - 1);
            }

            float contentHeight = visualIndex * _itemSpacing;
            float listHeight = Mathf.Max(_itemListBaseSize, contentHeight);
            listRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, listHeight);

            // Skip selection/scroll manipulation if a header is focused (user just toggled a category)
            if (string.IsNullOrEmpty(_focusedBuyHeader))
            {
                EnsureBuySelectionVisible(gui, buyList);
                NormalizeBuySelection(buyList, _focusedBuyIndex);

                ScrollRect scroll = listRoot.parent?.GetComponent<ScrollRect>();
                if (scroll != null && scroll.content == listRoot)
                {
                    Vector2 anchored = scroll.content.anchoredPosition;
                    scroll.content.anchoredPosition = anchored;
                }

                NormalizeBuySelection(buyList, FindSelectedBuyIndex(buyList));
            }
            else
            {
                // Header is focused - just ensure header is marked selected and items deselected
                MarkHeaderSelected(_buyHeaderLookup, _focusedBuyHeader);
                ClearBuyItemSelection(buyList);
            }

            try
            {
                int childCount = listRoot.childCount;
                int sample = Math.Min(childCount, 15);
                for (int i = 0; i < sample; i++)
                {
                    Transform c = listRoot.GetChild(i);
                    RectTransform rt = c as RectTransform;
                    string pos = rt != null ? $"pos={rt.anchoredPosition}" : "";
                }
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogWarning($"[UIManager] Failed to list buy children: {ex.Message}");
            }
        }

        private static int FindSelectedBuyIndex(List<GameObject> buyList)
        {
            if (buyList == null) return -1;

            for (int i = 0; i < buyList.Count; i++)
            {
                if (buyList[i]?.transform.Find("selected")?.gameObject.activeSelf == true)
                    return i;
            }
            return -1;
        }

        private static void EnsureBuySelectionVisible(StoreGui gui, List<GameObject> buyList)
        {
            if (gui == null || buyList == null) return;

            if (!string.IsNullOrEmpty(_focusedBuyHeader))
            {
                MarkHeaderSelected(_buyHeaderLookup, _focusedBuyHeader);
                ClearBuyItemSelection(buyList);
                return;
            }

            int selected = FindSelectedBuyIndex(buyList);
            int fallbackIndex = FindNearestVisibleBuyIndex(selected >= 0 ? selected : 0, buyList.Count);

            if (_focusedBuyIndex >= 0 && IsBuyIndexVisible(_focusedBuyIndex, buyList.Count))
            {
                StoreGuiPatches.InvokeSelectItem(gui, _focusedBuyIndex, false);
                return;
            }

            if (selected >= 0 && IsBuyIndexVisible(selected, buyList.Count))
            {
                _focusedBuyIndex = selected;
                return;
            }

            StoreGuiPatches.InvokeSelectItem(gui, fallbackIndex, false);
            _focusedBuyIndex = fallbackIndex;
        }

        #endregion
    }
}