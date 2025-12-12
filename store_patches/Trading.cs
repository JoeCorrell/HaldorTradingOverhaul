using System;
using System.Collections.Generic;
using HarmonyLib;

namespace HaldorOverhaul
{
    public static partial class StoreGuiPatches
    {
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

        [HarmonyPatch(typeof(StoreGui), "BuySelectedItem")]
        [HarmonyPostfix]
        private static void StoreGui_BuySelectedItem_Postfix()
        {
            if (UIManager.IsOpen())
                UIManager.FillSellableList();
        }
    }
}
