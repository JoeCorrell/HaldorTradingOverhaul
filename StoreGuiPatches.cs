using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HaldorOverhaul
{
    [HarmonyPatch]
    public static class StoreGuiPatches
    {
        // Cached reflection
        private static FieldInfo _itemListField;
        private static FieldInfo _traderField;
        private static FieldInfo _itemsField;
        private static FieldInfo _listRootField;
        private static MethodInfo _getPlayerCoinsMethod;
        private static MethodInfo _selectItemMethod;
        private static bool _reflectionCached;

        // Flag to prevent recursive deselection
        internal static bool SuppressSellDeselect = false;

        // Flag to track if we're fully initialized - prevents crashes during world reload
        private static bool _fullyInitialized = false;

        /// <summary>
        /// Reset initialization state - called when world changes
        /// </summary>
        internal static void ResetInitialization()
        {
            _fullyInitialized = false;
        }

        /// <summary>
        /// Mark as initialized - called after successful panel creation
        /// </summary>
        internal static void MarkInitialized()
        {
            _fullyInitialized = true;
        }

        /// <summary>
        /// Check if the UI has completed initialization
        /// </summary>
        internal static bool IsInitialized()
        {
            return _fullyInitialized;
        }

        private static void CacheReflection()
        {
            if (_reflectionCached) return;
            _reflectionCached = true;

            try
            {
                Type storeType = typeof(StoreGui);
                BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;

                _itemListField = storeType.GetField("m_itemList", flags);
                _traderField = storeType.GetField("m_trader", flags);
                _itemsField = storeType.GetField("m_items", flags);
                _listRootField = storeType.GetField("m_listRoot", flags);
                _getPlayerCoinsMethod = storeType.GetMethod("GetPlayerCoins", flags);
                _selectItemMethod = storeType.GetMethod("SelectItem", flags, null,
                    new[] { typeof(int), typeof(bool) }, null);

                HaldorOverhaul.Log.LogInfo("[StoreGuiPatches] Reflection cached successfully");
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogError($"[StoreGuiPatches] Reflection cache failed: {ex.Message}");
            }
        }

        internal static List<GameObject> GetItemList(StoreGui gui)
        {
            if (_itemListField == null || gui == null) return null;
            try { return (List<GameObject>)_itemListField.GetValue(gui); }
            catch { return null; }
        }

        internal static List<Trader.TradeItem> GetTradeItems(StoreGui gui)
        {
            if (_itemsField == null || gui == null) return null;
            try { return (List<Trader.TradeItem>)_itemsField.GetValue(gui); }
            catch { return null; }
        }

        internal static Trader GetTrader(StoreGui gui)
        {
            if (_traderField == null || gui == null) return null;
            try { return (Trader)_traderField.GetValue(gui); }
            catch { return null; }
        }

        internal static RectTransform GetListRoot(StoreGui gui)
        {
            if (_listRootField == null || gui == null) return null;
            try { return (RectTransform)_listRootField.GetValue(gui); }
            catch { return null; }
        }

        internal static int GetPlayerCoins(StoreGui gui)
        {
            if (_getPlayerCoinsMethod == null || gui == null) return 0;
            try { return (int)_getPlayerCoinsMethod.Invoke(gui, null); }
            catch { return 0; }
        }

        internal static void InvokeSelectItem(StoreGui gui, int index, bool center)
        {
            if (_selectItemMethod == null || gui == null) return;

            SuppressSellDeselect = true;
            try
            {
                _selectItemMethod.Invoke(gui, new object[] { index, center });
            }
            catch { }
            finally
            {
                SuppressSellDeselect = false;
            }
        }

        //=============================================================================
        // TRADER PATCH - Inject custom items
        //=============================================================================

        [HarmonyPatch(typeof(Trader), "GetAvailableItems")]
        [HarmonyPostfix]
        private static void Trader_GetAvailableItems_Postfix(Trader __instance, List<Trader.TradeItem> __result)
        {
            try
            {
                if (__instance == null || __result == null) return;
                if (ObjectDB.instance == null) return;

                string traderName = __instance.m_name ?? "";
                bool isHaldor = traderName.IndexOf("Haldor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               traderName.IndexOf("$npc_haldor", StringComparison.OrdinalIgnoreCase) >= 0;

                if (!isHaldor) return;

                // Don't modify if config is empty - let vanilla items remain
                if (ConfigLoader.BuyEntries == null || ConfigLoader.BuyEntries.Count == 0) return;

                // Build new items list FIRST before clearing
                List<Trader.TradeItem> newItems = new List<Trader.TradeItem>();

                foreach (var entry in ConfigLoader.BuyEntries)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.prefab)) continue;

                    if (!string.IsNullOrEmpty(entry.requiredGlobalKey))
                    {
                        if (ZoneSystem.instance == null || !ZoneSystem.instance.GetGlobalKey(entry.requiredGlobalKey))
                            continue;
                    }

                    GameObject prefabObj = ObjectDB.instance.GetItemPrefab(entry.prefab);
                    if (prefabObj == null) continue;

                    ItemDrop itemDrop = prefabObj.GetComponent<ItemDrop>();
                    if (itemDrop == null || itemDrop.m_itemData == null) continue;

                    Trader.TradeItem tradeItem = new Trader.TradeItem
                    {
                        m_prefab = itemDrop,
                        m_price = entry.price,
                        m_stack = entry.stack,
                        m_requiredGlobalKey = entry.requiredGlobalKey ?? ""
                    };

                    newItems.Add(tradeItem);
                }

                // Only replace items if we have something to show
                // This prevents empty list crash in FillList
                if (newItems.Count > 0)
                {
                    HaldorOverhaul.Log.LogDebug($"[StoreGuiPatches] GetAvailableItems: vanilla={__result.Count}, injected={newItems.Count}, trader={traderName}");
                    __result.Clear();
                    __result.AddRange(newItems);
                }
                else
                {
                    HaldorOverhaul.Log.LogDebug($"[StoreGuiPatches] GetAvailableItems: using vanilla items ({__result.Count}) for trader={traderName}");
                }
                // If newItems is empty, leave vanilla items intact
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogError($"[StoreGuiPatches] GetAvailableItems error: {ex.Message}");
            }
        }

        //=============================================================================
        // STOREGUI PATCHES
        //=============================================================================

        [HarmonyPatch(typeof(StoreGui), "Show")]
        [HarmonyPostfix]
        private static void StoreGui_Show_Postfix(StoreGui __instance)
        {
            try
            {
                if (__instance == null) return;
                CacheReflection();
                Trader trader = GetTrader(__instance);
                HaldorOverhaul.Log.LogDebug($"[StoreGuiPatches] Show_Postfix: storeId={__instance.GetInstanceID()}, trader={trader?.m_name ?? "NULL"}");
                UIManager.OnStoreOpened(__instance);
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogError($"[StoreGuiPatches] Show error: {ex.Message}");
            }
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
                HaldorOverhaul.Log.LogDebug("[StoreGuiPatches] Update_Postfix: UI open, refreshing coins/sell list check");
                UIManager.UpdateCoinsDisplay(__instance);
                UIManager.RefreshSellListIfInventoryChanged();
            }
        }

        [HarmonyPatch(typeof(StoreGui), "FillList")]
        [HarmonyPrefix]
        private static void StoreGui_FillList_Prefix(StoreGui __instance)
        {
            try
            {
                CacheReflection();
                List<Trader.TradeItem> items = GetTradeItems(__instance);
                List<GameObject> list = GetItemList(__instance);
                RectTransform root = GetListRoot(__instance);
                Trader trader = GetTrader(__instance);
                HaldorOverhaul.Log.LogDebug($"[StoreGuiPatches] FillList_Prefix: trader={trader?.m_name ?? "NULL"}, items={items?.Count ?? -1}, itemList={list?.Count ?? -1}, root={root?.name ?? "NULL"}, initialized={_fullyInitialized}");
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogWarning($"[StoreGuiPatches] FillList_Prefix log failed: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(StoreGui), "FillList")]
        [HarmonyPostfix]
        private static void StoreGui_FillList_Postfix(StoreGui __instance)
        {
            try
            {
                if (__instance == null) return;

                CacheReflection();

                List<GameObject> itemList = GetItemList(__instance);
                if (itemList == null) return;

                HaldorOverhaul.Log.LogInfo($"[StoreGuiPatches] FillList_Postfix: itemCount={itemList.Count}, initialized={_fullyInitialized}, isOpen={UIManager.IsOpen()}");

                // Disable tooltips on buy items
                foreach (GameObject item in itemList)
                {
                    if (item == null) continue;
                    Component tooltip = item.GetComponent("UITooltip");
                    if (tooltip != null)
                        UnityEngine.Object.Destroy(tooltip);
                }

                // Apply buy categories if initialized (doesn't need sell panel to be open)
                if (_fullyInitialized)
                {
                    List<Trader.TradeItem> tradeItems = GetTradeItems(__instance);
                    RectTransform listRoot = GetListRoot(__instance);
                    HaldorOverhaul.Log.LogInfo($"[StoreGuiPatches] Calling ApplyBuyCategories: listRoot={listRoot?.name ?? "NULL"}, tradeItems={tradeItems?.Count ?? -1}");
                    UIManager.ApplyBuyCategories(__instance, itemList, tradeItems, listRoot);
                }

                // Fill sell list only if panel is ready
                if (_fullyInitialized && UIManager.IsOpen())
                {
                    UIManager.FillSellableList();
                    UIManager.ResetBuyListScroll(__instance);
                }
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogError($"[StoreGuiPatches] FillList error: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(StoreGui), "FillList")]
        [HarmonyFinalizer]
        private static Exception StoreGui_FillList_Finalizer(StoreGui __instance, Exception __exception)
        {
            if (__exception != null)
            {
                List<Trader.TradeItem> items = GetTradeItems(__instance);
                List<GameObject> list = GetItemList(__instance);
                RectTransform root = GetListRoot(__instance);
                Trader trader = GetTrader(__instance);

                HaldorOverhaul.Log.LogError($"[StoreGuiPatches] FillList exception: trader={trader?.m_name ?? "NULL"}, items={items?.Count ?? -1}, itemList={list?.Count ?? -1}, root={root?.name ?? "NULL"}, message={__exception.Message}");
                HaldorOverhaul.Log.LogError(__exception.StackTrace);
                return null; // swallow exception to prevent hard crash while we investigate
            }

            return null;
        }

        [HarmonyPatch(typeof(StoreGui), "GetSelectedItemIndex")]
        [HarmonyPrefix]
        private static bool StoreGui_GetSelectedItemIndex_Prefix(StoreGui __instance, ref int __result)
        {
            if (!UIManager.IsOpen()) return true;

            List<GameObject> itemList = GetItemList(__instance);
            if (itemList == null) return true;

            __result = -1;
            for (int i = 0; i < itemList.Count; i++)
            {
                if (!UIManager.IsBuyIndexVisible(i, itemList.Count)) continue;
                if (itemList[i] == null) continue;
                Transform selected = itemList[i].transform.Find("selected");
                if (selected != null && selected.gameObject.activeSelf)
                {
                    __result = i;
                    break;
                }
            }

            return false;
        }

        [HarmonyPatch(typeof(StoreGui), "SelectItem")]
        [HarmonyPrefix]
        private static void StoreGui_SelectItem_Prefix(StoreGui __instance, ref int index, ref bool center)
        {
            if (!UIManager.IsOpen()) return;

            List<GameObject> itemList = GetItemList(__instance);
            if (itemList == null) return;

            if (index >= 0)
            {
                if (itemList.Count == 0)
                    index = -1;
                else
                {
                    index = Mathf.Clamp(index, 0, itemList.Count - 1);
                    index = UIManager.FindNearestVisibleBuyIndex(index, itemList.Count);
                }

                center = center || index == 0;

                if (index >= 0 && !SuppressSellDeselect)
                {
                    UIManager.DeselectSellSide();
                }
            }
        }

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

            int buyIndex = -1;
            for (int i = 0; i < buyList.Count; i++)
            {
                if (!UIManager.IsBuyIndexVisible(i, buyList.Count)) continue;
                if (buyList[i] == null) continue;
                Transform selected = buyList[i].transform.Find("selected");
                if (selected != null && selected.gameObject.activeSelf)
                {
                    buyIndex = i;
                    break;
                }
            }

            int nextBuy = UIManager.GetNextVisibleBuyIndex(buyIndex, 1, buyCount);
            int prevBuy = UIManager.GetNextVisibleBuyIndex(buyIndex, -1, buyCount);

            // D-Pad Down
            if (ZInput.GetButtonDown("JoyDPadDown"))
            {
                if (sellIndex != -1 && sellCount > 0)
                    UIManager.SelectSellItem(Mathf.Min(sellCount - 1, sellIndex + 1), true);
                else if (nextBuy != -1)
                    InvokeSelectItem(__instance, nextBuy, true);
                return false;
            }

            // D-Pad Up
            if (ZInput.GetButtonDown("JoyDPadUp"))
            {
                if (sellIndex != -1 && sellCount > 0)
                    UIManager.SelectSellItem(Mathf.Max(0, sellIndex - 1), true);
                else if (prevBuy != -1)
                    InvokeSelectItem(__instance, prevBuy, true);
                return false;
            }

            // Left Stick
            if (buyCount > 0)
            {
                if (ZInput.GetButtonDown("JoyLStickDown"))
                {
                    if (nextBuy != -1)
                        InvokeSelectItem(__instance, nextBuy, true);
                    return false;
                }
                if (ZInput.GetButtonDown("JoyLStickUp"))
                {
                    if (prevBuy != -1)
                        InvokeSelectItem(__instance, prevBuy, true);
                    return false;
                }
            }

            // D-Pad/Right Stick Left - switch to buy list
            if (buyCount > 0 && (ZInput.GetButtonDown("JoyDPadLeft") || ZInput.GetButtonDown("JoyRStickLeft")))
            {
                int target = UIManager.FindNearestVisibleBuyIndex(Mathf.Max(buyIndex, 0), buyCount);
                if (target != -1)
                    InvokeSelectItem(__instance, target, true);
                return false;
            }

            // D-Pad/Right Stick Right - switch to sell list
            if (sellCount > 0 && (ZInput.GetButtonDown("JoyDPadRight") || ZInput.GetButtonDown("JoyRStickRight")))
            {
                UIManager.SelectSellItem(Mathf.Min(sellCount - 1, Mathf.Max(sellIndex, 0)), true);
                return false;
            }

            // Right Stick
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

        [HarmonyPatch(typeof(StoreGui), "SellItem")]
        [HarmonyPrefix]
        private static bool StoreGui_SellItem_Prefix(StoreGui __instance)
        {
            if (!UIManager.IsOpen()) return true;
            UIManager.SellSelectedItem(__instance);
            return false;
        }

        [HarmonyPatch(typeof(StoreGui), "OnSelectedItem")]
        [HarmonyPostfix]
        private static void StoreGui_OnSelectedItem_Postfix()
        {
            if (SuppressSellDeselect) return;

            if (UIManager.IsOpen())
            {
                UIManager.DeselectSellSide();
            }
        }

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
