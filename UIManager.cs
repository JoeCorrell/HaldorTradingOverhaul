using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HaldorTradingOverhaul
{
    /// <summary>
    /// Manages the custom sell panel UI and handles sell operations.
    /// Creates a sell panel by cloning the vanilla buy panel and positioning it to the right.
    /// </summary>
    internal static class UIManager
    {
        //=============================================================================
        // CONSTANTS
        //=============================================================================
        
        private const float PositionDelta = 35f;      // Vertical offset for expanded UI
        private const float SellPanelOffset = 250f;   // Horizontal offset for sell panel

        //=============================================================================
        // UI REFERENCES
        //=============================================================================
        
        private static GameObject _sellPanel;                    // The cloned sell panel
        private static Button _sellButton;                       // Sell button on sell panel
        private static RectTransform _sellListRoot;              // Root for sell item list
        private static GameObject _sellListElementPrefab;        // Template for sell items
        private static ScrollRectEnsureVisible _sellItemEnsureVisible;  // Scroll helper
        private static TMP_Text _playerCoinsText;                // Player coins display

        //=============================================================================
        // LIST SIZING
        //=============================================================================
        
        private static float _itemSpacing;
        private static float _itemListBaseSize;

        //=============================================================================
        // STATE
        //=============================================================================
        
        internal static readonly List<GameObject> SellItemList = new List<GameObject>();
        internal static readonly List<SellRow> SellRows = new List<SellRow>();
        private static int _selectedSellIndex = -1;
        private static StoreGui _currentStore;

        //=============================================================================
        // CACHED REFLECTION
        //=============================================================================
        
        private static MethodInfo _selectItemMethod;
        private static MethodInfo _getPlayerCoinsMethod;
        private static MethodInfo _localizeMethod;
        private static object _localizationInstance;
        private static bool _reflectionCached;
        private static bool _localizationCached;

        //=============================================================================
        // DATA STRUCTURES
        //=============================================================================

        /// <summary>
        /// Represents a sellable item row in the sell panel.
        /// </summary>
        internal sealed class SellRow
        {
            public ItemDrop.ItemData Item;      // Reference to the actual inventory item
            public int TotalPrice;              // Calculated sell price for the stack
            public int Stack;                   // Stack size at time of listing
            public GameObject RowObject;        // UI row GameObject
        }

        //=============================================================================
        // REFLECTION CACHING
        //=============================================================================

        /// <summary>
        /// Cache StoreGui method references for later use.
        /// </summary>
        private static void CacheReflection()
        {
            if (_reflectionCached) return;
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

        /// <summary>
        /// Cache Localization class references for string translation.
        /// </summary>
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
                        // Try property first, then field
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

        //=============================================================================
        // PUBLIC API
        //=============================================================================

        /// <summary>
        /// Check if our sell panel is active and visible.
        /// </summary>
        internal static bool IsOpen()
        {
            return _sellPanel != null && _sellPanel.activeInHierarchy;
        }

        /// <summary>
        /// Called when the store GUI opens.
        /// </summary>
        internal static void OnStoreOpened(StoreGui gui)
        {
            if (gui == null || Player.m_localPlayer == null) return;

            CacheReflection();
            CacheLocalization();
            _currentStore = gui;

            // Recreate panel if destroyed (death/reload)
            if (_sellPanel == null)
            {
                InitSellPanel(gui);
            }

            if (_sellPanel != null)
                _sellPanel.SetActive(true);

            FillSellableList();
        }

        /// <summary>
        /// Called when the store GUI closes.
        /// </summary>
        internal static void OnStoreClosed()
        {
            if (_sellPanel != null)
                _sellPanel.SetActive(false);

            _currentStore = null;
        }

        /// <summary>
        /// Get the currently selected sell item index.
        /// </summary>
        internal static int GetSelectedSellIndex()
        {
            return _selectedSellIndex;
        }

        //=============================================================================
        // PANEL INITIALIZATION
        //=============================================================================

        /// <summary>
        /// Create the sell panel by cloning the vanilla buy panel.
        /// </summary>
        private static void InitSellPanel(StoreGui gui)
        {
            if (gui.m_rootPanel == null || gui.m_listElement == null) return;

            _itemSpacing = gui.m_itemSpacing;

            // Get base list size via reflection
            try
            {
                FieldInfo baseSizeField = typeof(StoreGui).GetField("m_itemlistBaseSize", BindingFlags.NonPublic | BindingFlags.Instance);
                _itemListBaseSize = baseSizeField != null ? (float)baseSizeField.GetValue(gui) : 300f;
            }
            catch { _itemListBaseSize = 300f; }

            //=========================================================================
            // Clone buy panel to create sell panel
            //=========================================================================
            
            _sellPanel = UnityEngine.Object.Instantiate(gui.m_rootPanel, gui.m_rootPanel.transform);
            _sellPanel.name = "StoreSell";
            _sellPanel.SetActive(true);
            _sellPanel.transform.localPosition = new Vector3(SellPanelOffset, 0f, 0f);

            //=========================================================================
            // Expand buy panel for additional header space
            //=========================================================================
            
            RectTransform rootRect = gui.m_rootPanel.GetComponent<RectTransform>();
            rootRect.sizeDelta += new Vector2(0f, PositionDelta);

            // Move buy list element template down
            RectTransform listElementRect = gui.m_listElement.GetComponent<RectTransform>();
            listElementRect.localPosition -= new Vector3(0f, PositionDelta, 0f);

            //=========================================================================
            // Remove duplicate elements from sell panel
            //=========================================================================
            
            DestroyChildSafe(_sellPanel.transform, "SellPanel");
            DestroyChildSafe(_sellPanel.transform, "border (1)");
            DestroyChildSafe(_sellPanel.transform, "bkg");

            //=========================================================================
            // Move UI elements down on buy panel
            //=========================================================================
            
            Transform buyItemList = gui.m_rootPanel.transform.Find("ItemList");
            if (buyItemList != null)
                buyItemList.localPosition -= new Vector3(0f, PositionDelta, 0f);

            Transform buyCoins = gui.m_rootPanel.transform.Find("coins");
            if (buyCoins != null)
            {
                // Hide the buy panel coin amount entirely, we only show coins on the sell panel
                buyCoins.gameObject.SetActive(false);
            }

            //=========================================================================
            // Move UI elements down on sell panel
            //=========================================================================
            
            Transform sellItemListTransform = _sellPanel.transform.Find("ItemList");
            if (sellItemListTransform != null)
                sellItemListTransform.localPosition -= new Vector3(0f, PositionDelta, 0f);

            Transform sellCoins = _sellPanel.transform.Find("coins");
            if (sellCoins != null)
            {
                sellCoins.localPosition -= new Vector3(0f, PositionDelta, 0f);
                
                // Get the coins text reference for updating player coins
                Transform coinsText = sellCoins.Find("coins");
                if (coinsText != null)
                    _playerCoinsText = coinsText.GetComponent<TMP_Text>();
            }

            //=========================================================================
            // Get sell list UI components
            //=========================================================================
            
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

            // Hide the template element
            _sellListElementPrefab.SetActive(false);

            // Clear any cloned items from sell list
            for (int i = _sellListRoot.childCount - 1; i >= 0; i--)
            {
                Transform child = _sellListRoot.GetChild(i);
                if (child.gameObject != _sellListElementPrefab)
                    UnityEngine.Object.Destroy(child.gameObject);
            }

            //=========================================================================
            // Set header texts
            //=========================================================================
            
            // Change BUY panel header from "Store" to "Buy"
            Transform buyTopic = gui.m_rootPanel.transform.Find("topic");
            if (buyTopic != null)
            {
                TMP_Text buyHeader = buyTopic.GetComponent<TMP_Text>();
                if (buyHeader != null)
                    buyHeader.text = "Buy";  // Direct text since $store_buy may not exist
            }

            // Change SELL panel header to "Sell"
            Transform sellTopic = _sellPanel.transform.Find("topic");
            if (sellTopic != null)
            {
                TMP_Text sellHeader = sellTopic.GetComponent<TMP_Text>();
                if (sellHeader != null)
                    sellHeader.text = "Sell";
            }

            //=========================================================================
            // Setup sell button
            //=========================================================================
            
            Transform sellButtonTransform = _sellPanel.transform.Find("BuyButton");
            if (sellButtonTransform != null)
            {
                // Change button label to "Sell"
                Transform textTransform = sellButtonTransform.Find("Text");
                if (textTransform != null)
                {
                    TMP_Text buttonLabel = textTransform.GetComponent<TMP_Text>();
                    if (buttonLabel != null)
                        buttonLabel.text = "Sell";
                }

                // Move button down
                sellButtonTransform.localPosition -= new Vector3(0f, PositionDelta, 0f);

                // Setup gamepad hint for X button
                UIGamePad gamepad = sellButtonTransform.GetComponent<UIGamePad>();
                if (gamepad != null)
                {
                    gamepad.m_zinputKey = "JoyButtonX";
                }

                // Setup click handler
                _sellButton = sellButtonTransform.GetComponent<Button>();
                if (_sellButton != null)
                {
                    _sellButton.onClick.RemoveAllListeners();
                    _sellButton.onClick.AddListener(OnSellButtonClicked);
                    _sellButton.interactable = false;
                }
            }

            //=========================================================================
            // Extend border to cover both panels
            //=========================================================================
            
            Transform buyBorder = gui.m_rootPanel.transform.Find("border (1)");
            if (buyBorder != null)
            {
                RectTransform borderRect = buyBorder.GetComponent<RectTransform>();
                if (borderRect != null)
                    borderRect.anchorMax = new Vector2(2f, 1f);
            }

            HaldorTradingOverhaul.Log.LogInfo("[UIManager] Sell panel initialized successfully");
        }

        /// <summary>
        /// Safely destroy a child object by name.
        /// </summary>
        private static void DestroyChildSafe(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child != null)
                UnityEngine.Object.Destroy(child.gameObject);
        }

        //=============================================================================
        // SELL LIST MANAGEMENT
        //=============================================================================

        /// <summary>
        /// Populate the sell list with items from player inventory that can be sold.
        /// </summary>
        internal static void FillSellableList()
        {
            ClearSellList();

            if (_sellListRoot == null || _sellListElementPrefab == null || _currentStore == null) return;

            Player player = Player.m_localPlayer;
            if (player == null) return;

            Inventory inv = ((Humanoid)player).GetInventory();
            if (inv == null) return;

            List<ItemDrop.ItemData> allItems = inv.GetAllItems();
            if (allItems == null || allItems.Count == 0) return;

            // Get coin item name to filter it out
            string coinName = _currentStore.m_coinPrefab?.m_itemData?.m_shared?.m_name;

            // Build lookup dictionary from config
            var sellConfigByPrefab = ConfigLoader.SellEntries
                .Where(e => !string.IsNullOrEmpty(e.prefab))
                .GroupBy(e => e.prefab, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            // Add sellable items from inventory
            foreach (ItemDrop.ItemData item in allItems)
            {
                if (item == null || item.m_shared == null) continue;

                // Skip coins
                if (!string.IsNullOrEmpty(coinName) && item.m_shared.m_name == coinName) continue;

                // Get prefab name
                string prefabName = item.m_dropPrefab != null ? item.m_dropPrefab.name : item.m_shared.m_name;
                if (string.IsNullOrEmpty(prefabName)) continue;

                // Check if item is in sell config
                if (!sellConfigByPrefab.TryGetValue(prefabName, out TradeEntry entry)) continue;

                // Calculate price
                int totalPrice = CalculateSellPrice(entry, item.m_stack);
                if (totalPrice <= 0) continue;

                AddSellRow(item, totalPrice);
            }

            // Set list content size
            float contentHeight = SellRows.Count * _itemSpacing;
            float listHeight = Mathf.Max(_itemListBaseSize, contentHeight);
            _sellListRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, listHeight);
        }

        /// <summary>
        /// Calculate sell price based on config entry and stack size.
        /// </summary>
        private static int CalculateSellPrice(TradeEntry entry, int stackSize)
        {
            int groupSize = Mathf.Max(1, entry.stack);
            float pricePerItem = (float)entry.price / groupSize;
            return Mathf.Max(1, Mathf.RoundToInt(pricePerItem * stackSize));
        }

        /// <summary>
        /// Add a sellable item row to the sell list.
        /// </summary>
        private static void AddSellRow(ItemDrop.ItemData item, int price)
        {
            if (_sellListElementPrefab == null || _sellListRoot == null || _currentStore == null) return;

            // Instantiate row from template
            GameObject element = UnityEngine.Object.Instantiate(_sellListElementPrefab, _sellListRoot);
            element.SetActive(true);

            RectTransform rowRect = element.transform as RectTransform;
            int index = SellRows.Count;

            // Position the row
            float listWidth = _currentStore.m_listRoot.rect.width;
            float rowWidth = rowRect.rect.width;
            float offset = (listWidth - rowWidth) / 2f;
            rowRect.anchoredPosition = new Vector2(offset, index * -_itemSpacing - offset);

            //=========================================================================
            // Setup row UI elements
            //=========================================================================
            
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

            // Disable tooltip if UITooltip component exists (accessed by name to avoid direct type reference)
            Component tooltip = element.GetComponent("UITooltip");
            if (tooltip != null)
                UnityEngine.Object.Destroy(tooltip);

            // Setup click handler
            Button button = element.GetComponent<Button>();
            if (button != null)
            {
                int capturedIndex = index;
                button.onClick.AddListener(() => OnSellItemClicked(capturedIndex));
            }

            // Add to tracking lists
            SellItemList.Add(element);
            SellRows.Add(new SellRow
            {
                Item = item,
                TotalPrice = price,
                Stack = item.m_stack,
                RowObject = element
            });
        }

        /// <summary>
        /// Clear all items from the sell list.
        /// </summary>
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

        //=============================================================================
        // SELECTION HANDLING
        //=============================================================================

        /// <summary>
        /// Handle click on a sell item row.
        /// </summary>
        private static void OnSellItemClicked(int index)
        {
            DeselectBuySide();
            SelectSellItem(index, false);
        }

        /// <summary>
        /// Select a sell item by index.
        /// </summary>
        internal static void SelectSellItem(int index, bool center)
        {
            // Deselect buy side when selecting sell side
            if (index >= 0)
                DeselectBuySide();

            // Validate index
            if (SellItemList.Count == 0)
                index = -1;
            else if (index >= 0)
                index = Mathf.Clamp(index, 0, SellItemList.Count - 1);

            // Always center on first item
            center = center || index == 0;

            _selectedSellIndex = index;

            // Update visual selection state
            for (int i = 0; i < SellItemList.Count; i++)
            {
                GameObject row = SellItemList[i];
                if (row == null) continue;

                Transform selected = row.transform.Find("selected");
                if (selected != null)
                    selected.gameObject.SetActive(i == index);
            }

            // Scroll to selected item
            if (center && index >= 0 && index < SellItemList.Count && _sellItemEnsureVisible != null)
            {
                RectTransform itemRect = SellItemList[index].transform as RectTransform;
                if (itemRect != null)
                    _sellItemEnsureVisible.CenterOnItem(itemRect);
            }

            // Update sell button state
            if (_sellButton != null)
                _sellButton.interactable = index >= 0;
        }

        /// <summary>
        /// Deselect all items on the sell side.
        /// </summary>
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

        /// <summary>
        /// Deselect all items on the buy side via reflection.
        /// </summary>
        internal static void DeselectBuySide()
        {
            if (_currentStore == null || _selectItemMethod == null) return;

            try
            {
                _selectItemMethod.Invoke(_currentStore, new object[] { -1, false });
            }
            catch { }
        }

        //=============================================================================
        // SELL OPERATION
        //=============================================================================

        /// <summary>
        /// Handle sell button click.
        /// </summary>
        private static void OnSellButtonClicked()
        {
            SellSelectedItem(_currentStore);
        }

        /// <summary>
        /// Execute the sell operation for the currently selected item.
        /// Called from both button click and controller X press.
        /// </summary>
        internal static void SellSelectedItem(StoreGui store)
        {
            // Validate state
            if (store == null)
            {
                HaldorTradingOverhaul.Log.LogWarning("[UIManager] SellSelectedItem: store is null");
                return;
            }

            // Ensure we have a valid selected index.
            if (_selectedSellIndex < 0 || _selectedSellIndex >= SellRows.Count)
            {
                // Try to recover by finding a visually selected row.
                for (int i = 0; i < SellItemList.Count; i++)
                {
                    GameObject rowGo = SellItemList[i];
                    if (rowGo == null) continue;

                    Transform selected = rowGo.transform.Find("selected");
                    if (selected != null && selected.gameObject.activeSelf)
                    {
                        _selectedSellIndex = i;
                        break;
                    }
                }

                // If still invalid but we have at least one row, default to first row
                if ((_selectedSellIndex < 0 || _selectedSellIndex >= SellRows.Count) && SellRows.Count > 0)
                {
                    _selectedSellIndex = 0;
                }

                if (_selectedSellIndex < 0 || _selectedSellIndex >= SellRows.Count)
                {
                    HaldorTradingOverhaul.Log.LogWarning($"[UIManager] SellSelectedItem: invalid index after recovery attempt ({_selectedSellIndex})");
                    return;
                }
            }

            Player player = Player.m_localPlayer;
            if (player == null) return;

            Inventory inv = ((Humanoid)player).GetInventory();
            if (inv == null) return;

            SellRow row = SellRows[_selectedSellIndex];
            if (row == null)
            {
                HaldorTradingOverhaul.Log.LogWarning("[UIManager] SellSelectedItem: row is null");
                return;
            }

            if (row.Item == null)
            {
                HaldorTradingOverhaul.Log.LogWarning("[UIManager] SellSelectedItem: row.Item is null");
                return;
            }

            ItemDrop coinPrefab = store.m_coinPrefab;
            if (coinPrefab == null)
            {
                HaldorTradingOverhaul.Log.LogWarning("[UIManager] SellSelectedItem: coinPrefab is null");
                return;
            }

            // Store info for message before removing item
            int previousIndex = _selectedSellIndex;
            string itemName = Localize(row.Item.m_shared.m_name);
            Sprite itemIcon = null;
            try { itemIcon = row.Item.GetIcon(); }
            catch { }

            HaldorTradingOverhaul.Log.LogInfo($"[UIManager] Selling {itemName} for {row.TotalPrice} coins");

            // Remove item from inventory
            bool removed = inv.RemoveItem(row.Item);
            if (!removed)
            {
                HaldorTradingOverhaul.Log.LogWarning("[UIManager] Failed to remove item from inventory");
                return;
            }

            // Add coins to inventory
            string coinPrefabName = coinPrefab.gameObject.name;
            inv.AddItem(
                coinPrefabName,
                row.TotalPrice,
                coinPrefab.m_itemData.m_quality,
                coinPrefab.m_itemData.m_variant,
                0L,
                "",
                false);

            // Play sell sound effect
            if (store.m_sellEffects != null)
                store.m_sellEffects.Create(store.transform.position, Quaternion.identity, null, 1f, -1);

            // Show message to player
            string soldText = Localize("$msg_sold");
            ((Character)player).Message(
                MessageHud.MessageType.TopLeft,
                soldText + " " + itemName,
                row.TotalPrice,
                itemIcon);

            // Refresh sell list
            FillSellableList();

            // Restore selection position
            if (SellRows.Count > 0)
                SelectSellItem(Mathf.Min(previousIndex, SellRows.Count - 1), false);
        }

        //=============================================================================
        // UTILITY
        //=============================================================================

        /// <summary>
        /// Update player coins display text.
        /// </summary>
        internal static void UpdateCoinsDisplay(StoreGui gui)
        {
            if (_playerCoinsText == null || gui == null || _getPlayerCoinsMethod == null) return;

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

            // Fallback: strip $ prefix and replace underscores
            string clean = token;
            if (clean.StartsWith("$"))
                clean = clean.Substring(1);

            return clean.Replace('_', ' ');
        }
    }
}
