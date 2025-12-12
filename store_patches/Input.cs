using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace HaldorOverhaul
{
    public static partial class StoreGuiPatches
    {
        [HarmonyPatch(typeof(StoreGui), "Show")]
        [HarmonyPostfix]
        private static void StoreGui_Show_Postfix(StoreGui __instance)
        {
            try
            {
                if (__instance == null) return;
                CacheReflection();
                Trader trader = GetTrader(__instance);
                UIManager.OnStoreOpened(__instance);
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogError($"[StoreGuiPatches] Show error: {ex.Message}");
            }
        }

        [HarmonyPatch(typeof(StoreGui), "Hide")]
        [HarmonyPostfix]
        private static void StoreGui_Hide_Postfix() => UIManager.OnStoreClosed();

        [HarmonyPatch(typeof(StoreGui), "Update")]
        [HarmonyPostfix]
        private static void StoreGui_Update_Postfix(StoreGui __instance)
        {
            if (UIManager.IsOpen())
            {
                UIManager.UpdateCoinsDisplay(__instance);
                UIManager.RefreshSellListIfInventoryChanged();
                UIManager.UpdateGamepadHints(__instance);
            }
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

            UIManager.OnBuyItemSelected(index);
        }

        [HarmonyPatch(typeof(StoreGui), "UpdateRecipeGamepadInput")]
        [HarmonyPrefix]
        private static bool StoreGui_UpdateRecipeGamepadInput_Prefix(StoreGui __instance)
        {
            if (!UIManager.IsOpen()) return true;

            List<GameObject> buyList = GetItemList(__instance);
            if (buyList == null) return true;

            UIManager.EnsureTabFocus(__instance, buyList);

            bool lb = ZInput.GetButtonDown("JoyLB") ||
                      ZInput.GetButtonDown("JoyLBumper") ||
                      ZInput.GetButtonDown("JoyButtonLB") ||
                      ZInput.GetButtonDown("JoyL1");

            bool rb = ZInput.GetButtonDown("JoyRB") ||
                      ZInput.GetButtonDown("JoyRBumper") ||
                      ZInput.GetButtonDown("JoyButtonRB") ||
                      ZInput.GetButtonDown("JoyR1");

            if (lb)
            {
                UIManager.SwitchToBuyTab(__instance, buyList, true);
                return false;
            }

            if (rb)
            {
                UIManager.SwitchToSellTab(true);
                return false;
            }

            bool moveDown = ZInput.GetButtonDown("JoyLStickDown") || ZInput.GetButtonDown("JoyDPadDown");
            bool moveUp = ZInput.GetButtonDown("JoyLStickUp") || ZInput.GetButtonDown("JoyDPadUp");
            bool moveLeft = ZInput.GetButtonDown("JoyDPadLeft") || ZInput.GetButtonDown("JoyRStickLeft");
            bool moveRight = ZInput.GetButtonDown("JoyDPadRight") || ZInput.GetButtonDown("JoyRStickRight");

            if (moveDown)
            {
                UIManager.MoveActiveFocus(__instance, buyList, 1);
                return false;
            }

            if (moveUp)
            {
                UIManager.MoveActiveFocus(__instance, buyList, -1);
                return false;
            }

            if (moveLeft)
            {
                UIManager.SwitchToBuyTab(__instance, buyList, true);
                return false;
            }

            if (moveRight)
            {
                UIManager.SwitchToSellTab(true);
                return false;
            }

            if (ZInput.GetButtonDown("JoyButtonX"))
            {
                UIManager.ToggleFocusedCategory(__instance, buyList);
                return false;
            }

            if (ZInput.GetButtonDown("JoyButtonA"))
            {
                UIManager.ActivateFocused(__instance);
                return false;
            }

            return false;
        }
    }
}
