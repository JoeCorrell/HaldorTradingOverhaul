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
        private static FieldInfo _itemListField;
        private static FieldInfo _itemListBaseSizeField;
        private static FieldInfo _traderField;
        private static MethodInfo _getPlayerCoinsMethod;
        private static MethodInfo _selectItemMethod;
        private static MethodInfo _onSelectedItemMethod;
        private static bool _reflectionCached;

        private static void CacheReflection()
        {
            if (_reflectionCached)
                return;

            _reflectionCached = true;

            try
            {
                Type storeType = typeof(StoreGui);
                BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;

                _itemListField = storeType.GetField("m_itemList", flags);
                _itemListBaseSizeField = storeType.GetField("m_itemlistBaseSize", flags);
                _traderField = storeType.GetField("m_trader", flags);
                _getPlayerCoinsMethod = storeType.GetMethod("GetPlayerCoins", flags);
                _selectItemMethod = storeType.GetMethod("SelectItem", flags, null, new[] { typeof(int), typeof(bool) }, null);
                _onSelectedItemMethod = storeType.GetMethod("OnSelectedItem", flags, null, new[] { typeof(GameObject) }, null);
            }
            catch (Exception ex)
            {
                HaldorTradingOverhaul.Log.LogWarning($"[StoreGuiPatches] Reflection cache failed: {ex.Message}");
            }
        }

        private static List<GameObject> GetItemList(StoreGui gui)
        {
            if (_itemListField == null || gui == null)
                return null;
            try { return (List<GameObject>)_itemListField.GetValue(gui); }
            catch { return null; }
        }

        private static Trader GetTrader(StoreGui gui)
        {
            if (_traderField == null || gui == null)
                return null;
            try { return (Trader)_traderField.GetValue(gui); }
            catch { return null; }
        }

        private static int GetPlayerCoins(StoreGui gui)
        {
            if (_getPlayerCoinsMethod == null || gui == null)
                return 0;
            try { return (int)_getPlayerCoinsMethod.Invoke(gui, null); }
            catch { return 0; }
        }

        private static void CallSelectItem(StoreGui gui, int index, bool center)
        {
            if (_selectItemMethod == null || gui == null)
                return;
            try { _selectItemMethod.Invoke(gui, new object[] { index, center }); }
            catch { }
        }

        private static void CallOnSelectedItem(StoreGui gui, GameObject element)
        {
            if (_onSelectedItemMethod == null || gui == null)
                return;
            try { _onSelectedItemMethod.Invoke(gui, new object[] { element }); }
            catch { }
        }

        /// <summary>
        /// Clear vanilla trader items so only our config items appear.
        /// </summary>
        [HarmonyPatch(typeof(Trader), "GetAvailableItems")]
        [HarmonyPostfix]
        private static void Trader_GetAvailableItems_Postfix(Trader __instance, List<Trader.TradeItem> __result)
        {
            // Only clear for Haldor
            if (__instance == null || __result == null)
                return;

            string traderName = __instance.m_name;
            if (string.IsNullOrEmpty(traderName))
                return;

            // Check if this is Haldor (case-insensitive check for various possible names)
            bool isHaldor = traderName.IndexOf("Haldor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            traderName.IndexOf("$npc_haldor", StringComparison.OrdinalIgnoreCase) >= 0;

            if (isHaldor)
            {
                __result.Clear();
            }
        }

        /// <summary>
        /// Fix GetSelectedItemIndex to properly scan for selected items.
        /// This is critical for controller navigation to work past the visible list.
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

        [HarmonyPatch(typeof(StoreGui), "Update")]
        [HarmonyPostfix]
        private static void StoreGui_Update_Postfix(StoreGui __instance)
        {
            if (UIManager.IsOpen())
            {
                UIManager.UpdateCoinsDisplay(__instance);
            }
        }

        /// <summary>
        /// Replace FillList to add custom buy items from JSON config.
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

                int playerCoins = GetPlayerCoins(__instance);
                
                // Find currently selected index by scanning for "selected" child
                int selectedIndex = -1;
                for (int i = 0; i < itemList.Count; i++)
                {
                    if (itemList[i] == null)
                        continue;
                    Transform selected = itemList[i].transform.Find("selected");
                    if (selected != null && selected.gameObject.activeSelf)
                    {
                        selectedIndex = i;
                        break;
                    }
                }

                // Clear existing items
                foreach (GameObject item in itemList)
                {
                    UnityEngine.Object.Destroy(item);
                }
                itemList.Clear();

                // Get trader - vanilla items already cleared by our Trader patch
                Trader trader = GetTrader(__instance);
                List<Trader.TradeItem> allTradeItems = new List<Trader.TradeItem>();

                if (trader != null)
                {
                    // This will return empty for Haldor due to our patch
                    allTradeItems.AddRange(trader.GetAvailableItems());
                }

                // Add custom items from JSON as TradeItems
                foreach (var entry in ConfigLoader.BuyEntries)
                {
                    if (string.IsNullOrEmpty(entry.prefab))
                        continue;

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

                    Trader.TradeItem customItem = new Trader.TradeItem
                    {
                        m_prefab = itemDrop,
                        m_price = entry.price,
                        m_stack = entry.stack,
                        m_requiredGlobalKey = entry.requiredGlobalKey ?? ""
                    };

                    allTradeItems.Add(customItem);
                }

                // Get base list size
                float itemListBaseSize = 300f;
                if (_itemListBaseSizeField != null)
                {
                    try { itemListBaseSize = (float)_itemListBaseSizeField.GetValue(__instance); }
                    catch { }
                }

                // Set list content size
                float contentHeight = allTradeItems.Count * __instance.m_itemSpacing;
                float listHeight = Mathf.Max(itemListBaseSize, contentHeight);
                __instance.m_listRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, listHeight);

                // Create list elements
                for (int i = 0; i < allTradeItems.Count; i++)
                {
                    Trader.TradeItem tradeItem = allTradeItems[i];
                    ItemDrop.ItemData itemData = tradeItem.m_prefab.m_itemData;

                    if (itemData == null || itemData.m_shared == null)
                        continue;

                    GameObject element = UnityEngine.Object.Instantiate(__instance.m_listElement, __instance.m_listRoot);
                    element.SetActive(true);

                    RectTransform rowRect = element.transform as RectTransform;
                    float listWidth = __instance.m_listRoot.rect.width;
                    float rowWidth = rowRect.rect.width;
                    float offset = (listWidth - rowWidth) / 2f;
                    rowRect.anchoredPosition = new Vector2(offset, i * -__instance.m_itemSpacing - offset);

                    bool canAfford = tradeItem.m_price <= playerCoins;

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
                            if (tradeItem.m_stack > 1)
                                text += " x" + tradeItem.m_stack;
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
                            priceText.text = tradeItem.m_price.ToString();
                            priceText.color = canAfford ? Color.white : Color.grey;
                        }
                    }

                    // Click handler - use vanilla's OnSelectedItem to set m_selectedItem properly
                    Button button = element.GetComponent<Button>();
                    if (button != null)
                    {
                        GameObject capturedElement = element;
                        StoreGui capturedStore = __instance;
                        button.onClick.AddListener(() => CallOnSelectedItem(capturedStore, capturedElement));
                    }

                    itemList.Add(element);
                }

                // Fill sell list
                if (UIManager.IsOpen())
                {
                    UIManager.FillSellableList();
                }

                // Restore selection
                if (itemList.Count > 0)
                {
                    int newIndex = Mathf.Clamp(selectedIndex, 0, itemList.Count - 1);
                    CallSelectItem(__instance, newIndex, false);
                }

                return false;
            }
            catch (Exception ex)
            {
                HaldorTradingOverhaul.Log.LogError($"[FillList] Fatal error: {ex}");
                return true;
            }
        }

        /// <summary>
        /// Fix SelectItem to clamp index and ensure center works for first item.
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

                // Always center on first item
                center = center || index == 0;

                // Deselect sell side when selecting buy side
                UIManager.DeselectSellSide();
            }
        }

        /// <summary>
        /// Handle gamepad input for both buy and sell lists.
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
            int buyCount = buyList.Count;
            int sellCount = UIManager.SellItemList.Count;

            // Get buy index by scanning for selected child
            int buyIndex = -1;
            for (int i = 0; i < buyList.Count; i++)
            {
                if (buyList[i] == null)
                    continue;
                Transform selected = buyList[i].transform.Find("selected");
                if (selected != null && selected.gameObject.activeSelf)
                {
                    buyIndex = i;
                    break;
                }
            }

            // D-Pad Down
            if (ZInput.GetButtonDown("JoyDPadDown"))
            {
                if (sellIndex != -1)
                {
                    UIManager.SelectSellItem(Mathf.Min(sellCount - 1, sellIndex + 1), true);
                }
                else if (buyIndex != -1)
                {
                    CallSelectItem(__instance, Mathf.Min(buyCount - 1, buyIndex + 1), true);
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
                else if (buyIndex != -1)
                {
                    CallSelectItem(__instance, Mathf.Max(0, buyIndex - 1), true);
                }
                return false;
            }

            // Left Stick Down/Up - navigate buy list
            if (buyCount > 0)
            {
                if (ZInput.GetButtonDown("JoyLStickDown"))
                {
                    CallSelectItem(__instance, Mathf.Min(buyCount - 1, Mathf.Max(0, buyIndex) + 1), true);
                    return false;
                }
                if (ZInput.GetButtonDown("JoyLStickUp"))
                {
                    CallSelectItem(__instance, Mathf.Max(0, buyIndex - 1), true);
                    return false;
                }
            }

            // D-Pad Left / Right Stick Left - switch to buy list
            if (buyCount > 0 && (ZInput.GetButtonDown("JoyDPadLeft") || ZInput.GetButtonDown("JoyRStickLeft")))
            {
                CallSelectItem(__instance, Mathf.Min(buyCount - 1, Mathf.Max(buyIndex, 0)), true);
                return false;
            }

            // D-Pad Right / Right Stick Right - switch to sell list
            if (sellCount > 0 && (ZInput.GetButtonDown("JoyDPadRight") || ZInput.GetButtonDown("JoyRStickRight")))
            {
                UIManager.SelectSellItem(Mathf.Min(sellCount - 1, Mathf.Max(sellIndex, 0)), true);
                return false;
            }

            // Right Stick Down/Up - navigate sell list
            if (sellCount > 0)
            {
                if (ZInput.GetButtonDown("JoyRStickDown"))
                {
                    UIManager.SelectSellItem(Mathf.Min(sellCount - 1, Mathf.Max(0, sellIndex) + 1), true);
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
        /// Intercept SellItem - this is called when pressing X on controller or clicking Sell button.
        /// </summary>
        [HarmonyPatch(typeof(StoreGui), "SellItem")]
        [HarmonyPrefix]
        private static bool StoreGui_SellItem_Prefix(StoreGui __instance)
        {
            if (!UIManager.IsOpen())
                return true;

            // Always try to sell - UIManager will check if there's a valid selection
            UIManager.SellSelectedItem(__instance);

            return false;
        }

        /// <summary>
        /// When buy item is selected via click, deselect sell side.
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
        /// After buying, refresh the sell list.
        /// </summary>
        [HarmonyPatch(typeof(StoreGui), "BuySelectedItem")]
        [HarmonyPostfix]
        private static void StoreGui_BuySelectedItem_Postfix()
        {
            if (UIManager.IsOpen())
            {
                UIManager.FillSellableList();
            }
        }
    }
}