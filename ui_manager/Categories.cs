using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HaldorOverhaul
{
    internal static partial class UIManager
    {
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

            // Clamp to our bucket list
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

            // Add a background tint to distinguish headers from items
            Image headerBg = header.GetComponent<Image>();
            if (headerBg == null)
                headerBg = header.AddComponent<Image>();
            headerBg.color = new Color(0.4f, 0.35f, 0.2f, 0.5f); // Subtle gold/brown tint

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
                        iconImage.color = new Color(1f, 0.85f, 0.5f, 1f); // Slight gold tint on icon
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
                // Style the header text to stand out
                nameText.color = new Color(1f, 0.85f, 0.4f, 1f); // Gold/yellow color
                nameText.fontStyle = FontStyles.Bold;
                nameText.fontSize = nameText.fontSize * 1.1f; // Slightly larger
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

        private static void ToggleSellCategory(string category)
        {
            if (string.IsNullOrEmpty(category)) return;

            bool collapsed = _sellCategoryCollapsed.TryGetValue(category, out bool state) && state;
            _sellCategoryCollapsed[category] = !collapsed;

            Vector2? scrollPos = GetSellScrollPosition();
            float? scrollNorm = GetSellScrollNormalized();

            SetActiveTab(ActiveTab.Sell);
            _selectedSellIndex = -1;
            _focusedSellHeader = category;
            MarkHeaderSelected(_sellHeaderLookup, category);
            RelayoutSellList(false);

            if (scrollPos.HasValue || scrollNorm.HasValue)
                RestoreSellScroll(scrollPos, scrollNorm);
        }

        private static void ToggleBuyCategory(string category)
        {
            if (string.IsNullOrEmpty(category) || _currentStore == null) return;

            bool collapsed = _buyCategoryCollapsed.TryGetValue(category, out bool state) && state;
            _buyCategoryCollapsed[category] = !collapsed;

            Vector2? scrollPos = GetBuyScrollPosition(_currentStore);
            float? scrollNorm = GetBuyScrollNormalized(_currentStore);

            SetActiveTab(ActiveTab.Buy);
            _focusedBuyHeader = category;
            _focusedBuyIndex = -1;

            List<GameObject> buyList = StoreGuiPatches.GetItemList(_currentStore);
            List<Trader.TradeItem> tradeItems = StoreGuiPatches.GetTradeItems(_currentStore);

            MarkHeaderSelected(_buyHeaderLookup, category);
            ClearBuyItemSelection(buyList);
            ApplyBuyCategories(_currentStore, buyList, tradeItems);

            if (scrollPos.HasValue || scrollNorm.HasValue)
                RestoreBuyScroll(_currentStore, scrollPos, scrollNorm);
        }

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
    }
}
