using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HaldorTradingOverhaul
{
    /// <summary>
    /// Harmony patches for StoreGui and Trader to implement custom buy/sell functionality.
    /// All private method/field access uses cached reflection to avoid compile-time errors.
    /// </summary>
    [HarmonyPatch]
    public static class StoreGuiPatches
    {
        //=============================================================================
        // CACHED REFLECTION - All private members accessed via reflection
        //=============================================================================
        
        private static FieldInfo _itemListField;           // StoreGui.m_itemList
        private static FieldInfo _selectedItemField;       // StoreGui.m_selectedItem
        private static FieldInfo _traderField;             // StoreGui.m_trader
        private static MethodInfo _getPlayerCoinsMethod;   // StoreGui.GetPlayerCoins()
        private static MethodInfo _selectItemMethod;       // StoreGui.SelectItem(int, bool) via reflection
        private static bool _reflectionCached;

        /// <summary>
        /// Cache all reflection references once at startup.
        /// </summary>
        private static void CacheReflection()
        {
            if (_reflectionCached) return;
            _reflectionCached = true;

            try
            {
                Type storeType = typeof(StoreGui);
                BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;

                _itemListField = storeType.GetField("m_itemList", flags);
                _selectedItemField = storeType.GetField("m_selectedItem", flags);
                _traderField = storeType.GetField("m_trader", flags);
                _getPlayerCoinsMethod = storeType.GetMethod("GetPlayerCoins", flags);
                _selectItemMethod = storeType.GetMethod("SelectItem", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

                HaldorTradingOverhaul.Log.LogInfo("[StoreGuiPatches] Reflection cached successfully");
            }
            catch (Exception ex)
            {
                HaldorTradingOverhaul.Log.LogError($"[StoreGuiPatches] Reflection cache failed: {ex.Message}");
            }
        }

        //=============================================================================
        // REFLECTION HELPER METHODS
        //=============================================================================

        private static List<GameObject> GetItemList(StoreGui gui)
        {
            if (_itemListField == null || gui == null) return null;
            try { return (List<GameObject>)_itemListField.GetValue(gui); }
            catch { return null; }
        }

        private static Trader GetTrader(StoreGui gui)
        {
            if (_traderField == null || gui == null) return null;
            try { return (Trader)_traderField.GetValue(gui); }
            catch { return null; }
        }

        private static int GetPlayerCoins(StoreGui gui)
        {
            if (_getPlayerCoinsMethod == null || gui == null) return 0;
            try { return (int)_getPlayerCoinsMethod.Invoke(gui, null); }
            catch { return 0; }
        }

        private static void SetSelectedItem(StoreGui gui, Trader.TradeItem item)
        {
            if (_selectedItemField == null || gui == null) return;
            try { _selectedItemField.SetValue(gui, item); }
            catch { }
        }

        private static Trader.TradeItem GetSelectedItem(StoreGui gui)
        {
            if (_selectedItemField == null || gui == null) return null;
            try { return (Trader.TradeItem)_selectedItemField.GetValue(gui); }
            catch { return null; }
        }

        private static void InvokeSelectItem(StoreGui gui, int index, bool center)
        {
            if (_selectItemMethod == null || gui == null) return;
            try
            {
                _selectItemMethod.Invoke(gui, new object[] { index, center });
            }
            catch
            {
                // ignored
            }
        }

        //=============================================================================
        // STATIC STATE - Tracks custom items added to trader
        //=============================================================================

        /// <summary>
        /// List of custom TradeItems we've added, indexed to match m_itemList positions.
        /// </summary>
        private static List<Trader.TradeItem> _customTradeItems = new List<Trader.TradeItem>();

        //=============================================================================
        // TRADER PATCHES - Inject custom items into trader's available items
        //=============================================================================

        /// <summary>
        /// Patch Trader.GetAvailableItems to replace vanilla items with our config items for Haldor.
        /// This is critical - vanilla's OnSelectedItem uses this list to find the TradeItem.
        /// </summary>
        [HarmonyPatch(typeof(Trader), "GetAvailableItems")]
        [HarmonyPostfix]
        private static void Trader_GetAvailableItems_Postfix(Trader __instance, List<Trader.TradeItem> __result)
        {
            if (__instance == null || __result == null) return;

            // Only modify Haldor's inventory
            string traderName = __instance.m_name ?? "";
            bool isHaldor = traderName.IndexOf("Haldor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           traderName.IndexOf("$npc_haldor", StringComparison.OrdinalIgnoreCase) >= 0;

            if (!isHaldor) return;

            // Clear vanilla items
            __result.Clear();

            // Add custom items from our config
            foreach (var entry in ConfigLoader.BuyEntries)
            {
                if (string.IsNullOrEmpty(entry.prefab)) continue;

                // Check global key requirement
                if (!string.IsNullOrEmpty(entry.requiredGlobalKey))
                {
                    if (ZoneSystem.instance == null || !ZoneSystem.instance.GetGlobalKey(entry.requiredGlobalKey))
                        continue;
                }

                // Get the item prefab
                GameObject prefabObj = ObjectDB.instance?.GetItemPrefab(entry.prefab);
                if (prefabObj == null) continue;

                ItemDrop itemDrop = prefabObj.GetComponent<ItemDrop>();
                if (itemDrop == null || itemDrop.m_itemData == null) continue;

                // Create TradeItem that vanilla can use
                Trader.TradeItem tradeItem = new Trader.TradeItem
                {
                    m_prefab = itemDrop,
                    m_price = entry.price,
                    m_stack = entry.stack,
                    m_requiredGlobalKey = entry.requiredGlobalKey ?? ""
                };

                __result.Add(tradeItem);
            }
        }

        //=============================================================================
        // STOREGUI PATCHES - UI setup and interaction handling
        //=============================================================================

        /// <summary>
        /// Called when store GUI is shown - initialize our sell panel.
        /// </summary>
        [HarmonyPatch(typeof(StoreGui), "Show")]
        [HarmonyPostfix]
        private static void StoreGui_Show_Postfix(StoreGui __instance)
        {
            CacheReflection();
            UIManager.OnStoreOpened(__instance);
        }

        /// <summary>
        /// Called when store GUI is hidden - cleanup.
        /// </summary>
        [HarmonyPatch(typeof(StoreGui), "Hide")]
        [HarmonyPostfix]
        private static void StoreGui_Hide_Postfix()
        {
            UIManager.OnStoreClosed();
        }

        /// <summary>
        /// Update coins display each frame while store is open.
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
        /// After vanilla FillList completes, disable tooltips and setup sell list.
        /// We let vanilla handle the buy list since we inject items via Trader patch.
        /// </summary>
        [HarmonyPatch(typeof(StoreGui), "FillList")]
        [HarmonyPostfix]
        private static void StoreGui_FillList_Postfix(StoreGui __instance)
        {
            CacheReflection();

            List<GameObject> itemList = GetItemList(__instance);
            if (itemList == null) return;

            // Disable tooltips on all buy items, using name-based lookup so we do not require UITooltip at compile time
            foreach (GameObject item in itemList)
            {
                if (item == null) continue;
                Component tooltip = item.GetComponent("UITooltip");
                if (tooltip != null)
                {
                    UnityEngine.Object.Destroy(tooltip);
                }
            }

            // Fill sell list
            if (UIManager.IsOpen())
            {
                UIManager.FillSellableList();
            }
        }

        /// <summary>
        /// Fix GetSelectedItemIndex to properly find selected item by scanning UI state.
        /// Critical for controller navigation through entire list.
        /// </summary>
        [HarmonyPatch(typeof(StoreGui), "GetSelectedItemIndex")]
        [HarmonyPrefix]
        private static bool StoreGui_GetSelectedItemIndex_Prefix(StoreGui __instance, ref int __result)
        {
            if (!UIManager.IsOpen()) return true;

            List<GameObject> itemList = GetItemList(__instance);
            if (itemList == null) return true;

            // Scan for visually selected item
            __result = -1;
            for (int i = 0; i < itemList.Count; i++)
            {
                if (itemList[i] == null) continue;
                Transform selected = itemList[i].transform.Find("selected");
                if (selected != null && selected.gameObject.activeSelf)
                {
                    __result = i;
                    break;
                }
            }

            return false; // Skip vanilla implementation
        }

        /// <summary>
        /// Clamp SelectItem index and handle sell side deselection.
        /// </summary>
        [HarmonyPatch(typeof(StoreGui), "SelectItem")]
        [HarmonyPrefix]
        private static void StoreGui_SelectItem_Prefix(StoreGui __instance, ref int index, ref bool center)
        {
            if (!UIManager.IsOpen()) return;

            List<GameObject> itemList = GetItemList(__instance);
            if (itemList == null) return;

            // Clamp index to valid range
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
            if (!UIManager.IsOpen()) return true;

            List<GameObject> buyList = GetItemList(__instance);
            if (buyList == null) return true;

            int sellIndex = UIManager.GetSelectedSellIndex();
            int buyCount = buyList.Count;
            int sellCount = UIManager.SellItemList.Count;

            // Find current buy index by scanning for selected child
            int buyIndex = -1;
            for (int i = 0; i < buyList.Count; i++)
            {
                if (buyList[i] == null) continue;
                Transform selected = buyList[i].transform.Find("selected");
                if (selected != null && selected.gameObject.activeSelf)
                {
                    buyIndex = i;
                    break;
                }
            }

            // D-Pad Down - navigate down in current list
            if (ZInput.GetButtonDown("JoyDPadDown"))
            {
                if (sellIndex != -1 && sellCount > 0)
                {
                    UIManager.SelectSellItem(Mathf.Min(sellCount - 1, sellIndex + 1), true);
                }
                else if (buyCount > 0)
                {
                    InvokeSelectItem(__instance, Mathf.Min(buyCount - 1, Mathf.Max(0, buyIndex) + 1), true);
                }
                return false;
            }

            // D-Pad Up - navigate up in current list
            if (ZInput.GetButtonDown("JoyDPadUp"))
            {
                if (sellIndex != -1 && sellCount > 0)
                {
                    UIManager.SelectSellItem(Mathf.Max(0, sellIndex - 1), true);
                }
                else if (buyCount > 0)
                {
                    InvokeSelectItem(__instance, Mathf.Max(0, buyIndex - 1), true);
                }
                return false;
            }

            // Left Stick navigates buy list
            if (buyCount > 0)
            {
                if (ZInput.GetButtonDown("JoyLStickDown"))
                {
                    InvokeSelectItem(__instance, Mathf.Min(buyCount - 1, Mathf.Max(0, buyIndex) + 1), true);
                    return false;
                }
                if (ZInput.GetButtonDown("JoyLStickUp"))
                {
                    InvokeSelectItem(__instance, Mathf.Max(0, buyIndex - 1), true);
                    return false;
                }
            }

            // D-Pad/Right Stick Left - switch to buy list
            if (buyCount > 0 && (ZInput.GetButtonDown("JoyDPadLeft") || ZInput.GetButtonDown("JoyRStickLeft")))
            {
                InvokeSelectItem(__instance, Mathf.Min(buyCount - 1, Mathf.Max(buyIndex, 0)), true);
                return false;
            }

            // D-Pad/Right Stick Right - switch to sell list
            if (sellCount > 0 && (ZInput.GetButtonDown("JoyDPadRight") || ZInput.GetButtonDown("JoyRStickRight")))
            {
                UIManager.SelectSellItem(Mathf.Min(sellCount - 1, Mathf.Max(sellIndex, 0)), true);
                return false;
            }

            // Right Stick navigates sell list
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

            return false; // Skip vanilla gamepad handling
        }

        /// <summary>
        /// Intercept SellItem - called when pressing X on controller or clicking Sell button.
        /// </summary>
        [HarmonyPatch(typeof(StoreGui), "SellItem")]
        [HarmonyPrefix]
        private static bool StoreGui_SellItem_Prefix(StoreGui __instance)
        {
            if (!UIManager.IsOpen()) return true;

            // Perform the sell operation
            UIManager.SellSelectedItem(__instance);

            return false; // Skip vanilla sell (which uses vanilla sell panel)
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
