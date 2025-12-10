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
        // Constants
        private const float PositionDelta = 35f;
        private const float SellPanelOffset = 250f;

        // Sell panel UI references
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
        private static bool _reflectionCached;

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
                _selectItemMethod = typeof(StoreGui).GetMethod(
                    "SelectItem",
                    BindingFlags.NonPublic | BindingFlags.Instance,
                    null,
                    new[] { typeof(int), typeof(bool) },
                    null);
            }
            catch (Exception ex)
            {
                HaldorTradingOverhaul.Log.LogWarning($"[UIManager] Reflection failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Check if the sell panel still exists (wasn't destroyed by death/reload)
        /// </summary>
        internal static bool IsOpen()
        {
            return _sellPanel != null && _sellPanel.activeInHierarchy;
        }

        internal static void OnStoreOpened(StoreGui gui)
        {
            if (gui == null || Player.m_localPlayer == null)
                return;

            CacheReflection();
            _currentStore = gui;

            // Check if panel was destroyed (death/reload) and needs recreation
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
                FieldInfo baseSizeField = typeof(StoreGui).GetField(
                    "m_itemlistBaseSize",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                if (baseSizeField != null)
                    _itemListBaseSize = (float)baseSizeField.GetValue(gui);
                else
                    _itemListBaseSize = 300f;
            }
            catch
            {
                _itemListBaseSize = 300f;
            }

            // Clone panel for sell side
            _sellPanel = UnityEngine.Object.Instantiate(gui.m_rootPanel, gui.m_rootPanel.transform);
            _sellPanel.name = "StoreSell";
            _sellPanel.SetActive(true);
            _sellPanel.transform.localPosition = new Vector3(SellPanelOffset, 0f, 0f);

            // Adjust buy panel root
            RectTransform rootRect = gui.m_rootPanel.GetComponent<RectTransform>();
            rootRect.sizeDelta += new Vector2(0f, PositionDelta);

            // Move buy list element template down
            RectTransform listElementRect = gui.m_listElement.GetComponent<RectTransform>();
            listElementRect.localPosition -= new Vector3(0f, PositionDelta, 0f);

            // Remove cloned junk from sell panel
            DestroyChildSafe(_sellPanel.transform, "SellPanel");
            DestroyChildSafe(_sellPanel.transform, "border (1)");
            DestroyChildSafe(_sellPanel.transform, "bkg");

            // Move buy panel ItemList down
            Transform buyItemList = gui.m_rootPanel.transform.Find("ItemList");
            if (buyItemList != null)
                buyItemList.localPosition -= new Vector3(0f, PositionDelta, 0f);

            // Move buy button down
            Transform buyButton = gui.m_rootPanel.transform.Find("BuyButton");
            if (buyButton != null)
                buyButton.localPosition -= new Vector3(0f, PositionDelta, 0f);

            // Move sell panel ItemList down
            Transform sellItemList = _sellPanel.transform.Find("ItemList");
            if (sellItemList != null)
                sellItemList.localPosition -= new Vector3(0f, PositionDelta, 0f);

            // Move sell panel coins down (we'll use this as the centered coin display)
            Transform sellCoins = _sellPanel.transform.Find("coins");
            if (sellCoins != null)
            {
                sellCoins.localPosition -= new Vector3(0f, PositionDelta, 0f);
                // Get player coins text reference
                Transform coinsText = sellCoins.Find("coins");
                if (coinsText != null)
                    _playerCoinsText = coinsText.GetComponent<TMP_Text>();
            }

            // Hide buy panel coins (we use sell panel coins as centered display)
            Transform buyCoins = gui.m_rootPanel.transform.Find("coins");
            if (buyCoins != null)
            {
                buyCoins.gameObject.SetActive(false);
            }

            // Center the sell panel's coins between buy and sell panels
            if (sellCoins != null)
            {
                // Move left by half the panel offset to center between panels
                // Sell panel is at X=250, so to center, move coins left by 125
                Vector3 pos = sellCoins.localPosition;
                sellCoins.localPosition = new Vector3(pos.x - SellPanelOffset / 2f, pos.y, pos.z);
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
                if (child != listElementTransform)
                    UnityEngine.Object.Destroy(child.gameObject);
            }

            // Change sell panel header to "Sell"
            Transform topic = _sellPanel.transform.Find("topic");
            if (topic != null)
            {
                TMP_Text header = topic.GetComponent<TMP_Text>();
                if (header != null)
                    header.text = Localize("$store_sell");
            }

            // Setup sell button
            Transform sellButtonTransform = _sellPanel.transform.Find("BuyButton");
            if (sellButtonTransform != null)
            {
                // Change label to "Sell"
                Transform textTransform = sellButtonTransform.Find("Text");
                if (textTransform != null)
                {
                    TMP_Text buttonLabel = textTransform.GetComponent<TMP_Text>();
                    if (buttonLabel != null)
                        buttonLabel.text = Localize("$store_sell");
                }

                // Move button down
                sellButtonTransform.localPosition -= new Vector3(0f, PositionDelta, 0f);

                // Setup gamepad hint
                UIGamePad gamepad = sellButtonTransform.GetComponent<UIGamePad>();
                if (gamepad != null)
                {
                    gamepad.m_zinputKey = "JoyButtonX";
                    if (gamepad.m_hint != null)
                    {
                        UnityEngine.Object.Destroy(gamepad.m_hint);
                        gamepad.m_hint = null;
                    }
                }

                // Setup button click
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

            // Set list size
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

            // Position row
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
            DisableTooltip(element);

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

        internal static void DisableTooltip(GameObject element)
        {
            if (element == null)
                return;

            Component tooltip = element.GetComponent("UITooltip");
            if (tooltip != null)
                UnityEngine.Object.Destroy(tooltip);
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
            else
                index = Mathf.Clamp(index, -1, SellItemList.Count - 1);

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
            if ((center || index == 0) && index >= 0 && index < SellItemList.Count && _sellItemEnsureVisible != null)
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
            SellSelectedItem();
        }

        internal static void SellSelectedItem()
        {
            if (_currentStore == null)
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

            ItemDrop coinPrefab = _currentStore.m_coinPrefab;
            if (coinPrefab == null)
                return;

            int previousIndex = _selectedSellIndex;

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
            if (_currentStore.m_sellEffects != null)
                _currentStore.m_sellEffects.Create(_currentStore.transform.position, Quaternion.identity, null, 1f, -1);

            // Show message
            ((Character)player).Message(
                MessageHud.MessageType.TopLeft,
                "$msg_sold " + row.Item.m_shared.m_name,
                row.TotalPrice,
                row.Item.GetIcon());

            // Refresh list
            FillSellableList();

            // Restore selection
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
        /// Update player coins display (called from StoreGui.Update postfix)
        /// </summary>
        internal static void UpdateCoinsDisplay(StoreGui gui)
        {
            if (_playerCoinsText != null && gui != null)
            {
                try
                {
                    // Use vanilla's GetPlayerCoins method via reflection
                    MethodInfo getCoins = typeof(StoreGui).GetMethod("GetPlayerCoins", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (getCoins != null)
                    {
                        int coins = (int)getCoins.Invoke(gui, null);
                        _playerCoinsText.text = coins.ToString();
                    }
                }
                catch { }
            }
        }

        /// <summary>
        /// Localize a string token
        /// </summary>
        internal static string Localize(string token)
        {
            if (string.IsNullOrEmpty(token))
                return token;

            try
            {
                // Find and use Localization.instance.Localize via reflection
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type locType = asm.GetType("Localization");
                    if (locType != null)
                    {
                        PropertyInfo instanceProp = locType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static);
                        object locInstance = instanceProp?.GetValue(null);
                        if (locInstance == null)
                        {
                            FieldInfo instanceField = locType.GetField("instance", BindingFlags.Public | BindingFlags.Static);
                            locInstance = instanceField?.GetValue(null);
                        }

                        if (locInstance != null)
                        {
                            MethodInfo localizeMethod = locType.GetMethod("Localize", new[] { typeof(string) });
                            if (localizeMethod != null)
                            {
                                string result = localizeMethod.Invoke(locInstance, new object[] { token }) as string;
                                if (!string.IsNullOrEmpty(result))
                                    return result;
                            }
                        }
                        break;
                    }
                }
            }
            catch { }

            // Fallback
            string clean = token;
            if (clean.StartsWith("$"))
                clean = clean.Substring(1);

            return clean.Replace('_', ' ');
        }
    }
}
