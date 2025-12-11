using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HaldorOverhaul
{
    internal static class UIManager
    {
        private const float PositionDelta = 35f;
        private const float SellPanelOffset = 250f;
        private static readonly HashSet<int> AdjustedStores = new HashSet<int>();

        // UI References
        private static GameObject _sellPanel;
        private static Button _sellButton;
        private static RectTransform _sellListRoot;
        private static GameObject _sellListElementPrefab;
        private static ScrollRectEnsureVisible _sellItemEnsureVisible;
        private static TMP_Text _playerCoinsText;
        private static int _lastInventoryHash = -1;

        // List sizing
        private static float _itemSpacing;
        private static float _itemListBaseSize;

        // State
        internal static readonly List<GameObject> SellItemList = new List<GameObject>();
        internal static readonly List<SellRow> SellRows = new List<SellRow>();
        private static int _selectedSellIndex = -1;
        private static StoreGui _currentStore;

        // Localization cache
        private static MethodInfo _localizeMethod;
        private static object _localizationInstance;
        private static bool _localizationCached;

        internal sealed class SellRow
        {
            public ItemDrop.ItemData Item;
            public int TotalPrice;
            public int Stack;
            public GameObject RowObject;
        }

        private static void CacheLocalization()
        {
            if (_localizationCached) return;
            _localizationCached = true;

            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type locType = asm.GetType("Localization");
                    if (locType != null)
                    {
                        PropertyInfo instanceProp = locType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static);
                        _localizationInstance = instanceProp?.GetValue(null);

                        if (_localizationInstance == null)
                        {
                            FieldInfo instanceField = locType.GetField("instance", BindingFlags.Public | BindingFlags.Static);
                            _localizationInstance = instanceField?.GetValue(null);
                        }

                        if (_localizationInstance != null)
                        {
                            _localizeMethod = locType.GetMethod("Localize", new[] { typeof(string) });
                        }
                        break;
                    }
                }
            }
            catch { }
        }

        internal static bool IsOpen()
        {
            try
            {
                // Check for null or destroyed Unity object
                if (_sellPanel == null) return false;
                // Unity's implicit bool conversion handles destroyed objects
                if (!_sellPanel) return false;
                return _sellPanel.activeInHierarchy;
            }
            catch
            {
                return false;
            }
        }

        internal static int GetSelectedSellIndex()
        {
            return _selectedSellIndex;
        }

        internal static void OnStoreOpened(StoreGui gui)
        {
            if (gui == null || Player.m_localPlayer == null) return;

            CacheLocalization();
            bool needsRecreate = !StoreGuiPatches.IsInitialized();

            if (_sellPanel == null || !_sellPanel)
            {
                needsRecreate = true;
            }
            else
            {
                try
                {
                    Transform panelTransform = _sellPanel.transform;
                    Transform parent = panelTransform?.parent;
                    if (panelTransform == null || parent == null || parent != gui.m_rootPanel.transform)
                    {
                        HaldorOverhaul.Log.LogInfo("[UIManager] Detected stale sell panel, recreating...");
                        needsRecreate = true;
                    }
                    else if (_sellListRoot == null || !_sellListRoot ||
                             _sellListElementPrefab == null || !_sellListElementPrefab ||
                             _sellButton == null || !_sellButton)
                    {
                        HaldorOverhaul.Log.LogInfo("[UIManager] Missing sell UI references, recreating...");
                        needsRecreate = true;
                    }
                }
                catch
                {
                    needsRecreate = true;
                }
            }

            if (needsRecreate)
            {
                ResetUIReferences();
                InitSellPanel(gui);
            }

            _currentStore = gui;

            if (_sellPanel != null)
            {
                try { _sellPanel.SetActive(true); }
                catch { }
            }

            FillSellableList();
            UpdateCoinsDisplay(gui);
            ResetBuyListScroll(gui);
        }

        /// <summary>
        /// Reset all UI references when panel needs to be recreated.
        /// </summary>
        private static void ResetUIReferences()
        {
            if (_sellPanel != null)
                UnityEngine.Object.Destroy(_sellPanel);

            _sellPanel = null;
            _sellButton = null;
            _sellListRoot = null;
            _sellListElementPrefab = null;
            _sellItemEnsureVisible = null;
            _playerCoinsText = null;
            SellItemList.Clear();
            SellRows.Clear();
            _selectedSellIndex = -1;
            _lastInventoryHash = -1;
            _currentStore = null;

            // Also reset patch initialization flag
            StoreGuiPatches.ResetInitialization();
        }

        internal static void OnStoreClosed()
        {
            ResetUIReferences();
        }

        private static void InitSellPanel(StoreGui gui)
        {
            try
            {
                if (gui == null || gui.m_rootPanel == null || gui.m_listElement == null) return;

                _itemSpacing = gui.m_itemSpacing;

                int guiId = gui.GetInstanceID();
                bool alreadyAdjusted = AdjustedStores.Contains(guiId);

                try
                {
                    FieldInfo baseSizeField = typeof(StoreGui).GetField("m_itemlistBaseSize",
                        BindingFlags.NonPublic | BindingFlags.Instance);
                    _itemListBaseSize = baseSizeField != null ? (float)baseSizeField.GetValue(gui) : 300f;
                }
                catch { _itemListBaseSize = 300f; }

                // Clone buy panel
                _sellPanel = UnityEngine.Object.Instantiate(gui.m_rootPanel, gui.m_rootPanel.transform);
                _sellPanel.name = "StoreSell";
                _sellPanel.SetActive(true);
                _sellPanel.transform.localPosition = new Vector3(SellPanelOffset, 0f, 0f);

                if (!alreadyAdjusted)
                {
                    RectTransform rootRect = gui.m_rootPanel.GetComponent<RectTransform>();
                    rootRect.sizeDelta += new Vector2(0f, PositionDelta);

                    RectTransform listElementRect = gui.m_listElement.GetComponent<RectTransform>();
                    listElementRect.localPosition -= new Vector3(0f, PositionDelta, 0f);

                    Transform buyItemList = gui.m_rootPanel.transform.Find("ItemList");
                    if (buyItemList != null)
                        buyItemList.localPosition -= new Vector3(0f, PositionDelta, 0f);

                    Transform buyCoins = gui.m_rootPanel.transform.Find("coins");
                    if (buyCoins != null)
                        buyCoins.gameObject.SetActive(false);

                    Transform buyBorder = gui.m_rootPanel.transform.Find("border (1)");
                    if (buyBorder != null)
                    {
                        RectTransform borderRect = buyBorder.GetComponent<RectTransform>();
                        if (borderRect != null)
                            borderRect.anchorMax = new Vector2(2f, 1f);
                    }

                    AdjustedStores.Add(guiId);
                }

                // Remove duplicate elements
                DestroyChildSafe(_sellPanel.transform, "SellPanel");
                DestroyChildSafe(_sellPanel.transform, "border (1)");
                DestroyChildSafe(_sellPanel.transform, "bkg");

            // Align sell panel elements to match current buy panel positions
            Transform buyItemListAlign = gui.m_rootPanel.transform.Find("ItemList");
            Transform sellItemListTransform = _sellPanel.transform.Find("ItemList");
            if (sellItemListTransform != null && buyItemListAlign != null)
                sellItemListTransform.localPosition = buyItemListAlign.localPosition;

            Transform buyCoinsAlign = gui.m_rootPanel.transform.Find("coins");
            Transform sellCoins = _sellPanel.transform.Find("coins");
            if (sellCoins != null)
            {
                sellCoins.gameObject.SetActive(true);

                if (buyCoinsAlign != null)
                    sellCoins.localPosition = buyCoinsAlign.localPosition;

                Transform coinsText = sellCoins.Find("coins");
                if (coinsText != null)
                    _playerCoinsText = coinsText.GetComponent<TMP_Text>();
            }

                // Get sell list components
                Transform sellItems = _sellPanel.transform.Find("ItemList/Items");
                if (sellItems == null) return;

                Transform listRootTransform = sellItems.Find("ListRoot");
                Transform listElementTransform = sellItems.Find("ItemElement");

                if (listRootTransform == null || listElementTransform == null) return;

                _sellListRoot = listRootTransform.GetComponent<RectTransform>();
                _sellListElementPrefab = listElementTransform.gameObject;
                _sellItemEnsureVisible = sellItems.GetComponent<ScrollRectEnsureVisible>();

                _sellListElementPrefab.SetActive(false);

                // Clear cloned items
                for (int i = _sellListRoot.childCount - 1; i >= 0; i--)
                {
                    Transform child = _sellListRoot.GetChild(i);
                    if (child.gameObject != _sellListElementPrefab)
                        UnityEngine.Object.Destroy(child.gameObject);
                }

                // Set headers
                Transform buyTopic = gui.m_rootPanel.transform.Find("topic");
                if (buyTopic != null)
                {
                    TMP_Text buyHeader = buyTopic.GetComponent<TMP_Text>();
                    if (buyHeader != null)
                        buyHeader.text = "Buy";
                }

                Transform sellTopic = _sellPanel.transform.Find("topic");
                if (sellTopic != null)
                {
                    TMP_Text sellHeader = sellTopic.GetComponent<TMP_Text>();
                    if (sellHeader != null)
                        sellHeader.text = "Sell";
                }

                // Setup sell button
            Transform sellButtonTransform = _sellPanel.transform.Find("BuyButton");
            if (sellButtonTransform != null)
            {
                // Align sell button position with the buy button to avoid drift on reopen
                Transform buyButtonTransform = gui.m_rootPanel.transform.Find("BuyButton");
                if (buyButtonTransform != null)
                {
                    sellButtonTransform.localPosition = buyButtonTransform.localPosition;
                }
                else
                {
                    sellButtonTransform.localPosition -= new Vector3(0f, PositionDelta, 0f);
                }

                Transform textTransform = sellButtonTransform.Find("Text");
                if (textTransform != null)
                {
                    TMP_Text buttonLabel = textTransform.GetComponent<TMP_Text>();
                    if (buttonLabel != null)
                        buttonLabel.text = "Sell";
                }

                UIGamePad gamepad = sellButtonTransform.GetComponent<UIGamePad>();
                if (gamepad != null)
                    gamepad.m_zinputKey = "JoyButtonX";

                    _sellButton = sellButtonTransform.GetComponent<Button>();
                    if (_sellButton != null)
                    {
                        _sellButton.onClick.RemoveAllListeners();
                        _sellButton.onClick.AddListener(OnSellButtonClicked);
                        _sellButton.interactable = false;
                    }
                }

                HaldorOverhaul.Log.LogInfo("[UIManager] Sell panel initialized");

                // Mark as initialized so Trader patch starts working
                StoreGuiPatches.MarkInitialized();

                // Force a FillList refresh now that we're initialized
                // This will populate custom items
                if (gui != null)
                {
                    try
                    {
                        MethodInfo fillListMethod = typeof(StoreGui).GetMethod("FillList",
                            BindingFlags.NonPublic | BindingFlags.Instance);
                        fillListMethod?.Invoke(gui, null);
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogError($"[UIManager] InitSellPanel error: {ex.Message}");
                ResetUIReferences();
            }
        }

        private static void DestroyChildSafe(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child != null)
                UnityEngine.Object.Destroy(child.gameObject);
        }

        internal static void FillSellableList()
        {
            // CRITICAL: Save selection BEFORE clearing
            int savedSelectionIndex = _selectedSellIndex;

            ClearSellList();

            if (_sellListRoot == null || _sellListElementPrefab == null || _currentStore == null) return;

            Player player = Player.m_localPlayer;
            if (player == null) return;

            Inventory inv = ((Humanoid)player).GetInventory();
            if (inv == null) return;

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

                int totalPrice = CalculateSellPrice(entry, item.m_stack);
                if (totalPrice <= 0) continue;

                AddSellRow(item, totalPrice);
            }

            float contentHeight = SellRows.Count * _itemSpacing;
            float listHeight = Mathf.Max(_itemListBaseSize, contentHeight);
            _sellListRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, listHeight);

            // CRITICAL: Restore selection AFTER rebuilding
            if (savedSelectionIndex >= 0 && SellRows.Count > 0)
            {
                int restoredIndex = Mathf.Min(savedSelectionIndex, SellRows.Count - 1);
                SelectSellItemInternal(restoredIndex, false);
            }

            HaldorOverhaul.Log.LogDebug($"[UIManager] Filled sell list with {SellRows.Count} items");
            _lastInventoryHash = inventoryHash;
        }

        private static int CalculateSellPrice(TradeEntry entry, int stackSize)
        {
            int groupSize = Mathf.Max(1, entry.stack);
            float pricePerItem = (float)entry.price / groupSize;
            return Mathf.Max(1, Mathf.RoundToInt(pricePerItem * stackSize));
        }

        private static void AddSellRow(ItemDrop.ItemData item, int price)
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

            // Icon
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

            // Name
            Transform nameTransform = element.transform.Find("name");
            if (nameTransform != null)
            {
                TMP_Text nameText = nameTransform.GetComponent<TMP_Text>();
                if (nameText != null)
                {
                    string text = Localize(item.m_shared.m_name);
                    if (item.m_stack > 1)
                        text += " x" + item.m_stack;
                    nameText.text = text;
                }
            }

            // Price
            Transform priceTransform = element.transform.Find("coin_bkg/price");
            if (priceTransform != null)
            {
                TMP_Text priceText = priceTransform.GetComponent<TMP_Text>();
                if (priceText != null)
                    priceText.text = price.ToString();
            }

            // Disable tooltip
            Component tooltip = element.GetComponent("UITooltip");
            if (tooltip != null)
                UnityEngine.Object.Destroy(tooltip);

            // Setup click handler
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
                RowObject = element
            });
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
            _selectedSellIndex = -1;

            if (_sellButton != null)
                _sellButton.interactable = false;
        }

        private static void OnSellItemClicked(int index)
        {
            HaldorOverhaul.Log.LogInfo($"[UIManager] Sell item clicked: index={index}");
            SelectSellItem(index, false);
        }

        /// <summary>
        /// Public method that also deselects buy side
        /// </summary>
        internal static void SelectSellItem(int index, bool center)
        {
            // Deselect buy side when selecting sell side
            if (index >= 0)
            {
                DeselectBuySide();
            }

            SelectSellItemInternal(index, center);
        }

        /// <summary>
        /// Internal method that doesn't touch buy side - used for restoring selection
        /// </summary>
        private static void SelectSellItemInternal(int index, bool center)
        {
            if (SellItemList.Count == 0)
                index = -1;
            else if (index >= 0)
                index = Mathf.Clamp(index, 0, SellItemList.Count - 1);

            center = center || index == 0;
            _selectedSellIndex = index;

            // Update visuals
            for (int i = 0; i < SellItemList.Count; i++)
            {
                GameObject row = SellItemList[i];
                if (row == null) continue;

                Transform selected = row.transform.Find("selected");
                if (selected != null)
                    selected.gameObject.SetActive(i == index);
            }

            // Scroll
            if (center && index >= 0 && index < SellItemList.Count && _sellItemEnsureVisible != null)
            {
                RectTransform itemRect = SellItemList[index].transform as RectTransform;
                if (itemRect != null)
                    _sellItemEnsureVisible.CenterOnItem(itemRect);
            }

            // Update button
            if (_sellButton != null)
                _sellButton.interactable = index >= 0;

            HaldorOverhaul.Log.LogDebug($"[UIManager] Selection: index={_selectedSellIndex}, interactable={_sellButton?.interactable}");
        }

        internal static void DeselectSellSide()
        {
            _selectedSellIndex = -1;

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
            StoreGuiPatches.InvokeSelectItem(_currentStore, -1, false);
        }

        private static void OnSellButtonClicked()
        {
            HaldorOverhaul.Log.LogInfo($"[UIManager] Sell button clicked! Index={_selectedSellIndex}");
            SellSelectedItem(_currentStore);
        }

        internal static void SellSelectedItem(StoreGui store)
        {
            if (store == null) return;
            if (SellRows.Count == 0) return;

            int index = _selectedSellIndex;

            // Fallback: scan for visual selection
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

            Player player = Player.m_localPlayer;
            if (player == null) return;

            Inventory inv = ((Humanoid)player).GetInventory();
            if (inv == null) return;

            SellRow row = SellRows[index];
            if (row == null || row.Item == null) return;

            ItemDrop coinPrefab = store.m_coinPrefab;
            if (coinPrefab == null) return;

            int previousIndex = index;
            string itemName = Localize(row.Item.m_shared.m_name);
            int sellPrice = row.TotalPrice;

            Sprite itemIcon = null;
            try { itemIcon = row.Item.GetIcon(); }
            catch { }

            HaldorOverhaul.Log.LogInfo($"[UIManager] Selling '{itemName}' for {sellPrice} coins");

            bool removed = inv.RemoveItem(row.Item);
            if (!removed)
            {
                HaldorOverhaul.Log.LogWarning("[UIManager] Failed to remove item");
                return;
            }

            string coinPrefabName = coinPrefab.gameObject.name;
            inv.AddItem(coinPrefabName, sellPrice, coinPrefab.m_itemData.m_quality,
                coinPrefab.m_itemData.m_variant, 0L, "", false);

            if (store.m_sellEffects != null)
                store.m_sellEffects.Create(store.transform.position, Quaternion.identity, null, 1f, -1);

            string soldText = Localize("$msg_sold");
            ((Character)player).Message(MessageHud.MessageType.TopLeft, soldText + " " + itemName, sellPrice, itemIcon);

            HaldorOverhaul.Log.LogInfo($"[UIManager] Successfully sold '{itemName}'");

            // Refresh and restore selection
            FillSellableList();

            if (SellRows.Count > 0)
                SelectSellItemInternal(Mathf.Min(previousIndex, SellRows.Count - 1), false);
        }

        internal static void UpdateCoinsDisplay(StoreGui gui)
        {
            if (_playerCoinsText == null || gui == null) return;

            try
            {
                int coins = StoreGuiPatches.GetPlayerCoins(gui);
                _playerCoinsText.text = coins.ToString();
            }
            catch { }
        }

        internal static void ResetBuyListScroll(StoreGui gui)
        {
            if (gui == null || gui.m_rootPanel == null) return;

            Transform items = gui.m_rootPanel.transform.Find("ItemList/Items");
            if (items == null) return;

            ScrollRect scroll = items.GetComponent<ScrollRect>();
            if (scroll == null) return;

            scroll.velocity = Vector2.zero;

            if (scroll.content != null)
            {
                Vector2 pos = scroll.content.anchoredPosition;
                scroll.content.anchoredPosition = new Vector2(pos.x, 0f);
            }

            scroll.verticalNormalizedPosition = 1f;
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

        internal static string Localize(string token)
        {
            if (string.IsNullOrEmpty(token)) return token;

            CacheLocalization();

            if (_localizeMethod != null && _localizationInstance != null)
            {
                try
                {
                    string result = _localizeMethod.Invoke(_localizationInstance, new object[] { token }) as string;
                    if (!string.IsNullOrEmpty(result))
                        return result;
                }
                catch { }
            }

            string clean = token;
            if (clean.StartsWith("$"))
                clean = clean.Substring(1);

            return clean.Replace('_', ' ');
        }

        private static int CalculateInventoryHash(List<ItemDrop.ItemData> items)
        {
            if (items == null || items.Count == 0) return 0;

            unchecked
            {
                int hash = items.Count;
                for (int i = 0; i < items.Count; i++)
                {
                    ItemDrop.ItemData item = items[i];
                    if (item == null) continue;

                    hash = (hash * 397) ^ item.m_stack.GetHashCode();
                    hash = (hash * 397) ^ item.m_quality.GetHashCode();

                    if (item.m_dropPrefab != null)
                        hash = (hash * 397) ^ item.m_dropPrefab.name.GetHashCode();
                    else if (item.m_shared != null && item.m_shared.m_name != null)
                        hash = (hash * 397) ^ item.m_shared.m_name.GetHashCode();
                }

                return hash;
            }
        }
    }
}
