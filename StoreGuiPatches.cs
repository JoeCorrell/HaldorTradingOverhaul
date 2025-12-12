using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HaldorOverhaul
{
    [HarmonyPatch]
    public static class StoreGuiPatches
    {
        private static FieldInfo _itemListField;
        private static FieldInfo _traderField;
        private static FieldInfo _itemsField;
        private static FieldInfo _listRootField;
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

                HaldorOverhaul.Log.LogInfo("[StoreGuiPatches] Reflection cached successfully");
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

                HaldorOverhaul.Log.LogInfo($"[GetAvailableItems] Checking first 10 config entries for boss keys:");
                for (int dbgIdx = 0; dbgIdx < Math.Min(10, ConfigLoader.BuyEntries.Count); dbgIdx++)
                {
                    var dbgEntry = ConfigLoader.BuyEntries[dbgIdx];
                    HaldorOverhaul.Log.LogInfo($"  [{dbgIdx}] prefab='{dbgEntry?.prefab ?? "NULL"}', requiredGlobalKey='{dbgEntry?.requiredGlobalKey ?? "NULL"}' (isNullOrEmpty={string.IsNullOrEmpty(dbgEntry?.requiredGlobalKey)})");
                }

                List<Trader.TradeItem> newItems = new List<Trader.TradeItem>();
                int skippedByKey = 0;
                int addedCount = 0;
                int entriesWithKeys = 0;

                foreach (var countEntry in ConfigLoader.BuyEntries)
                {
                    if (countEntry != null && !string.IsNullOrEmpty(countEntry.requiredGlobalKey))
                        entriesWithKeys++;
                }
                HaldorOverhaul.Log.LogInfo($"[GetAvailableItems] Config stats: total={ConfigLoader.BuyEntries.Count}, entriesWithBossKeys={entriesWithKeys}");

                foreach (var entry in ConfigLoader.BuyEntries)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.prefab)) continue;

                    bool shouldLog = !string.IsNullOrEmpty(entry.requiredGlobalKey) && skippedByKey + addedCount < 5;

                    if (!string.IsNullOrEmpty(entry.requiredGlobalKey))
                    {
                        bool hasKey = ZoneSystem.instance != null && ZoneSystem.instance.GetGlobalKey(entry.requiredGlobalKey);

                        if (shouldLog)
                        {
                            HaldorOverhaul.Log.LogInfo($"[GetAvailableItems] Item '{entry.prefab}' requires key '{entry.requiredGlobalKey}', hasKey={hasKey}, ZoneSystem={(ZoneSystem.instance != null ? "OK" : "NULL")}");
                        }

                        if (!hasKey)
                        {
                            skippedByKey++;
                            continue;
                        }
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
                        m_requiredGlobalKey = ""
                    };

                    newItems.Add(tradeItem);
                    addedCount++;
                }

                if (newItems.Count > 0)
                {
                    HaldorOverhaul.Log.LogInfo($"[GetAvailableItems] Filtering complete: configTotal={ConfigLoader.BuyEntries.Count}, skippedByKey={skippedByKey}, added={addedCount}, final={newItems.Count}");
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

        private static void ManualFillList(StoreGui instance, List<Trader.TradeItem> items, List<GameObject> itemList, RectTransform listRoot)
        {
            if (instance == null || items == null || itemList == null)
            {
                HaldorOverhaul.Log.LogWarning("[StoreGuiPatches] ManualFillList: null parameters, skipping");
                return;
            }

            if (items.Count == 0)
            {
                HaldorOverhaul.Log.LogDebug("[StoreGuiPatches] ManualFillList: No items to display");
                for (int i = 0; i < itemList.Count; i++)
                {
                    if (itemList[i] != null)
                        itemList[i].SetActive(false);
                }
                return;
            }

            if (itemList.Count == 0)
            {
                HaldorOverhaul.Log.LogWarning("[StoreGuiPatches] ManualFillList: No UI elements available");
                return;
            }

            int maxDisplayable = Mathf.Min(items.Count, itemList.Count);

            HaldorOverhaul.Log.LogInfo($"[StoreGuiPatches] ManualFillList: items={items.Count}, uiElements={itemList.Count}, maxDisplayable={maxDisplayable}");

            int playerCoins = GetPlayerCoins(instance);
            int shownCount = 0;
            int hiddenByKeyCount = 0;
            int nullItems = 0;
            int nullElements = 0;

            for (int clearIdx = 0; clearIdx < itemList.Count; clearIdx++)
            {
                if (itemList[clearIdx] == null) continue;
                Transform sel = itemList[clearIdx].transform.Find("selected");
                if (sel != null)
                    sel.gameObject.SetActive(false);
            }

            for (int i = 0; i < maxDisplayable; i++)
            {
                if (i >= items.Count || i >= itemList.Count)
                {
                    HaldorOverhaul.Log.LogWarning($"[StoreGuiPatches] ManualFillList: Index {i} out of bounds (items={items.Count}, itemList={itemList.Count})");
                    break;
                }

                Trader.TradeItem tradeItem = items[i];
                GameObject uiElement = itemList[i];

                if (tradeItem == null)
                {
                    if (i >= 119 && i < 125) HaldorOverhaul.Log.LogWarning($"[StoreGuiPatches] Item {i}: tradeItem is null");
                    nullItems++;
                    continue;
                }
                if (uiElement == null)
                {
                    if (i >= 119 && i < 125) HaldorOverhaul.Log.LogWarning($"[StoreGuiPatches] Item {i}: uiElement is null");
                    nullElements++;
                    continue;
                }

                if (i >= 118 && i < 122)
                {
                    string prefabName = tradeItem.m_prefab?.name ?? "NULL";
                    string elemName = uiElement.name ?? "NULL";
                    int childCount = uiElement.transform.childCount;
                    HaldorOverhaul.Log.LogInfo($"[StoreGuiPatches] DEBUG item {i}: prefab='{prefabName}', uiElement='{elemName}', children={childCount}");
                }

                if (!string.IsNullOrEmpty(tradeItem.m_requiredGlobalKey))
                {
                    bool hasKey = ZoneSystem.instance != null && ZoneSystem.instance.GetGlobalKey(tradeItem.m_requiredGlobalKey);
                    if (i < 5)
                    {
                        HaldorOverhaul.Log.LogInfo($"[StoreGuiPatches] Item {i} requires key '{tradeItem.m_requiredGlobalKey}', hasKey={hasKey}, ZoneSystem={(ZoneSystem.instance != null ? "OK" : "NULL")}");
                    }

                    if (!hasKey)
                    {
                        uiElement.SetActive(false);
                        hiddenByKeyCount++;
                        continue;
                    }
                }

                shownCount++;

                try
                {
                    uiElement.SetActive(true);

                    RectTransform rt = uiElement.transform as RectTransform;
                    if (rt != null && listRoot != null && rt.parent != listRoot)
                    {
                        rt.SetParent(listRoot, false);
                    }

                    UnityEngine.UI.Image iconImage = null;
                    Transform iconTransform = uiElement.transform.Find("icon");
                    if (iconTransform != null)
                        iconImage = iconTransform.GetComponent<UnityEngine.UI.Image>();

                    if (iconImage == null)
                    {
                        UnityEngine.UI.Image[] images = uiElement.GetComponentsInChildren<UnityEngine.UI.Image>(true);
                        if (images != null && images.Length > 0)
                            iconImage = images[0];
                    }

                    if (iconImage != null && tradeItem.m_prefab != null && tradeItem.m_prefab.m_itemData != null)
                    {
                        iconImage.sprite = tradeItem.m_prefab.m_itemData.GetIcon();
                        iconImage.color = Color.white;
                    }

                    TMPro.TextMeshProUGUI nameText = null;
                    Transform nameTransform = uiElement.transform.Find("name");
                    if (nameTransform != null)
                        nameText = nameTransform.GetComponent<TMPro.TextMeshProUGUI>();

                    if (nameText == null)
                    {
                        TMPro.TextMeshProUGUI[] allTexts = uiElement.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true);
                        if (allTexts != null)
                        {
                            foreach (var txt in allTexts)
                            {
                                if (txt != null && txt.gameObject.name == "name")
                                {
                                    nameText = txt;
                                    break;
                                }
                            }
                        }
                    }

                    if (nameText != null && tradeItem.m_prefab != null && tradeItem.m_prefab.m_itemData != null)
                    {
                        nameText.text = UIManager.Localize(tradeItem.m_prefab.m_itemData.m_shared.m_name);
                    }

                    TMPro.TextMeshProUGUI priceText = null;
                    Transform priceTransform = uiElement.transform.Find("price");
                    if (priceTransform != null)
                        priceText = priceTransform.GetComponent<TMPro.TextMeshProUGUI>();

                    if (priceText == null)
                    {
                        TMPro.TextMeshProUGUI[] allTexts = uiElement.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true);
                        if (allTexts != null)
                        {
                            foreach (var txt in allTexts)
                            {
                                if (txt != null && txt.gameObject.name == "price")
                                {
                                    priceText = txt;
                                    break;
                                }
                            }
                        }
                    }

                    if (priceText != null)
                    {
                        priceText.text = tradeItem.m_price.ToString();
                        priceText.color = (playerCoins >= tradeItem.m_price) ? Color.white : new Color(1f, 0f, 1f, 1f);
                    }

                    TMPro.TextMeshProUGUI stackText = null;
                    Transform stackTransform = uiElement.transform.Find("stack");
                    if (stackTransform != null)
                        stackText = stackTransform.GetComponent<TMPro.TextMeshProUGUI>();

                    if (stackText == null)
                    {
                        TMPro.TextMeshProUGUI[] allTexts = uiElement.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true);
                        if (allTexts != null)
                        {
                            foreach (var txt in allTexts)
                            {
                                if (txt != null && txt.gameObject.name == "stack")
                                {
                                    stackText = txt;
                                    break;
                                }
                            }
                        }
                    }

                    if (stackText != null)
                    {
                        if (tradeItem.m_stack > 1)
                        {
                            stackText.gameObject.SetActive(true);
                            stackText.text = tradeItem.m_stack.ToString();
                        }
                        else
                        {
                            stackText.gameObject.SetActive(false);
                        }
                    }

                    Transform selected = uiElement.transform.Find("selected");
                    if (selected != null)
                    {
                        selected.gameObject.SetActive(false);
                    }

                    // Add click handler for mouse support
                    UnityEngine.UI.Button button = uiElement.GetComponent<UnityEngine.UI.Button>();
                    if (button != null)
                    {
                        button.onClick.RemoveAllListeners();
                        int capturedIndex = i;
                        button.onClick.AddListener(() => InvokeSelectItem(instance, capturedIndex, false));
                    }
                }
                catch (Exception ex)
                {
                    if (i < 125)
                    {
                        HaldorOverhaul.Log.LogWarning($"[StoreGuiPatches] ManualFillList: Error processing item {i}: {ex.Message}");
                    }
                    continue;
                }
            }

            for (int j = maxDisplayable; j < itemList.Count; j++)
            {
                try
                {
                    if (itemList[j] != null)
                        itemList[j].SetActive(false);
                }
                catch { }
            }

            HaldorOverhaul.Log.LogInfo($"[StoreGuiPatches] ManualFillList completed: totalItems={items.Count}, shown={shownCount}, hiddenByKey={hiddenByKeyCount}, uiElements={itemList.Count}, nullItems={nullItems}, nullElements={nullElements}");
        }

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
        private static void StoreGui_Hide_Postfix() => UIManager.OnStoreClosed();

        [HarmonyPatch(typeof(StoreGui), "Update")]
        [HarmonyPostfix]
        private static void StoreGui_Update_Postfix(StoreGui __instance)
        {
            if (UIManager.IsOpen())
            {
                HaldorOverhaul.Log.LogDebug("[StoreGuiPatches] Update_Postfix: UI open, refreshing coins/sell list check");
                UIManager.UpdateCoinsDisplay(__instance);
                UIManager.RefreshSellListIfInventoryChanged();
                UIManager.UpdateGamepadHints(__instance);
            }
        }

        [HarmonyPatch(typeof(StoreGui), "FillList")]
        [HarmonyPrefix]
        private static bool StoreGui_FillList_Prefix(StoreGui __instance)
        {
            try
            {
                CacheReflection();
                List<Trader.TradeItem> items = GetTradeItems(__instance);
                List<GameObject> list = GetItemList(__instance);
                RectTransform root = GetListRoot(__instance);
                Trader trader = GetTrader(__instance);

                // Ensure we have collections to avoid null refs
                if (items == null)
                {
                    items = new List<Trader.TradeItem>();
                    if (_itemsField != null)
                        _itemsField.SetValue(__instance, items);
                }
                if (list == null)
                {
                    list = new List<GameObject>();
                    if (_itemListField != null)
                        _itemListField.SetValue(__instance, list);
                    HaldorOverhaul.Log.LogInfo("[StoreGuiPatches] FillList_Prefix: m_itemList was null, initialized empty list");
                }
                if (root == null && __instance != null)
                {
                    Transform t = __instance.transform.Find("ItemList/Items/ListRoot");
                    RectTransform rt = t as RectTransform;
                    if (rt == null)
                        rt = __instance.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(r => string.Equals(r.name, "ListRoot", StringComparison.OrdinalIgnoreCase));

                    if (rt == null && __instance.m_listElement != null)
                        rt = __instance.m_listElement.transform.parent as RectTransform;

                    if (rt == null)
                    {
                        // Create a new ListRoot under Items to avoid null crashes in vanilla FillList
                        Transform itemsTransform = __instance.transform.Find("ItemList/Items");
                        if (itemsTransform == null)
                            itemsTransform = __instance.transform.Find("ItemList");

                        GameObject go = new GameObject("ListRoot", typeof(RectTransform));
                        RectTransform created = go.GetComponent<RectTransform>();
                        go.transform.SetParent(itemsTransform != null ? itemsTransform : __instance.transform, false);
                        created.anchorMin = new Vector2(0f, 1f);
                        created.anchorMax = new Vector2(1f, 1f);
                        created.pivot = new Vector2(0.5f, 1f);
                        rt = created;
                        HaldorOverhaul.Log.LogWarning("[StoreGuiPatches] FillList_Prefix: listRoot not found; created new RectTransform");
                    }

                    if (rt != null)
                    {
                        root = rt;
                        if (_listRootField != null)
                            _listRootField.SetValue(__instance, rt);
                        HaldorOverhaul.Log.LogWarning("[StoreGuiPatches] FillList_Prefix: listRoot was null, set via transform lookup");
                    }
                }

                int itemCount = items.Count;
                int listCount = list.Count;

                if (root == null)
                {
                    GameObject go = new GameObject("ListRoot_Fallback", typeof(RectTransform));
                    RectTransform created = go.GetComponent<RectTransform>();
                    go.transform.SetParent(__instance.transform, false);
                    created.anchorMin = new Vector2(0f, 1f);
                    created.anchorMax = new Vector2(1f, 1f);
                    created.pivot = new Vector2(0.5f, 1f);
                    root = created;
                    if (_listRootField != null)
                        _listRootField.SetValue(__instance, created);
                    HaldorOverhaul.Log.LogWarning("[StoreGuiPatches] FillList_Prefix: listRoot still null; created fallback root");
                }

                if (listCount < itemCount)
                {
                    int needed = itemCount - listCount;
                    HaldorOverhaul.Log.LogInfo($"[StoreGuiPatches] POOL EXPANSION NEEDED: current={listCount}, items={itemCount}, deficit={needed}");
                    GameObject template = __instance.m_listElement;
                    Transform parent = __instance.m_listRoot;
                    if (template == null && list.Count > 0)
                        template = list[0];
                    if (parent == null)
                        parent = root;
                    if (parent == null && template != null)
                        parent = template.transform.parent;

                    HaldorOverhaul.Log.LogInfo($"[StoreGuiPatches] Pool expansion: template={template?.name ?? "NULL"}, parent={parent?.name ?? "NULL"}");

                    if (template != null && parent != null)
                    {
                        int beforeCount = list.Count;
                        for (int i = 0; i < needed; i++)
                        {
                            try
                            {
                                GameObject clone = UnityEngine.Object.Instantiate(template, parent);
                                clone.name = $"StoreElement_Clone_{beforeCount + i}";
                                clone.SetActive(false);

                                Transform selectedTransform = clone.transform.Find("selected");
                                if (selectedTransform != null)
                                    selectedTransform.gameObject.SetActive(false);
                                    
                                list.Add(clone);
                            }
                            catch (Exception cloneEx)
                            {
                                HaldorOverhaul.Log.LogError($"[StoreGuiPatches] Failed to clone element {i}: {cloneEx.Message}");
                                break;
                            }
                        }

                        listCount = list.Count;
                        if (_itemListField != null)
                        {
                            _itemListField.SetValue(__instance, list);
                            List<GameObject> verify = GetItemList(__instance);
                            if (verify != null && verify.Count == listCount)
                            {
                                HaldorOverhaul.Log.LogInfo($"[StoreGuiPatches] POOL EXPANDED: {beforeCount} -> {listCount} rows (verified)");
                            }
                            else
                            {
                                HaldorOverhaul.Log.LogWarning($"[StoreGuiPatches] Pool expanded but reflection update failed (local={listCount}, actual={verify?.Count ?? -1})");
                                list = verify ?? list;
                                listCount = list.Count;
                            }
                        }
                        else
                        {
                            HaldorOverhaul.Log.LogWarning($"[StoreGuiPatches] Pool expanded locally but _itemListField is null, cannot update StoreGui");
                        }
                    }
                    else
                    {
                        HaldorOverhaul.Log.LogError($"[StoreGuiPatches] CANNOT EXPAND POOL (template={template != null}, parent={parent != null}). Will display first {listCount} of {itemCount} items.");
                    }
                }
                else
                {
                    HaldorOverhaul.Log.LogInfo($"[StoreGuiPatches] Pool size OK: {listCount} rows for {itemCount} items");
                }

                List<GameObject> finalList = GetItemList(__instance);
                RectTransform finalRoot = GetListRoot(__instance);
                int finalListCount = finalList?.Count ?? 0;

                HaldorOverhaul.Log.LogInfo($"[StoreGuiPatches] FillList_Prefix final state: trader={trader?.m_name ?? "NULL"}, items={itemCount}, itemList={finalListCount}, root={finalRoot?.name ?? "NULL"}, initialized={_fullyInitialized}");

                if (finalList != list)
                {
                    HaldorOverhaul.Log.LogWarning($"[StoreGuiPatches] List reference mismatch! local={list?.Count ?? -1}, fromReflection={finalListCount}");
                    finalList = list;
                    finalListCount = list?.Count ?? 0;
                }

                HaldorOverhaul.Log.LogInfo($"[StoreGuiPatches] Calling ManualFillList: items={items?.Count ?? 0}, uiElements={finalListCount}");
                ManualFillList(__instance, items ?? new List<Trader.TradeItem>(), finalList ?? new List<GameObject>(), finalRoot);
                return false;
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogError($"[StoreGuiPatches] FillList_Prefix failed: {ex.Message}\n{ex.StackTrace}");
                return true;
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

                foreach (GameObject item in itemList)
                {
                    if (item == null) continue;
                    Component tooltip = item.GetComponent("UITooltip");
                    if (tooltip != null)
                        UnityEngine.Object.Destroy(tooltip);
                }

                if (_fullyInitialized)
                {
                    List<Trader.TradeItem> tradeItems = GetTradeItems(__instance);
                    RectTransform listRoot = GetListRoot(__instance);
                    HaldorOverhaul.Log.LogInfo($"[StoreGuiPatches] Calling ApplyBuyCategories: listRoot={listRoot?.name ?? "NULL"}, tradeItems={tradeItems?.Count ?? -1}");

                    Vector2? scrollPos = UIManager.GetBuyScrollPosition(__instance);
                    float? scrollNorm = UIManager.GetBuyScrollNormalized(__instance);

                    UIManager.ApplyBuyCategories(__instance, itemList, tradeItems, listRoot);

                    if (scrollPos.HasValue || scrollNorm.HasValue)
                        UIManager.RestoreBuyScroll(__instance, scrollPos, scrollNorm);
                }

                if (_fullyInitialized && UIManager.IsOpen())
                {
                    UIManager.FillSellableList();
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
                return null;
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
