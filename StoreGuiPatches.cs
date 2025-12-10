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
        private static bool _reflectionCached;

        private static void CacheReflection()
        {
            if (_reflectionCached)
                return;

            _reflectionCached = true;

            try
            {
                Type t = typeof(StoreGui);
                BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;

                _itemListField = t.GetField("m_itemList", flags);
                _itemListBaseSizeField = t.GetField("m_itemlistBaseSize", flags);
                _traderField = t.GetField("m_trader", flags);
                _getPlayerCoinsMethod = t.GetMethod("GetPlayerCoins", flags);
            }
            catch (Exception ex)
            {
                HaldorTradingOverhaul.Log.LogWarning($"[StoreGuiPatches] Reflection failed: {ex.Message}");
            }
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

        private static int GetPlayerCoins(StoreGui gui)
        {
            if (_getPlayerCoinsMethod != null)
            {
                try { return (int)_getPlayerCoinsMethod.Invoke(gui, null); }
                catch { }
            }
            return 0;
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
        /// Update coins display each frame
        /// </summary>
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
        /// Uses vanilla's OnSelectedItem for button clicks so m_selectedItem gets set properly.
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
                int selectedIndex = __instance.GetSelectedItemIndex();

                // Clear existing items
                foreach (GameObject item in itemList)
                {
                    UnityEngine.Object.Destroy(item);
                }
                itemList.Clear();

                // Get trader and vanilla items
                Trader trader = GetTrader(__instance);
                List<Trader.TradeItem> allTradeItems = new List<Trader.TradeItem>();

                if (trader != null)
                {
                    allTradeItems.AddRange(trader.GetAvailableItems());
                }

                // Add custom items from JSON as TradeItems
                foreach (var entry in ConfigLoader.BuyEntries)
                {
                    if (string.IsNullOrEmpty(entry.prefab))
                        continue;

                    // Check global key requirement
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

                    // Create TradeItem for custom entry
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

                // Set list size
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

                    // Position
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

                    // Disable tooltip (optional - can enable if you want tooltips)
                    UIManager.DisableTooltip(element);

                    // IMPORTANT: Use vanilla's OnSelectedItem for click handling
                    // This properly sets m_selectedItem which is required for buying
                    Button button = element.GetComponent<Button>();
                    if (button != null)
                    {
                        GameObject capturedElement = element;
                        button.onClick.AddListener(() => __instance.OnSelectedItem(capturedElement));
                    }

                    itemList.Add(element);
                }

                // Fill sell list
                if (UIManager.IsOpen())
                {
                    UIManager.FillSellableList();
                }

                int vanillaCount = trader?.GetAvailableItems()?.Count ?? 0;
                int customCount = allTradeItems.Count - vanillaCount;
                HaldorTradingOverhaul.Log.LogInfo($"[FillList] {vanillaCount} vanilla + {customCount} custom = {allTradeItems.Count} total items");

                // Restore selection
                if (itemList.Count > 0)
                {
                    __instance.SelectItem(Mathf.Clamp(selectedIndex, 0, itemList.Count - 1), false);
                }

                return false; // Skip vanilla
            }
            catch (Exception ex)
            {
                HaldorTradingOverhaul.Log.LogError($"[FillList] Fatal error: {ex}");
                return true; // Fallback to vanilla
            }
        }

        /// <summary>
        /// Clamp SelectItem index and deselect sell side when selecting buy side.
        /// </summary>
        [HarmonyPatch(typeof(StoreGui), "SelectItem")]
        [HarmonyPrefix]
        private static void StoreGui_SelectItem_Prefix(StoreGui __instance, ref int index)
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
            int buyIndex = __instance.GetSelectedItemIndex();
            int buyCount = buyList.Count;
            int sellCount = UIManager.SellItemList.Count;

            // D-Pad Down - navigate down in current list
            if (ZInput.GetButtonDown("JoyDPadDown"))
            {
                if (sellIndex != -1)
                {
                    UIManager.SelectSellItem(Mathf.Min(sellCount - 1, sellIndex + 1), true);
                }
                else if (buyIndex != -1)
                {
                    __instance.SelectItem(Mathf.Min(buyCount - 1, buyIndex + 1), true);
                }
                return false;
            }

            // D-Pad Up - navigate up in current list
            if (ZInput.GetButtonDown("JoyDPadUp"))
            {
                if (sellIndex != -1)
                {
                    UIManager.SelectSellItem(Mathf.Max(0, sellIndex - 1), true);
                }
                else if (buyIndex != -1)
                {
                    __instance.SelectItem(Mathf.Max(0, buyIndex - 1), true);
                }
                return false;
            }

            // Left Stick Down/Up - navigate buy list
            if (buyCount > 0)
            {
                if (ZInput.GetButtonDown("JoyLStickDown"))
                {
                    __instance.SelectItem(Mathf.Min(buyCount - 1, buyIndex + 1), true);
                    return false;
                }
                if (ZInput.GetButtonDown("JoyLStickUp"))
                {
                    __instance.SelectItem(Mathf.Max(0, buyIndex - 1), true);
                    return false;
                }
            }

            // D-Pad/Right Stick Left - switch to buy list
            if (buyCount > 0 && (ZInput.GetButtonDown("JoyDPadLeft") || ZInput.GetButtonDown("JoyRStickLeft")))
            {
                __instance.SelectItem(Mathf.Min(buyCount - 1, Mathf.Max(buyIndex, 0)), true);
                return false;
            }

            // D-Pad/Right Stick Right - switch to sell list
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
                    UIManager.SelectSellItem(Mathf.Min(sellCount - 1, sellIndex + 1), true);
                    return false;
                }
                if (ZInput.GetButtonDown("JoyRStickUp"))
                {
                    UIManager.SelectSellItem(Mathf.Max(0, sellIndex - 1), true);
                    return false;
                }
            }

            return false; // Skip vanilla gamepad handling
        }

        /// <summary>
        /// Intercept SellItem to use our sell list instead.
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
        /// When buy item is selected, deselect sell side.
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
        /// After buying, refresh the sell list (inventory changed).
        /// Let vanilla handle the actual purchase - we don't need a prefix.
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
