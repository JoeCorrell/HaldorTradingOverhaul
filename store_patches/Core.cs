using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HaldorOverhaul
{
    [HarmonyPatch]
    public static partial class StoreGuiPatches
    {
        private static FieldInfo _itemListField;
        private static FieldInfo _traderField;
        private static FieldInfo _itemsField;
        private static FieldInfo _listRootField;
        private static FieldInfo _selectedItemField;
        private static MethodInfo _getPlayerCoinsMethod;
        private static MethodInfo _selectItemMethod;
        private static MethodInfo _buySelectedItemMethod;
        private static bool _reflectionCached;

        internal static bool SuppressSellDeselect = false;
        private static bool _fullyInitialized = false;

        internal static void ResetInitialization() => _fullyInitialized = false;
        internal static void MarkInitialized() => _fullyInitialized = true;
        internal static bool IsInitialized() => _fullyInitialized;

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
                _selectedItemField = storeType.GetField("m_selectedItem", flags);
                _getPlayerCoinsMethod = storeType.GetMethod("GetPlayerCoins", flags);
                _selectItemMethod = storeType.GetMethod("SelectItem", flags, null,
                    new[] { typeof(int), typeof(bool) }, null);
                _buySelectedItemMethod = storeType.GetMethod("BuySelectedItem", flags);

                // Fallbacks in case field names change between game versions
                if (_itemsField == null)
                    _itemsField = FindFieldByType(storeType, typeof(List<Trader.TradeItem>), flags);
                if (_itemListField == null)
                    _itemListField = FindFieldByType(storeType, typeof(List<GameObject>), flags);
                if (_listRootField == null)
                    _listRootField = FindFieldByType(storeType, typeof(RectTransform), flags);
                if (_buySelectedItemMethod == null)
                    _buySelectedItemMethod = storeType.GetMethods(flags).FirstOrDefault(m => m.Name.IndexOf("BuySelected", StringComparison.OrdinalIgnoreCase) >= 0 && m.GetParameters().Length == 0);

            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogError($"[StoreGuiPatches] Reflection cache failed: {ex.Message}");
            }
        }

        private static FieldInfo FindFieldByType(Type type, Type targetType, BindingFlags flags)
        {
            try { return type.GetFields(flags).FirstOrDefault(f => targetType.IsAssignableFrom(f.FieldType)); }
            catch { return null; }
        }

        internal static List<GameObject> GetItemList(StoreGui gui)
        {
            if (_itemListField == null || gui == null) return null;
            try { return _itemListField.GetValue(gui) as List<GameObject>; }
            catch { return null; }
        }

        internal static List<Trader.TradeItem> GetTradeItems(StoreGui gui)
        {
            if (gui == null) return null;
            CacheReflection();

            List<Trader.TradeItem> items = null;
            if (_itemsField != null)
            {
                try { items = _itemsField.GetValue(gui) as List<Trader.TradeItem>; }
                catch { }
            }

            if (items == null || items.Count == 0)
            {
                Trader trader = GetTrader(gui);
                if (trader != null)
                {
                    try
                    {
                        List<Trader.TradeItem> fallback = trader.GetAvailableItems();
                        if (fallback?.Count > 0)
                        {
                            items = fallback;
                            _itemsField?.SetValue(gui, fallback);
                        }
                    }
                    catch { }
                }
            }
            return items;
        }

        internal static Trader GetTrader(StoreGui gui)
        {
            if (_traderField == null || gui == null) return null;
            try { return _traderField.GetValue(gui) as Trader; }
            catch { return null; }
        }

        internal static RectTransform GetListRoot(StoreGui gui)
        {
            if (gui == null) return null;
            CacheReflection();

            RectTransform root = null;
            if (_listRootField != null)
            {
                try { root = _listRootField.GetValue(gui) as RectTransform; }
                catch { }
            }

            if (root == null)
            {
                Transform t = gui.transform.Find("ItemList/Items/ListRoot");
                if (t is RectTransform rt)
                {
                    root = rt;
                    _listRootField?.SetValue(gui, rt);
                }
            }
            return root;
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

        internal static void InvokeBuySelectedItem(StoreGui gui)
        {
            if (gui == null) return;
            CacheReflection();

            if (_buySelectedItemMethod != null)
            {
                try { _buySelectedItemMethod.Invoke(gui, null); }
                catch { }
            }
        }

        internal static int GetSelectedItemIndex(StoreGui gui)
        {
            if (gui == null) return -1;
            CacheReflection();

            if (_selectedItemField != null)
            {
                try { return (int)_selectedItemField.GetValue(gui); }
                catch { }
            }
            return -1;
        }
    }
}
