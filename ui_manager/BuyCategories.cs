using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HaldorOverhaul
{
    internal static partial class UIManager
    {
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

            // Apply ordering and positioning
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

            EnsureBuySelectionVisible(gui, buyList);
            NormalizeBuySelection(buyList, _focusedBuyIndex);

            ScrollRect scroll = listRoot.parent?.GetComponent<ScrollRect>();
            if (scroll != null && scroll.content == listRoot)
            {
                Vector2 anchored = scroll.content.anchoredPosition;
                scroll.content.anchoredPosition = anchored;
            }

            NormalizeBuySelection(buyList, FindSelectedBuyIndex(buyList));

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
    }
}
