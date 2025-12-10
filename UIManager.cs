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
        // Sell panel UI
        private static bool _initialized;
        private static GameObject _sellPanel;
        private static RectTransform _sellListRoot;
        private static GameObject _sellListElementPrefab;
        private static Button _sellButton;
        private static ScrollRectEnsureVisible _itemEnsureVisible;
        private static Transform _centeredCoins;

        // List sizing
        private static float _itemSpacing;
        private static float _itemListBaseSize;

        // State
        internal static readonly List<GameObject> SellItemList = new List<GameObject>();
        internal static readonly List<SellRow> SellRows = new List<SellRow>();
        internal static int SelectedSellIndex = -1;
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
        private static bool IsPanelValid()
        {
            // Check if panel was destroyed (Unity null check)
            if (_sellPanel == null)
            {
                ResetState();
                return false;
            }
            return true;
        }

        /// <summary>
        /// Reset all state when panel is destroyed
        /// </summary>
        private static void ResetState()
        {
            _initialized = false;
            _sellPanel = null;
            _sellListRoot = null;
            _sellListElementPrefab = null;
            _sellButton = null;
            _itemEnsureVisible = null;
            _centeredCoins = null;
            SellItemList.Clear();
            SellRows.Clear();
            SelectedSellIndex = -1;
        }

        internal static void OnStoreOpened(StoreGui gui)
        {
            if (gui == null || Player.m_localPlayer == null)
                return;

            CacheReflection();
            _currentStore = gui;

            // Check if panel was destroyed (death/reload) and needs recreation
            if (!IsPanelValid())
            {
                _initialized = false;
            }

            if (!_initialized)
                TryInitSellPanel(gui);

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

        private static void TryInitSellPanel(StoreGui gui)
        {
            if (_initialized || gui.m_rootPanel == null || gui.m_listElement == null)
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
            _sellPanel.transform.localPosition = new Vector3(250f, 0f, 0f);

            // Remove cloned junk from sell panel
            DestroyChild(_sellPanel.transform, "border (1)");
            DestroyChild(_sellPanel.transform, "bkg");
            DestroyChild(_sellPanel.transform, "SellPanel");

            // REMOVE coins display from sell panel (we only want one centered coin display)
            Transform sellCoinsObj = _sellPanel.transform.Find("coins");
            if (sellCoinsObj != null)
                UnityEngine.Object.Destroy(sellCoinsObj.gameObject);

            // Adjust buy panel
            RectTransform rootRect = gui.m_rootPanel.GetComponent<RectTransform>();
            rootRect.sizeDelta += new Vector2(0f, 35f);

            RectTransform listElementRect = gui.m_listElement.GetComponent<RectTransform>();
            listElementRect.localPosition -= new Vector3(0f, 35f, 0f);

            Transform buyItemList = gui.m_rootPanel.transform.Find("ItemList");
            if (buyItemList != null)
                buyItemList.localPosition -= new Vector3(0f, 35f, 0f);

            // Move buy button down
            Transform buyButtonTransform = gui.m_rootPanel.transform.Find("BuyButton");
            if (buyButtonTransform != null)
                buyButtonTransform.localPosition -= new Vector3(0f, 35f, 0f);

            // CENTER the coins display between both panels
            // Reparent to the root panel's parent so it's independent of panel positioning
            Transform buyCoins = gui.m_rootPanel.transform.Find("coins");
            if (buyCoins != null)
            {
                _centeredCoins = buyCoins;
                // Keep same parent but reposition to center between buy (0) and sell (250) panels
                // Center X = 125 (half of 250 offset)
                // Keep original Y position (don't move down with the 35f adjustment)
                Vector3 originalPos = buyCoins.localPosition;
                buyCoins.localPosition = new Vector3(125f, originalPos.y, originalPos.z);
            }

            // Adjust sell panel item list
            Transform sellItemList = _sellPanel.transform.Find("ItemList");
            if (sellItemList != null)
                sellItemList.localPosition -= new Vector3(0f, 35f, 0f);

            // Get list root for sell panel
            Transform itemsRoot = _sellPanel.transform.Find("ItemList/Items");
            if (itemsRoot == null)
                return;

            Transform listRootTransform = itemsRoot.Find("ListRoot");
            Transform listElementTransform = itemsRoot.Find("ItemElement");

            if (listRootTransform == null || listElementTransform == null)
                return;

            _sellListRoot = listRootTransform.GetComponent<RectTransform>();
            _sellListElementPrefab = listElementTransform.gameObject;
            _itemEnsureVisible = itemsRoot.GetComponent<ScrollRectEnsureVisible>();

            _sellListElementPrefab.SetActive(false);
            ClearClonedChildren(listElementTransform);

            // Header - change to "Sell"
            Transform topic = _sellPanel.transform.Find("topic");
            if (topic != null)
            {
                TMP_Text header = topic.GetComponent<TMP_Text>();
                if (header != null)
                    header.text = Localize("$store_sell");
            }

            // Sell button setup
            Transform sellButtonTransform = _sellPanel.transform.Find("BuyButton");
            if (sellButtonTransform != null)
            {
                TMP_Text buttonLabel = sellButtonTransform.Find("Text")?.GetComponent<TMP_Text>();
                if (buttonLabel != null)
                    buttonLabel.text = Localize("$store_sell");

                sellButtonTransform.localPosition -= new Vector3(0f, 35f, 0f);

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

            _initialized = true;
            HaldorTradingOverhaul.Log.LogInfo("[UIManager] Sell panel initialized");
        }

        private static void DestroyChild(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child != null)
                UnityEngine.Object.Destroy(child.gameObject);
        }

        private static void ClearClonedChildren(Transform templateElement)
        {
            if (_sellListRoot == null)
                return;

            for (int i = _sellListRoot.childCount - 1; i >= 0; i--)
            {
                Transform child = _sellListRoot.GetChild(i);
                if (child != templateElement)
                    UnityEngine.Object.Destroy(child.gameObject);
            }
        }

        internal static void FillSellableList()
        {
            ClearSellList();

            if (!IsPanelValid())
                return;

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

            float contentHeight = SellRows.Count * _itemSpacing;
            float listHeight = Mathf.Max(_itemListBaseSize, contentHeight);
            _sellListRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, listHeight);

            if (SelectedSellIndex < 0 && SellRows.Count > 0)
                SelectSellItem(0, false);
            else if (SelectedSellIndex >= SellRows.Count)
                SelectSellItem(SellRows.Count - 1, false);
        }

        private static int CalculateSellPrice(TradeEntry entry, int stackSize)
        {
            int groupSize = Mathf.Max(1, entry.stack);
            float pricePerItem = (float)entry.price / groupSize;
            return Mathf.Max(1, Mathf.RoundToInt(pricePerItem * stackSize));
        }

        private static void AddSellRow(ItemDrop.ItemData item, int price)
        {
            if (_sellListElementPrefab == null || _sellListRoot == null)
                return;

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
                    icon.sprite = item.GetIcon();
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
            SelectedSellIndex = -1;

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

            SelectedSellIndex = index;

            for (int i = 0; i < SellItemList.Count; i++)
            {
                GameObject row = SellItemList[i];
                if (row == null)
                    continue;

                Transform selected = row.transform.Find("selected");
                if (selected != null)
                    selected.gameObject.SetActive(i == index);
            }

            if ((center || index == 0) && index >= 0 && index < SellItemList.Count && _itemEnsureVisible != null)
            {
                RectTransform itemRect = SellItemList[index].transform as RectTransform;
                if (itemRect != null)
                    _itemEnsureVisible.CenterOnItem(itemRect);
            }

            if (_sellButton != null)
                _sellButton.interactable = index >= 0;
        }

        internal static void DeselectSellSide()
        {
            SelectedSellIndex = -1;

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

        private static void DeselectBuySide()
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

            if (SelectedSellIndex < 0 || SelectedSellIndex >= SellRows.Count)
                return;

            Player player = Player.m_localPlayer;
            if (player == null)
                return;

            Inventory inv = ((Humanoid)player).GetInventory();
            if (inv == null)
                return;

            SellRow row = SellRows[SelectedSellIndex];
            if (row.Item == null)
                return;

            ItemDrop coinPrefab = _currentStore.m_coinPrefab;
            if (coinPrefab == null)
                return;

            int previousIndex = SelectedSellIndex;

            inv.RemoveItem(row.Item);

            string coinPrefabName = coinPrefab.gameObject.name;
            inv.AddItem(
                coinPrefabName,
                row.TotalPrice,
                coinPrefab.m_itemData.m_quality,
                coinPrefab.m_itemData.m_variant,
                0L,
                "",
                false);

            if (_currentStore.m_sellEffects != null)
                _currentStore.m_sellEffects.Create(_currentStore.transform.position, Quaternion.identity, null, 1f, -1);

            ((Character)player).Message(
                MessageHud.MessageType.TopLeft,
                "$msg_sold " + Localize(row.Item.m_shared.m_name),
                row.TotalPrice,
                row.Item.GetIcon());

            FillSellableList();

            if (SellRows.Count > 0)
                SelectSellItem(Mathf.Min(previousIndex, SellRows.Count - 1), false);
        }

        internal static bool IsOpen()
        {
            return IsPanelValid() && _sellPanel.activeInHierarchy;
        }

        internal static int GetSelectedSellIndex()
        {
            for (int i = 0; i < SellItemList.Count; i++)
            {
                if (SellItemList[i] == null)
                    continue;
                Transform selected = SellItemList[i].transform.Find("selected");
                if (selected != null && selected.gameObject.activeSelf)
                    return i;
            }
            return -1;
        }

        internal static StoreGui GetCurrentStore()
        {
            return _currentStore;
        }

        // Cached localization reflection
        private static MethodInfo _localizeMethod;
        private static object _localizationInstance;
        private static bool _localizationCached;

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
                        // Try property first
                        PropertyInfo instanceProp = locType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static);
                        if (instanceProp != null)
                            _localizationInstance = instanceProp.GetValue(null);
                        else
                        {
                            // Try field
                            FieldInfo instanceField = locType.GetField("instance", BindingFlags.Public | BindingFlags.Static);
                            if (instanceField != null)
                                _localizationInstance = instanceField.GetValue(null);
                        }

                        if (_localizationInstance != null)
                            _localizeMethod = locType.GetMethod("Localize", new[] { typeof(string) });
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                HaldorTradingOverhaul.Log.LogWarning($"[UIManager] Localization reflection failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Localize a token using the game's Localization system.
        /// </summary>
        internal static string Localize(string token)
        {
            if (string.IsNullOrEmpty(token))
                return token;

            CacheLocalization();

            // Use reflected Localization.instance.Localize()
            if (_localizeMethod != null && _localizationInstance != null)
            {
                try
                {
                    object result = _localizeMethod.Invoke(_localizationInstance, new object[] { token });
                    string localized = result as string;
                    if (!string.IsNullOrEmpty(localized))
                        return localized;
                }
                catch { }
            }

            // Fallback: strip $ and prefixes
            string clean = token;
            if (clean.StartsWith("$"))
                clean = clean.Substring(1);

            string[] prefixes = { "item_", "piece_", "msg_", "store_" };
            foreach (string prefix in prefixes)
            {
                if (clean.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    clean = clean.Substring(prefix.Length);
                    break;
                }
            }

            return clean.Replace('_', ' ');
        }
    }
}
