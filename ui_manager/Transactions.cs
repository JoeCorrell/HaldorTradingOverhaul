using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace HaldorOverhaul
{
    public static partial class StoreGuiPatches
    {
        // Cache for buy message info
        private static string _pendingBuyItemName;
        private static int _pendingBuyPrice;
        private static int _pendingBuyStack;
        private static Sprite _pendingBuyIcon;
        private static int _pendingBuyCoins = -1;
        private static bool _buyAttempted = false;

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

                if (ConfigLoader.BuyEntries == null || ConfigLoader.BuyEntries.Count == 0) return;

                List<Trader.TradeItem> newItems = new List<Trader.TradeItem>();
                int skippedByKey = 0;

                foreach (var entry in ConfigLoader.BuyEntries)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.prefab)) continue;

                    if (!string.IsNullOrEmpty(entry.requiredGlobalKey))
                    {
                        bool hasKey = ZoneSystem.instance != null && ZoneSystem.instance.GetGlobalKey(entry.requiredGlobalKey);

                        if (!hasKey)
                        {
                            skippedByKey++;
                            continue;
                        }
                    }

                    UnityEngine.GameObject prefabObj = ObjectDB.instance.GetItemPrefab(entry.prefab);
                    if (prefabObj == null) continue;

                    ItemDrop itemDrop = prefabObj.GetComponent<ItemDrop>();
                    if (itemDrop == null || itemDrop.m_itemData == null) continue;

                    Trader.TradeItem tradeItem = new Trader.TradeItem
                    {
                        m_prefab = itemDrop,
                        m_price = entry.price,
                        m_stack = entry.stack,
                        m_requiredGlobalKey = ""
                    };

                    newItems.Add(tradeItem);
                }

                if (newItems.Count > 0)
                {
                    __result.Clear();
                    __result.AddRange(newItems);
                }
                else
                {
                    HaldorOverhaul.Log.LogWarning($"[GetAvailableItems] No items to add (skippedByKey={skippedByKey}), using vanilla items ({__result.Count}) for trader={traderName}");
                }
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogError($"[StoreGuiPatches] GetAvailableItems error: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(StoreGui), "SellItem")]
        [HarmonyPrefix]
        private static bool StoreGui_SellItem_Prefix(StoreGui __instance)
        {
            if (UIManager.IsOpen())
            {
                UIManager.SellSelectedItem(__instance);
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(StoreGui), "OnSelectedItem")]
        [HarmonyPostfix]
        private static void StoreGui_OnSelectedItem_Postfix()
        {
            if (!SuppressSellDeselect && UIManager.IsOpen())
                UIManager.DeselectSellSide();
        }

        private static int CountPlayerCoins(StoreGui gui)
        {
            if (gui == null || gui.m_coinPrefab == null) return -1;
            
            Player player = Player.m_localPlayer;
            if (player == null) return -1;
            
            Inventory inv = ((Humanoid)player).GetInventory();
            if (inv == null) return -1;
            
            string coinName = gui.m_coinPrefab.m_itemData?.m_shared?.m_name;
            if (string.IsNullOrEmpty(coinName)) return -1;
            
            return inv.CountItems(coinName);
        }

        [HarmonyPatch(typeof(StoreGui), "BuySelectedItem")]
        [HarmonyPrefix]
        private static void StoreGui_BuySelectedItem_Prefix(StoreGui __instance)
        {
            // Reset state
            _pendingBuyItemName = null;
            _pendingBuyPrice = 0;
            _pendingBuyStack = 0;
            _pendingBuyIcon = null;
            _pendingBuyCoins = -1;
            _buyAttempted = false;

            try
            {
                // Count coins BEFORE purchase
                _pendingBuyCoins = CountPlayerCoins(__instance);
                
                // Get selected item info
                List<Trader.TradeItem> items = GetTradeItems(__instance);
                if (items == null || items.Count == 0)
                {
                    HaldorOverhaul.Log.LogWarning("[Buy_Prefix] No trade items");
                    return;
                }

                int selectedIndex = GetSelectedItemIndex(__instance);
                if (selectedIndex < 0 || selectedIndex >= items.Count)
                {
                    HaldorOverhaul.Log.LogWarning($"[Buy_Prefix] Invalid index: {selectedIndex}, items: {items.Count}");
                    return;
                }

                Trader.TradeItem item = items[selectedIndex];
                if (item?.m_prefab?.m_itemData?.m_shared == null)
                {
                    HaldorOverhaul.Log.LogWarning("[Buy_Prefix] Invalid item data");
                    return;
                }

                _pendingBuyItemName = UIManager.Localize(item.m_prefab.m_itemData.m_shared.m_name);
                _pendingBuyPrice = item.m_price;
                _pendingBuyStack = item.m_stack;
                _buyAttempted = true;

                try { _pendingBuyIcon = item.m_prefab.m_itemData.GetIcon(); }
                catch { _pendingBuyIcon = null; }
                
                HaldorOverhaul.Log.LogInfo($"[Buy_Prefix] Attempting: {_pendingBuyItemName} x{_pendingBuyStack} for {_pendingBuyPrice}, coins before: {_pendingBuyCoins}");
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogError($"[Buy_Prefix] Error: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(StoreGui), "BuySelectedItem")]
        [HarmonyPostfix]
        private static void StoreGui_BuySelectedItem_Postfix(StoreGui __instance)
        {
            try
            {
                if (!_buyAttempted || string.IsNullOrEmpty(_pendingBuyItemName))
                {
                    HaldorOverhaul.Log.LogWarning("[Buy_Postfix] No buy was attempted");
                    return;
                }

                // Count coins AFTER purchase
                int coinsAfter = CountPlayerCoins(__instance);
                bool purchaseSucceeded = false;
                
                // Determine if purchase succeeded
                if (_pendingBuyCoins >= 0 && coinsAfter >= 0)
                {
                    // We have valid coin counts - check if they decreased
                    int expectedDecrease = _pendingBuyPrice;
                    int actualDecrease = _pendingBuyCoins - coinsAfter;
                    purchaseSucceeded = actualDecrease >= expectedDecrease;
                    HaldorOverhaul.Log.LogInfo($"[Buy_Postfix] Coins: {_pendingBuyCoins} -> {coinsAfter} (expected -{expectedDecrease}, actual -{actualDecrease})");
                }
                else
                {
                    // Fallback: assume success if we had item info (risky but better than nothing)
                    purchaseSucceeded = true;
                    HaldorOverhaul.Log.LogWarning($"[Buy_Postfix] Could not verify coins, assuming success");
                }

                if (purchaseSucceeded)
                {
                    Player player = Player.m_localPlayer;
                    if (player != null)
                    {
                        // Play sound effect
                        bool soundPlayed = false;
                        try
                        {
                            if (__instance.m_sellEffects != null && __instance.m_sellEffects.m_effectPrefabs != null && __instance.m_sellEffects.m_effectPrefabs.Length > 0)
                            {
                                __instance.m_sellEffects.Create(__instance.transform.position, Quaternion.identity, null, 1f, -1);
                                soundPlayed = true;
                                HaldorOverhaul.Log.LogInfo("[Buy_Postfix] Played m_sellEffects");
                            }
                            else
                            {
                                HaldorOverhaul.Log.LogWarning("[Buy_Postfix] m_sellEffects is null or empty");
                            }
                        }
                        catch (Exception soundEx)
                        {
                            HaldorOverhaul.Log.LogError($"[Buy_Postfix] Sound error: {soundEx.Message}");
                        }

                        // Show purchase message
                        string boughtText = UIManager.Localize("$store_bought");
                        if (string.IsNullOrEmpty(boughtText) || boughtText.StartsWith("$"))
                            boughtText = "Bought";

                        string displayName = _pendingBuyStack > 1
                            ? $"{_pendingBuyItemName} x{_pendingBuyStack}"
                            : _pendingBuyItemName;

                        ((Character)player).Message(
                            MessageHud.MessageType.TopLeft,
                            $"{boughtText} {displayName}",
                            _pendingBuyPrice,
                            _pendingBuyIcon);
                        
                        HaldorOverhaul.Log.LogInfo($"[Buy_Postfix] Purchase complete: {displayName}, sound={soundPlayed}");
                    }
                }
                else
                {
                    HaldorOverhaul.Log.LogWarning("[Buy_Postfix] Purchase failed or insufficient funds");
                }
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogError($"[Buy_Postfix] Error: {ex.Message}\n{ex.StackTrace}");
            }
            finally
            {
                // Clear state
                _pendingBuyItemName = null;
                _pendingBuyIcon = null;
                _buyAttempted = false;
            }

            if (UIManager.IsOpen())
                UIManager.FillSellableList();
        }
    }
}
