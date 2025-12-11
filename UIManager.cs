using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HaldorTradingOverhaul
{
    internal static class UIManager
    {
        private const float PositionDelta = 35f;
        private const float SellPanelOffset = 250f;

        // UI References
        private static GameObject _sellPanel;
        private static Button _sellButton;
        private static RectTransform _sellListRoot;
        private static GameObject _sellListElementPrefab;
        private static ScrollRectEnsureVisible _sellItemEnsureVisible;
        private static TMP_Text _playerCoinsText;

        // List sizing
        private static float _itemSpacing;
        private static float _itemListBaseSize;

        // State
        internal static readonly List<GameObject> SellItemList = new List<GameObject>();
        internal static readonly List<SellRow> SellRows = new List<SellRow>();
        private static int _selectedSellIndex = -1;
        private static StoreGui _currentStore;

        // Cached reflection
        private static MethodInfo _selectItemMethod;
        private static MethodInfo _getPlayerCoinsMethod;
        private static MethodInfo _localizeMethod;
        private static object _localizationInstance;
        private static bool _reflectionCached;
        private static bool _localizationCached;

        internal sealed class SellRow
        {
            public ItemDrop.ItemData Item;
            public int TotalPrice;
            public int Stack;
            public GameObject RowObject;
        }

        private static void CacheReflection()
        {
            if (_reflectionCached)
                return;

            _reflectionCached = true;

            try
            {
                BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                _selectItemMethod = typeof(StoreGui).GetMethod("SelectItem", flags, null, new[] { typeof(int), typeof(bool) }, null);
                _getPlayerCoinsMethod = typeof(StoreGui).GetMethod("GetPlayerCoins", flags);
            }
            catch (Exception ex)
            {
                HaldorTradingOverhaul.Log.LogWarning($"[UIManager] Reflection cache failed: {ex.Message}");
            }
        }

        private static void CacheLocalization()
        {
            if (_localizationCached)
                return;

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
            catch (Exception ex)
            {
                HaldorTradingOverhaul.Log.LogWarning($"[UIManager] Localization cache failed: {ex.Message}");
            }
        }

        internal static bool IsOpen()
        {
            return _sellPanel != null && _sellPanel.activeInHierarchy;
        }

        internal static void OnStoreOpened(StoreGui gui)
        {
            if (gui == null || Player.m_localPlayer == null)
                return;

            CacheReflection();
            CacheLocalization();
            _currentStore = gui;

            // Recreate panel if it was destroyed (death/reload)
            if (_sellPanel == null)
            {
                InitSellPanel(gui);
            }

            if (_sellPanel != null)
                _sellPanel.SetActive(true);

            FillSellableList();
        }

        internal static void OnStoreClosed()
        {
            if (_sellPanel != null)
                _sellPanel.SetActive(false);

            _currentStore = null;
        }

        private static void InitSellPanel(StoreGui gui)
        {
            if (gui.m_rootPanel == null || gui.m_listElement == null)
                return;

            _itemSpacing = gui.m_itemSpacing;

            try
            {
                FieldInfo baseSizeField = typeof(StoreGui).GetField("m_itemlistBaseSize", BindingFlags.NonPublic | BindingFlags.Instance);
                if (baseSizeField != null)
                    _itemListBaseSize = (float)baseSizeField.GetValue(gui);
                else
                    _itemListBaseSize = 300f;
            }
            catch
            {
                _itemListBaseSize = 300f;
            }

            // Clone buy panel to create sell panel
            _sellPanel = UnityEngine.Object.Instantiate(gui.m_rootPanel, gui.m_rootPanel.transform);
            _sellPanel.name = "StoreSell";
            _sellPanel.SetActive(true);
            _sellPanel.transform.localPosition = new Vector3(SellPanelOffset, 0f, 0f);

            // Adjust buy panel root size
            RectTransform rootRect = gui.m_rootPanel.GetComponent<RectTransform>();
            rootRect.sizeDelta += new Vector2(0f, PositionDelta);

            // Move buy list element template down
            RectTransform listElementRect = gui.m_listElement.GetComponent<RectTransform>();
            listElementRect.localPosition -= new Vector3(0f, PositionDelta, 0f);

            // Remove cloned unnecessary elements from sell panel
            DestroyChildSafe(_sellPanel.transform, "SellPanel");
            DestroyChildSafe(_sellPanel.transform, "border (1)");
            DestroyChildSafe(_sellPanel.transform, "bkg");

            // Move buy panel ItemList down
            Transform buyItemList = gui.m_rootPanel.transform.Find("ItemList");
            if (buyItemList != null)
                buyItemList.localPosition -= new Vector3(0f, PositionDelta, 0f);

            // Move sell panel ItemList down
            Transform sellItemListTransform = _sellPanel.transform.Find("ItemList");
            if (sellItemListTransform != null)
                sellItemListTransform.localPosition -= new Vector3(0f, PositionDelta, 0f);

            // Setup coin display - use BUY panel coins and center them
            Transform buyCoins = gui.m_rootPanel.transform.Find("coins");
            Transform sellCoins = _sellPanel.transform.Find("coins");

            // Hide sell panel coins completely
            if (sellCoins != null)
                sellCoins.gameObject.SetActive(false);

            // Center buy panel coins between the two panels
            if (buyCoins != null)
            {
                // Move down first
                buyCoins.localPosition -= new Vector3(0f, PositionDelta, 0f);
                
                // Center horizontally: buy panel is at 0, sell panel is at 250
                // Center point is at 125
                Vector3 pos = buyCoins.localPosition;
                buyCoins.localPosition = new Vector3(125f, pos.y, pos.z);

                // Get the text component for updating
                Transform coinsText = buyCoins.Find("coins");
                if (coinsText != null)
                    _playerCoinsText = coinsText.GetComponent<TMP_Text>();
            }

            // Get sell list components
            Transform sellItems = _sellPanel.transform.Find("ItemList/Items");
            if (sellItems == null)
            {
                HaldorTradingOverhaul.Log.LogError("[UIManager] Could not find ItemList/Items in sell panel");
                return;
            }

            Transform listRootTransform = sellItems.Find("ListRoot");
            Transform listElementTransform = sellItems.Find("ItemElement");

            if (listRootTransform == null || listElementTransform == null)
            {
                HaldorTradingOverhaul.Log.LogError("[UIManager] Could not find ListRoot or ItemElement");
                return;
            }

            _sellListRoot = listRootTransform.GetComponent<RectTransform>();
            _sellListElementPrefab = listElementTransform.gameObject;
            _sellItemEnsureVisible = sellItems.GetComponent<ScrollRectEnsureVisible>();

            _sellListElementPrefab.SetActive(false);

            // Clear any cloned items from sell list
            for (int i = _sellListRoot.childCount - 1; i >= 0; i--)
            {
                Transform child = _sellListRoot.GetChild(i);
                if (child.gameObject != _sellListElementPrefab)
                    UnityEngine.Object.Destroy(child.gameObject);
            }

            // Change BUY panel header from "Store" to "Buy"
            Transform buyTopic = gui.m_rootPanel.transform.Find("topic");
            if (buyTopic != null)
            {
                TMP_Text buyHeader = buyTopic.GetComponent<TMP_Text>();
                if (buyHeader != null)
                {
                    // $store_buy may not exist in vanilla, so use fallback
                    string buyText = Localize("$store_buy");
                    if (buyText == "store buy" || buyText == "$store_buy")
                        buyText = "Buy";
                    buyHeader.text = buyText;
                }
            }

            // Change SELL panel header to "Sell"
            Transform sellTopic = _sellPanel.transform.Find("topic");
            if (sellTopic != null)
            {
                TMP_Text sellHeader = sellTopic.GetComponent<TMP_Text>();
                if (sellHeader != null)
                {
                    string sellText = Localize("$store_sell");
                    if (sellText == "store sell" || sellText == "$store_sell")
                        sellText = "Sell";
                    sellHeader.text = sellText;
                }
            }

            // Setup sell button
            Transform sellButtonTransform = _sellPanel.transform.Find("BuyButton");
            if (sellButtonTransform != null)
            {
                // Change button label to "Sell"
                Transform textTransform = sellButtonTransform.Find("Text");
                if (textTransform != null)
                {
                    TMP_Text buttonLabel = textTransform.GetComponent<TMP_Text>();
                    if (buttonLabel != null)
                    {
                        string sellText = Localize("$store_sell");
                        if (sellText == "store sell" || sellText == "$store_sell")
                            sellText = "Sell";
                        buttonLabel.text = sellText;
                    }
                }

                // Move button down
                sellButtonTransform.localPosition -= new Vector3(0f, PositionDelta, 0f);

                // Setup gamepad hint for X button
                UIGamePad gamepad = sellButtonTransform.GetComponent<UIGamePad>();
                if (gamepad != null)
                {
                    gamepad.m_zinputKey = "JoyButtonX";
                }

                // Setup button click handler
                _sellButton = sellButtonTransform.GetComponent<Button>();
                if (_sellButton != null)
                {
                    _sellButton.onClick.RemoveAllListeners();
                    _sellButton.onClick.AddListener(OnSellButtonClicked);
                    _sellButton.interactable = false;
                }
            }

            // Extend border to cover both panels
            Transform buyBorder = gui.m_rootPanel.transform.Find("border (1)");
            if (buyBorder != null)
            {
                RectTransform borderRect = buyBorder.GetComponent<RectTransform>();
                if (borderRect != null)
                    borderRect.anchorMax = new Vector2(2f, 1f);
            }

            HaldorTradingOverhaul.Log.LogInfo("[UIManager] Sell panel initialized");
        }

        private static void DestroyChildSafe(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child != null)
                UnityEngine.Object.Destroy(child.gameObject);
        }

        internal static void FillSellableList()
        {
            ClearSellList();

            if (_sellListRoot == null || _sellListElementPrefab == null || _currentStore == null)
                return;

            Player player = Player.m_localPlayer;
            if (player == null)
                return;

            Inventory inv = ((Humanoid)player).GetInventory();
            if (inv == null)
                return;

            List<ItemDrop.ItemData> allItems = inv.GetAllItems();
            if (allItems == null || allItems.Count == 0)
                return;

            string coinName = _currentStore.m_coinPrefab?.m_itemData?.m_shared?.m_name;

            var sellConfigByPrefab = ConfigLoader.SellEntries
                .Where(e => !string.IsNullOrEmpty(e.prefab))
                .GroupBy(e => e.prefab, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            foreach (ItemDrop.ItemData item in allItems)
            {
                if (item == null || item.m_shared == null)
                    continue;

                // Skip coins
                if (!string.IsNullOrEmpty(coinName) && item.m_shared.m_name == coinName)
                    continue;

                string prefabName = item.m_dropPrefab != null ? item.m_dropPrefab.name : item.m_shared.m_name;
                if (string.IsNullOrEmpty(prefabName))
                    continue;

                if (!sellConfigByPrefab.TryGetValue(prefabName, out TradeEntry entry))
                    continue;

                int totalPrice = CalculateSellPrice(entry, item.m_stack);
                if (totalPrice <= 0)
                    continue;

                AddSellRow(item, totalPrice);
            }

            // Set list content size
            float contentHeight = SellRows.Count * _itemSpacing;
            float listHeight = Mathf.Max(_itemListBaseSize, contentHeight);
            _sellListRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, listHeight);
        }

        private static int CalculateSellPrice(TradeEntry entry, int stackSize)
        {
            int groupSize = Mathf.Max(1, entry.stack);
            float pricePerItem = (float)entry.price / groupSize;
            return Mathf.Max(1, Mathf.RoundToInt(pricePerItem * stackSize));
        }

        private static void AddSellRow(ItemDrop.ItemData item, int price)
        {
            if (_sellListElementPrefab == null || _sellListRoot == null || _currentStore == null)
                return;

            GameObject element = UnityEngine.Object.Instantiate(_sellListElementPrefab, _sellListRoot);
            element.SetActive(true);

            RectTransform rowRect = element.transform as RectTransform;
            int index = SellRows.Count;

            // Position the row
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

            // Click handler
            Button button = element.GetComponent<Button>();
            if (button != null)
            {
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

        private static void OnSellItemClicked(int index)
        {
            DeselectBuySide();
            SelectSellItem(index, false);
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

        internal static void SelectSellItem(int index, bool center)
        {
            if (index >= 0)
                DeselectBuySide();

            if (SellItemList.Count == 0)
                index = -1;
            else if (index >= 0)
                index = Mathf.Clamp(index, 0, SellItemList.Count - 1);

            // Always center on first item
            center = center || index == 0;

            _selectedSellIndex = index;

            // Update visual selection
            for (int i = 0; i < SellItemList.Count; i++)
            {
                GameObject row = SellItemList[i];
                if (row == null)
                    continue;

                Transform selected = row.transform.Find("selected");
                if (selected != null)
                    selected.gameObject.SetActive(i == index);
            }

            // Scroll to item
            if (center && index >= 0 && index < SellItemList.Count && _sellItemEnsureVisible != null)
            {
                RectTransform itemRect = SellItemList[index].transform as RectTransform;
                if (itemRect != null)
                    _sellItemEnsureVisible.CenterOnItem(itemRect);
            }

            // Update sell button
            if (_sellButton != null)
                _sellButton.interactable = index >= 0;
        }

        internal static void DeselectSellSide()
        {
            _selectedSellIndex = -1;

            for (int i = 0; i < SellItemList.Count; i++)
            {
                GameObject row = SellItemList[i];
                if (row == null)
                    continue;

                Transform selected = row.transform.Find("selected");
                if (selected != null)
                    selected.gameObject.SetActive(false);
            }

            if (_sellButton != null)
                _sellButton.interactable = false;
        }

        internal static void DeselectBuySide()
        {
            if (_currentStore == null || _selectItemMethod == null)
                return;

            try
            {
                _selectItemMethod.Invoke(_currentStore, new object[] { -1, false });
            }
            catch { }
        }

        private static void OnSellButtonClicked()
        {
            SellSelectedItem(_currentStore);
        }

        /// <summary>
        /// Sell the currently selected item. Called from both button click and controller X press.
        /// </summary>
        internal static void SellSelectedItem(StoreGui store)
        {
            if (store == null)
                return;

            if (_selectedSellIndex < 0 || _selectedSellIndex >= SellRows.Count)
                return;

            Player player = Player.m_localPlayer;
            if (player == null)
                return;

            Inventory inv = ((Humanoid)player).GetInventory();
            if (inv == null)
                return;

            SellRow row = SellRows[_selectedSellIndex];
            if (row.Item == null)
                return;

            ItemDrop coinPrefab = store.m_coinPrefab;
            if (coinPrefab == null)
                return;

            int previousIndex = _selectedSellIndex;
            string itemName = Localize(row.Item.m_shared.m_name);
            Sprite itemIcon = null;
            try { itemIcon = row.Item.GetIcon(); }
            catch { }

            // Remove item from inventory
            inv.RemoveItem(row.Item);

            // Add coins
            string coinPrefabName = coinPrefab.gameObject.name;
            inv.AddItem(
                coinPrefabName,
                row.TotalPrice,
                coinPrefab.m_itemData.m_quality,
                coinPrefab.m_itemData.m_variant,
                0L,
                "",
                false);

            // Play sell effect
            if (store.m_sellEffects != null)
                store.m_sellEffects.Create(store.transform.position, Quaternion.identity, null, 1f, -1);

            // Show message with proper localization
            string soldMessage = Localize("$msg_sold");
            ((Character)player).Message(
                MessageHud.MessageType.TopLeft,
                soldMessage + " " + itemName,
                row.TotalPrice,
                itemIcon);

            // Refresh sell list
            FillSellableList();

            // Restore selection position
            if (SellRows.Count > 0)
                SelectSellItem(Mathf.Min(previousIndex, SellRows.Count - 1), false);
        }

        internal static int GetSelectedSellIndex()
        {
            return _selectedSellIndex;
        }

        internal static StoreGui GetCurrentStore()
        {
            return _currentStore;
        }

        /// <summary>
        /// Update the centered coin display with current player coins.
        /// </summary>
        internal static void UpdateCoinsDisplay(StoreGui gui)
        {
            if (_playerCoinsText == null || gui == null || _getPlayerCoinsMethod == null)
                return;

            try
            {
                int coins = (int)_getPlayerCoinsMethod.Invoke(gui, null);
                _playerCoinsText.text = coins.ToString();
            }
            catch { }
        }

        /// <summary>
        /// Localize a string token using the game's Localization system.
        /// </summary>
        internal static string Localize(string token)
        {
            if (string.IsNullOrEmpty(token))
                return token;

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

            // Fallback: strip $ and underscores
            string clean = token;
            if (clean.StartsWith("$"))
                clean = clean.Substring(1);

            return clean.Replace('_', ' ');
        }
    }
}