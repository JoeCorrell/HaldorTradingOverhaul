using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HaldorTradingOverhaul
{
    [HarmonyPatch]
    public static class StoreGuiPatches
    {
        // Cached reflection
        private static MethodInfo _selectItemMethod;
        private static MethodInfo _getSelectedItemIndexMethod;
        private static MethodInfo _getPlayerCoinsMethod;
        private static FieldInfo _itemListField;
        private static FieldInfo _itemListBaseSizeField;
        private static FieldInfo _traderField;
        private static FieldInfo _selectedItemField;
        private static bool _reflectionCached;

        // Track custom buy items for purchasing
        private static readonly List<BuyItemData> _currentBuyItems = new List<BuyItemData>();
        private static int _selectedBuyIndex = -1;

        private static void CacheReflection()
        {
            if (_reflectionCached)
                return;

            _reflectionCached = true;

            try
            {
                Type t = typeof(StoreGui);
                BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;

                _selectItemMethod = t.GetMethod("SelectItem", flags, null, new[] { typeof(int), typeof(bool) }, null);
                _getSelectedItemIndexMethod = t.GetMethod("GetSelectedItemIndex", flags);
                _getPlayerCoinsMethod = t.GetMethod("GetPlayerCoins", flags);
                _itemListField = t.GetField("m_itemList", flags);
                _itemListBaseSizeField = t.GetField("m_itemlistBaseSize", flags);
                _traderField = t.GetField("m_trader", flags);
                _selectedItemField = t.GetField("m_selectedItem", flags);
            }
            catch (Exception ex)
            {
                HaldorTradingOverhaul.Log.LogWarning($"[StoreGuiPatches] Reflection failed: {ex.Message}");
            }
        }

        private static void CallSelectItem(StoreGui gui, int index, bool center)
        {
            if (_selectItemMethod != null)
            {
                try { _selectItemMethod.Invoke(gui, new object[] { index, center }); }
                catch { }
            }
        }

        private static int CallGetSelectedItemIndex(StoreGui gui)
        {
            if (_getSelectedItemIndexMethod != null)
            {
                try { return (int)_getSelectedItemIndexMethod.Invoke(gui, null); }
                catch { }
            }
            return -1;
        }

        private static int CallGetPlayerCoins(StoreGui gui)
        {
            if (_getPlayerCoinsMethod != null)
            {
                try { return (int)_getPlayerCoinsMethod.Invoke(gui, null); }
                catch { }
            }
            return 0;
        }

        private static List<GameObject> GetItemList(StoreGui gui)
        {
            if (_itemListField != null)
            {
                try { return (List<GameObject>)_itemListField.GetValue(gui); }
                catch { }
            }
            return null;
        }

        private static Trader GetTrader(StoreGui gui)
        {
            if (_traderField != null)
            {
                try { return (Trader)_traderField.GetValue(gui); }
                catch { }
            }
            return null;
        }

        /// <summary>
        /// Set m_selectedItem field to the given TradeItem
        /// </summary>
        private static void SetSelectedItem(StoreGui gui, Trader.TradeItem item)
        {
            if (_selectedItemField != null && gui != null)
            {
                try { _selectedItemField.SetValue(gui, item); }
                catch { }
            }
        }

        /// <summary>
        /// Update selection - sets both our tracking and vanilla's m_selectedItem
        /// </summary>
        private static void UpdateSelection(StoreGui gui, int index)
        {
            _selectedBuyIndex = index;
            
            if (index >= 0 && index < _currentBuyItems.Count)
            {
                BuyItemData item = _currentBuyItems[index];
                if (item.VanillaTradeItem != null)
                {
                    SetSelectedItem(gui, item.VanillaTradeItem);
                }
            }
            else
            {
                SetSelectedItem(gui, null);
            }
        }

        [HarmonyPatch(typeof(StoreGui), "Show")]
        [HarmonyPostfix]
        private static void StoreGui_Show_Postfix(StoreGui __instance)
        {
            CacheReflection();
            UIManager.OnStoreOpened(__instance);
        }

        [HarmonyPatch(typeof(StoreGui), "Hide")]
        [HarmonyPostfix]
        private static void StoreGui_Hide_Postfix()
        {
            UIManager.OnStoreClosed();
        }

        /// <summary>
        /// Replace FillList to add custom buy items from JSON config AND disable tooltips.
        /// </summary>
        [HarmonyPatch(typeof(StoreGui), "FillList")]
        [HarmonyPrefix]
        private static bool StoreGui_FillList_Prefix(StoreGui __instance)
        {
            try
            {
                CacheReflection();

                List<GameObject> itemList = GetItemList(__instance);
                if (itemList == null)
                {
                    HaldorTradingOverhaul.Log.LogWarning("[FillList] Could not get item list");
                    return true;
                }

                // Current selection
                int selectedIndex = CallGetSelectedItemIndex(__instance);

                // Clear existing items
                foreach (GameObject item in itemList)
                {
                    UnityEngine.Object.Destroy(item);
                }
                itemList.Clear();

                // Reset custom item tracking
                _currentBuyItems.Clear();
                _selectedBuyIndex = -1;

                // Get trader
                Trader trader = GetTrader(__instance);
                List<Trader.TradeItem> vanillaItems = new List<Trader.TradeItem>();
                if (trader != null)
                {
                    vanillaItems = trader.GetAvailableItems();
                }

                // Build combined list: vanilla items + custom buy items from JSON
                List<BuyItemData> allBuyItems = new List<BuyItemData>();

                // Vanilla items
                foreach (var tradeItem in vanillaItems)
                {
                    if (tradeItem.m_prefab == null)
                        continue;

                    allBuyItems.Add(new BuyItemData
                    {
                        Prefab = tradeItem.m_prefab,
                        ItemData = tradeItem.m_prefab.m_itemData,
                        Price = tradeItem.m_price,
                        Stack = tradeItem.m_stack,
                        IsCustom = false,
                        VanillaTradeItem = tradeItem
                    });
                }

                // Custom items from JSON
                foreach (var entry in ConfigLoader.BuyEntries)
                {
                    if (string.IsNullOrEmpty(entry.prefab))
                        continue;

                    // boss/global key lock
                    if (!string.IsNullOrEmpty(entry.requiredGlobalKey))
                    {
                        if (ZoneSystem.instance == null || !ZoneSystem.instance.GetGlobalKey(entry.requiredGlobalKey))
                            continue;
                    }

                    GameObject prefabObj = ObjectDB.instance?.GetItemPrefab(entry.prefab);
                    if (prefabObj == null)
                        continue;

                    ItemDrop itemDrop = prefabObj.GetComponent<ItemDrop>();
                    if (itemDrop == null || itemDrop.m_itemData == null || itemDrop.m_itemData.m_shared == null)
                        continue;

                    // Create a TradeItem for custom entries so vanilla CanAfford works
                    Trader.TradeItem customTradeItem = new Trader.TradeItem
                    {
                        m_prefab = itemDrop,
                        m_price = entry.price,
                        m_stack = entry.stack,
                        m_requiredGlobalKey = entry.requiredGlobalKey ?? ""
                    };

                    allBuyItems.Add(new BuyItemData
                    {
                        Prefab = itemDrop,
                        ItemData = itemDrop.m_itemData,
                        Price = entry.price,
                        Stack = entry.stack,
                        IsCustom = true,
                        VanillaTradeItem = customTradeItem
                    });
                }

                // Player coins (for greying out unaffordable)
                int playerCoins = CallGetPlayerCoins(__instance);

                // Base list size
                float itemListBaseSize = 300f;
                if (_itemListBaseSizeField != null)
                {
                    try { itemListBaseSize = (float)_itemListBaseSizeField.GetValue(__instance); }
                    catch { }
                }

                float contentHeight = allBuyItems.Count * __instance.m_itemSpacing;
                float listHeight = Mathf.Max(itemListBaseSize, contentHeight);
                __instance.m_listRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, listHeight);

                int rowIndex = 0;
                for (int i = 0; i < allBuyItems.Count; i++)
                {
                    BuyItemData buyItem = allBuyItems[i];
                    ItemDrop.ItemData itemData = buyItem.ItemData;

                    if (itemData == null || itemData.m_shared == null)
                        continue;

                    GameObject element = null;
                    try
                    {
                        element = UnityEngine.Object.Instantiate(__instance.m_listElement, __instance.m_listRoot);
                        element.SetActive(true);

                        RectTransform rowRect = element.transform as RectTransform;
                        float listWidth = __instance.m_listRoot.rect.width;
                        float rowWidth = rowRect.rect.width;
                        float offset = (listWidth - rowWidth) / 2f;
                        rowRect.anchoredPosition = new Vector2(offset, rowIndex * -__instance.m_itemSpacing - offset);

                        bool canAfford = buyItem.Price <= playerCoins;

                        // Icon
                        Transform iconTransform = element.transform.Find("icon");
                        if (iconTransform != null)
                        {
                            Image icon = iconTransform.GetComponent<Image>();
                            if (icon != null)
                            {
                                try
                                {
                                    icon.sprite = itemData.GetIcon();
                                    icon.color = canAfford ? Color.white : new Color(1f, 0f, 1f, 0f);
                                }
                                catch
                                {
                                    icon.color = canAfford ? Color.white : Color.grey;
                                }
                            }
                        }

                        // Name
                        Transform nameTransform = element.transform.Find("name");
                        if (nameTransform != null)
                        {
                            TMP_Text nameText = nameTransform.GetComponent<TMP_Text>();
                            if (nameText != null)
                            {
                                string text = UIManager.Localize(itemData.m_shared.m_name);
                                if (buyItem.Stack > 1)
                                    text += " x" + buyItem.Stack;
                                nameText.text = text;
                                nameText.color = canAfford ? Color.white : Color.grey;
                            }
                        }

                        // Price
                        Transform priceTransform = element.transform.Find("coin_bkg/price");
                        if (priceTransform != null)
                        {
                            TMP_Text priceText = priceTransform.GetComponent<TMP_Text>();
                            if (priceText != null)
                            {
                                priceText.text = buyItem.Price.ToString();
                                priceText.color = canAfford ? Color.white : Color.grey;
                            }
                        }

                        // Disable tooltip
                        UIManager.DisableTooltip(element);

                        // Click handler for buy selection
                        Button button = element.GetComponent<Button>();
                        if (button != null)
                        {
                            int capturedIndex = rowIndex;
                            StoreGui capturedStore = __instance;
                            button.onClick.AddListener(() => OnBuyItemClicked(capturedStore, capturedIndex));
                        }

                        itemList.Add(element);
                        _currentBuyItems.Add(buyItem);
                        rowIndex++;
                    }
                    catch (Exception ex)
                    {
                        HaldorTradingOverhaul.Log.LogWarning($"[FillList] Error creating item {buyItem.ItemData?.m_shared?.m_name}: {ex.Message}");
                        if (element != null)
                            UnityEngine.Object.Destroy(element);
                    }
                }

                // Populate sell list
                if (UIManager.IsOpen())
                {
                    UIManager.FillSellableList();
                }

                int vanillaCount = 0;
                int customCount = 0;
                foreach (var item in _currentBuyItems)
                {
                    if (item.IsCustom) customCount++; else vanillaCount++;
                }
                HaldorTradingOverhaul.Log.LogInfo($"[FillList] Complete: {vanillaCount} vanilla + {customCount} custom = {_currentBuyItems.Count} total items");

                // Restore selection and SET m_selectedItem
                if (itemList.Count > 0)
                {
                    int newIndex = Mathf.Clamp(selectedIndex, 0, itemList.Count - 1);
                    CallSelectItem(__instance, newIndex, false);
                    UpdateSelection(__instance, newIndex);
                }

                return false; // Skip original
            }
            catch (Exception ex)
            {
                HaldorTradingOverhaul.Log.LogError($"[FillList] Fatal error: {ex}");
                return true; // Fallback to vanilla
            }
        }

        /// <summary>
        /// Fix GetSelectedItemIndex to scan for active "selected" child.
        /// </summary>
        [HarmonyPatch(typeof(StoreGui), "GetSelectedItemIndex")]
        [HarmonyPrefix]
        private static bool StoreGui_GetSelectedItemIndex_Prefix(StoreGui __instance, ref int __result)
        {
            if (!UIManager.IsOpen())
                return true;

            List<GameObject> itemList = GetItemList(__instance);
            if (itemList == null)
                return true;

            __result = -1;

            for (int i = 0; i < itemList.Count; i++)
            {
                if (itemList[i] == null)
                    continue;
                Transform selected = itemList[i].transform.Find("selected");
                if (selected != null && selected.gameObject.activeSelf)
                {
                    __result = i;
                    break;
                }
            }
            return false;
        }

        /// <summary>
        /// Clamp SelectItem index and deselect sell side.
        /// </summary>
        [HarmonyPatch(typeof(StoreGui), "SelectItem")]
        [HarmonyPrefix]
        private static void StoreGui_SelectItem_Prefix(StoreGui __instance, ref int index, ref bool center)
        {
            if (!UIManager.IsOpen())
                return;

            List<GameObject> itemList = GetItemList(__instance);
            if (itemList == null)
                return;

            if (index >= 0)
            {
                if (itemList.Count == 0)
                    index = -1;
                else
                    index = Mathf.Clamp(index, 0, itemList.Count - 1);

                UIManager.DeselectSellSide();
            }

            center = center || index == 0;
        }

        /// <summary>
        /// Track selection changes and set m_selectedItem for all items.
        /// This is critical for controller support and buy button enabling.
        /// </summary>
        [HarmonyPatch(typeof(StoreGui), "SelectItem")]
        [HarmonyPostfix]
        private static void StoreGui_SelectItem_Postfix(StoreGui __instance, int index)
        {
            // Always update our selection tracking and m_selectedItem
            UpdateSelection(__instance, index);

            if (UIManager.IsOpen())
            {
                UIManager.DeselectSellSide();
            }
        }

        /// <summary>
        /// Handle gamepad input for both lists.
        /// </summary>
        [HarmonyPatch(typeof(StoreGui), "UpdateRecipeGamepadInput")]
        [HarmonyPrefix]
        private static bool StoreGui_UpdateRecipeGamepadInput_Prefix(StoreGui __instance)
        {
            if (!UIManager.IsOpen())
                return true;

            List<GameObject> buyList = GetItemList(__instance);
            if (buyList == null)
                return true;

            int sellIndex = UIManager.GetSelectedSellIndex();
            int buyIndex = _selectedBuyIndex;
            if (buyIndex < 0)
                buyIndex = CallGetSelectedItemIndex(__instance);
            
            int buyCount = buyList.Count;
            int sellCount = UIManager.SellItemList.Count;

            // D-Pad Down
            if (ZInput.GetButtonDown("JoyDPadDown"))
            {
                if (sellIndex != -1)
                {
                    UIManager.SelectSellItem(Mathf.Min(sellCount - 1, sellIndex + 1), true);
                }
                else if (buyIndex != -1 || buyCount > 0)
                {
                    int newIndex = Mathf.Min(buyCount - 1, Mathf.Max(0, buyIndex) + 1);
                    CallSelectItem(__instance, newIndex, true);
                }
                return false;
            }

            // D-Pad Up
            if (ZInput.GetButtonDown("JoyDPadUp"))
            {
                if (sellIndex != -1)
                {
                    UIManager.SelectSellItem(Mathf.Max(0, sellIndex - 1), true);
                }
                else if (buyIndex != -1 || buyCount > 0)
                {
                    int newIndex = Mathf.Max(0, buyIndex - 1);
                    CallSelectItem(__instance, newIndex, true);
                }
                return false;
            }

            // Left Stick - Buy list
            if (buyCount > 0)
            {
                if (ZInput.GetButtonDown("JoyLStickDown"))
                {
                    int newIndex = Mathf.Min(buyCount - 1, Mathf.Max(0, buyIndex) + 1);
                    CallSelectItem(__instance, newIndex, true);
                    return false;
                }
                if (ZInput.GetButtonDown("JoyLStickUp"))
                {
                    int newIndex = Mathf.Max(0, buyIndex - 1);
                    CallSelectItem(__instance, newIndex, true);
                    return false;
                }
            }

            // D-Pad/Right Stick Left - Switch to buy list
            if (buyCount > 0 && (ZInput.GetButtonDown("JoyDPadLeft") || ZInput.GetButtonDown("JoyRStickLeft")))
            {
                int newIndex = Mathf.Clamp(Mathf.Max(buyIndex, 0), 0, buyCount - 1);
                CallSelectItem(__instance, newIndex, true);
                return false;
            }

            // D-Pad/Right Stick Right - Switch to sell list
            if (sellCount > 0 && (ZInput.GetButtonDown("JoyDPadRight") || ZInput.GetButtonDown("JoyRStickRight")))
            {
                UIManager.SelectSellItem(Mathf.Min(sellCount - 1, Mathf.Max(sellIndex, 0)), true);
                return false;
            }

            // Right Stick - Sell list
            if (sellCount > 0)
            {
                if (ZInput.GetButtonDown("JoyRStickDown"))
                {
                    UIManager.SelectSellItem(Mathf.Min(sellCount - 1, sellIndex + 1), true);
                    return false;
                }
                if (ZInput.GetButtonDown("JoyRStickUp"))
                {
                    UIManager.SelectSellItem(Mathf.Max(0, sellIndex - 1), true);
                    return false;
                }
            }

            return false;
        }

        /// <summary>
        /// Intercept SellItem - only sell from our sell list.
        /// </summary>
        [HarmonyPatch(typeof(StoreGui), "SellItem")]
        [HarmonyPrefix]
        private static bool StoreGui_SellItem_Prefix()
        {
            if (!UIManager.IsOpen())
                return true;

            if (UIManager.GetSelectedSellIndex() >= 0)
            {
                UIManager.SellSelectedItem();
            }

            return false;
        }

        /// <summary>
        /// When buy item is clicked, deselect sell side.
        /// </summary>
        [HarmonyPatch(typeof(StoreGui), "OnSelectedItem")]
        [HarmonyPostfix]
        private static void StoreGui_OnSelectedItem_Postfix()
        {
            if (UIManager.IsOpen())
            {
                UIManager.DeselectSellSide();
            }
        }

        /// <summary>
        /// Handle buy item click - track our selection and call vanilla visual selection.
        /// </summary>
        private static void OnBuyItemClicked(StoreGui store, int index)
        {
            // Update vanilla visual selection
            List<GameObject> itemList = GetItemList(store);
            if (itemList != null && index >= 0 && index < itemList.Count)
            {
                CallSelectItem(store, index, false);
            }
            
            // Update our tracking (SelectItem postfix will also do this, but be explicit)
            UpdateSelection(store, index);

            UIManager.DeselectSellSide();
        }

        /// <summary>
        /// Our own buy logic – handles coins and inventory directly for both vanilla and custom items.
        /// </summary>
        [HarmonyPatch(typeof(StoreGui), "BuySelectedItem")]
        [HarmonyPrefix]
        private static bool StoreGui_BuySelectedItem_Prefix(StoreGui __instance)
        {
            // If our UI is not active, let vanilla handle it
            if (!UIManager.IsOpen())
                return true;

            if (_currentBuyItems == null || _currentBuyItems.Count == 0)
                return false;

            int index = _selectedBuyIndex;
            if (index < 0)
                index = CallGetSelectedItemIndex(__instance);

            if (index < 0 || index >= _currentBuyItems.Count)
                return false;

            BuyItemData buyItem = _currentBuyItems[index];

            Player player = Player.m_localPlayer;
            if (player == null)
                return false;

            Inventory inv = ((Humanoid)player).GetInventory();
            if (inv == null)
                return false;

            ItemDrop coinPrefab = __instance.m_coinPrefab;
            if (coinPrefab == null || coinPrefab.m_itemData == null || coinPrefab.m_itemData.m_shared == null)
                return false;

            string coinName = coinPrefab.m_itemData.m_shared.m_name;
            int playerCoins = inv.CountItems(coinName, -1, true);
            if (playerCoins < buyItem.Price)
            {
                ((Character)player).Message(MessageHud.MessageType.Center, UIManager.Localize("$msg_notenoughgold"), 0, null);
                return false;
            }

            // Try to add item first so we don't take coins if inventory is full
            string prefabName = buyItem.Prefab.gameObject.name;
            ItemDrop.ItemData newItem = inv.AddItem(
                prefabName,
                buyItem.Stack,
                buyItem.ItemData.m_quality,
                buyItem.ItemData.m_variant,
                0L,
                "",
                false);

            if (newItem == null)
            {
                ((Character)player).Message(MessageHud.MessageType.Center, UIManager.Localize("$msg_noroom"), 0, null);
                return false;
            }

            // Now remove coins
            inv.RemoveItem(coinName, buyItem.Price, -1, true);

            if (__instance.m_buyEffects != null)
            {
                __instance.m_buyEffects.Create(__instance.transform.position, Quaternion.identity, null, 1f, -1);
            }

            // Show purchased message
            string itemName = UIManager.Localize(buyItem.ItemData.m_shared.m_name);
            string stackText = buyItem.Stack > 1 ? " x" + buyItem.Stack : "";
            ((Character)player).Message(
                MessageHud.MessageType.TopLeft,
                "$msg_added " + itemName + stackText,
                buyItem.Stack,
                buyItem.ItemData.GetIcon());

            // Refresh sell list
            UIManager.FillSellableList();

            Gogan.LogEvent("Game", "BoughtItem", prefabName, 0L);

            return false; // Skip vanilla BuySelectedItem
        }

        private class BuyItemData
        {
            public ItemDrop Prefab;
            public ItemDrop.ItemData ItemData;
            public int Price;
            public int Stack;
            public bool IsCustom;
            public Trader.TradeItem VanillaTradeItem;
        }
    }
}
