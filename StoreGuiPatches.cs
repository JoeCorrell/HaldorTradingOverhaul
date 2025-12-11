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

                // Fallbacks in case field names change between game versions
                if (_itemsField == null)
                    _itemsField = FindFieldByType(storeType, typeof(List<Trader.TradeItem>), flags);
                if (_itemListField == null)
                    _itemListField = FindFieldByType(storeType, typeof(List<GameObject>), flags);
                if (_listRootField == null)
                    _listRootField = FindFieldByType(storeType, typeof(RectTransform), flags);

                HaldorOverhaul.Log.LogInfo("[StoreGuiPatches] Reflection cached successfully");
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogError($"[StoreGuiPatches] Reflection cache failed: {ex.Message}");
            }
        }

        private static FieldInfo FindFieldByType(Type type, Type targetType, BindingFlags flags)
        {
            try
            {
                return type.GetFields(flags).FirstOrDefault(f => targetType.IsAssignableFrom(f.FieldType));
            }
            catch
            {
                return null;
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
            if (gui == null) return null;
            CacheReflection();

            List<Trader.TradeItem> items = null;

            if (_itemsField != null)
            {
                try { items = (List<Trader.TradeItem>)_itemsField.GetValue(gui); }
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
                        if (fallback != null && fallback.Count > 0)
                        {
                            items = fallback;
                            if (_itemsField != null)
                                _itemsField.SetValue(gui, fallback);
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
            try { return (Trader)_traderField.GetValue(gui); }
            catch { return null; }
        }

        internal static RectTransform GetListRoot(StoreGui gui)
        {
            if (gui == null) return null;
            CacheReflection();

            RectTransform root = null;
            if (_listRootField != null)
            {
                try { root = (RectTransform)_listRootField.GetValue(gui); }
                catch { }
            }

            if (root == null)
            {
                Transform t = gui.transform.Find("ItemList/Items/ListRoot");
                if (t != null)
                {
                    root = t as RectTransform;
                    if (_listRootField != null && root != null)
                        _listRootField.SetValue(gui, root);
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

        /// <summary>
        /// Manual implementation of StoreGui.FillList to handle large item lists safely
        /// </summary>
        private static void ManualFillList(StoreGui instance, List<Trader.TradeItem> items, List<GameObject> itemList, RectTransform listRoot)
        {
            if (instance == null || items == null || itemList == null)
            {
                HaldorOverhaul.Log.LogWarning("[StoreGuiPatches] ManualFillList: null parameters, skipping");
                return;
            }

            // Validate list counts before processing
            if (items.Count == 0)
            {
                HaldorOverhaul.Log.LogDebug("[StoreGuiPatches] ManualFillList: No items to display");
                // Hide all UI elements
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

            // CRITICAL: We can only show as many items as we have UI rows
            // The items list is already filtered by global keys (boss defeats), so it only contains currently buyable items
            int maxDisplayable = Mathf.Min(items.Count, itemList.Count);

            HaldorOverhaul.Log.LogDebug($"[StoreGuiPatches] ManualFillList starting: items={items.Count}, uiElements={itemList.Count}, maxDisplayable={maxDisplayable}");

            int playerCoins = GetPlayerCoins(instance);
            float itemHeight = 0f;

            // Get item height from first element if available
            if (itemList.Count > 0 && itemList[0] != null)
            {
                RectTransform firstRt = itemList[0].transform as RectTransform;
                if (firstRt != null)
                {
                    // Force layout update to ensure rect is valid
                    UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(firstRt);
                    itemHeight = firstRt.rect.height;
                    if (itemHeight <= 0f)
                        itemHeight = 40f; // Fallback height if rect not initialized
                }
            }

            // Process only the items we have UI elements for
            for (int i = 0; i < maxDisplayable; i++)
            {
                // Extra safety: verify indices are in bounds
                if (i >= items.Count || i >= itemList.Count)
                {
                    HaldorOverhaul.Log.LogWarning($"[StoreGuiPatches] ManualFillList: Index {i} out of bounds (items={items.Count}, itemList={itemList.Count})");
                    break;
                }

                Trader.TradeItem tradeItem = items[i];
                GameObject uiElement = itemList[i];

                if (tradeItem == null || uiElement == null)
                    continue;

                try
                {
                    // Set the UI element active
                    uiElement.SetActive(true);

                    // Set position in the list (vertical layout)
                    RectTransform rt = uiElement.transform as RectTransform;
                    if (rt != null && listRoot != null)
                    {
                        rt.SetParent(listRoot, false);
                        // Vanilla uses a vertical layout with spacing
                        rt.anchoredPosition = new Vector2(0f, (float)(-i) * itemHeight);
                    }

                    // Populate UI element with item data
                    // Use GetComponentsInChildren as fallback if Find fails on cloned elements
                    UnityEngine.UI.Image iconImage = null;
                    Transform iconTransform = uiElement.transform.Find("icon");
                    if (iconTransform != null)
                        iconImage = iconTransform.GetComponent<UnityEngine.UI.Image>();
                    else
                        iconImage = uiElement.GetComponentInChildren<UnityEngine.UI.Image>();

                    if (iconImage != null && tradeItem.m_prefab != null && tradeItem.m_prefab.m_itemData != null)
                    {
                        iconImage.sprite = tradeItem.m_prefab.m_itemData.GetIcon();
                        iconImage.color = Color.white;
                    }

                    // Find name text - try multiple approaches
                    TMPro.TextMeshProUGUI nameText = null;
                    Transform nameTransform = uiElement.transform.Find("name");
                    if (nameTransform != null)
                        nameText = nameTransform.GetComponent<TMPro.TextMeshProUGUI>();

                    if (nameText == null)
                    {
                        // Fallback: search all TextMeshProUGUI components
                        TMPro.TextMeshProUGUI[] allTexts = uiElement.GetComponentsInChildren<TMPro.TextMeshProUGUI>();
                        foreach (var txt in allTexts)
                        {
                            if (txt.name == "name" || txt.gameObject.name == "name")
                            {
                                nameText = txt;
                                break;
                            }
                        }
                    }

                    if (nameText != null && tradeItem.m_prefab != null && tradeItem.m_prefab.m_itemData != null)
                    {
                        nameText.text = UIManager.Localize(tradeItem.m_prefab.m_itemData.m_shared.m_name);
                    }

                    // Find price text
                    TMPro.TextMeshProUGUI priceText = null;
                    Transform priceTransform = uiElement.transform.Find("price");
                    if (priceTransform != null)
                        priceText = priceTransform.GetComponent<TMPro.TextMeshProUGUI>();

                    if (priceText == null)
                    {
                        TMPro.TextMeshProUGUI[] allTexts = uiElement.GetComponentsInChildren<TMPro.TextMeshProUGUI>();
                        foreach (var txt in allTexts)
                        {
                            if (txt.name == "price" || txt.gameObject.name == "price")
                            {
                                priceText = txt;
                                break;
                            }
                        }
                    }

                    if (priceText != null)
                    {
                        priceText.text = tradeItem.m_price.ToString();
                        // Color based on affordability
                        priceText.color = (playerCoins >= tradeItem.m_price) ? Color.white : new Color(1f, 0f, 1f, 1f);
                    }

                    // Stack count
                    TMPro.TextMeshProUGUI stackText = null;
                    Transform stackTransform = uiElement.transform.Find("stack");
                    if (stackTransform != null)
                        stackText = stackTransform.GetComponent<TMPro.TextMeshProUGUI>();

                    if (stackText == null)
                    {
                        TMPro.TextMeshProUGUI[] allTexts = uiElement.GetComponentsInChildren<TMPro.TextMeshProUGUI>();
                        foreach (var txt in allTexts)
                        {
                            if (txt.name == "stack" || txt.gameObject.name == "stack")
                            {
                                stackText = txt;
                                break;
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

                    // Deselect by default
                    Transform selected = uiElement.transform.Find("selected");
                    if (selected != null)
                        selected.gameObject.SetActive(false);
                    else
                    {
                        // Fallback search
                        Transform[] allChildren = uiElement.GetComponentsInChildren<Transform>(true);
                        foreach (var child in allChildren)
                        {
                            if (child.name == "selected" || child.gameObject.name == "selected")
                            {
                                child.gameObject.SetActive(false);
                                break;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    HaldorOverhaul.Log.LogWarning($"[StoreGuiPatches] ManualFillList: Error processing item {i}: {ex.Message}");
                    continue;
                }
            }

            // Hide excess UI elements
            for (int j = maxDisplayable; j < itemList.Count; j++)
            {
                try
                {
                    if (itemList[j] != null)
                        itemList[j].SetActive(false);
                }
                catch { }
            }

            // Update list root height for scrolling - use actual item count for virtual scrolling
            if (listRoot != null && itemHeight > 0f)
            {
                float totalHeight = items.Count * itemHeight; // All items, not just visible
                listRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, totalHeight);
            }

            HaldorOverhaul.Log.LogInfo($"[StoreGuiPatches] ManualFillList completed: totalItems={items.Count}, displayed={maxDisplayable}, uiElements={itemList.Count}");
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

                // Ensure we have a valid root for vanilla FillList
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

                // Ensure UI pool is large enough to avoid FillList index errors when items exceed pooled rows
                // IMPORTANT: DO NOT trim the items list! The category system needs all items.
                // ManualFillList will safely handle displaying only what fits in the UI pool.
                if (listCount < itemCount)
                {
                    int needed = itemCount - listCount;
                    HaldorOverhaul.Log.LogDebug($"[StoreGuiPatches] Need more UI rows: current={listCount}, items={itemCount}, deficit={needed}");
                    GameObject template = __instance.m_listElement;
                    Transform parent = __instance.m_listRoot;
                    if (template == null && list.Count > 0)
                        template = list[0];
                    if (parent == null)
                        parent = root;
                    if (parent == null && template != null)
                        parent = template.transform.parent;

                    // Try to expand the UI pool by cloning template
                    if (template != null && parent != null)
                    {
                        for (int i = 0; i < needed; i++)
                        {
                            GameObject clone = UnityEngine.Object.Instantiate(template, parent);
                            clone.SetActive(false);
                            list.Add(clone);
                        }

                        listCount = list.Count;
                        if (_itemListField != null)
                        {
                            _itemListField.SetValue(__instance, list);
                            // Verify the field was actually set
                            List<GameObject> verify = GetItemList(__instance);
                            if (verify != null && verify.Count == listCount)
                            {
                                HaldorOverhaul.Log.LogInfo($"[StoreGuiPatches] Expanded UI pool from {listCount - needed} to {listCount} rows (verified)");
                            }
                            else
                            {
                                HaldorOverhaul.Log.LogWarning($"[StoreGuiPatches] Expanded UI pool but reflection update failed (local={listCount}, actual={verify?.Count ?? -1})");
                                // Update our local reference
                                list = verify ?? list;
                                listCount = list.Count;
                            }
                        }
                    }
                    else
                    {
                        HaldorOverhaul.Log.LogWarning($"[StoreGuiPatches] Cannot expand UI pool (template={template != null}, parent={parent != null}). Will display first {listCount} of {itemCount} items.");
                    }
                }

                // Re-verify all fields after expansion attempts
                List<GameObject> finalList = GetItemList(__instance);
                RectTransform finalRoot = GetListRoot(__instance);
                int finalListCount = finalList?.Count ?? 0;

                HaldorOverhaul.Log.LogDebug($"[StoreGuiPatches] FillList_Prefix final state: trader={trader?.m_name ?? "NULL"}, items={itemCount}, itemList={finalListCount}, root={finalRoot?.name ?? "NULL"}, initialized={_fullyInitialized}");

                // CRITICAL: Only allow vanilla FillList if ALL conditions are met:
                // 1. UI pool >= item count
                // 2. ListRoot is not null
                // 3. Reflection fields were successfully updated
                if (finalListCount >= itemCount && finalRoot != null && finalList != null)
                {
                    HaldorOverhaul.Log.LogDebug("[StoreGuiPatches] UI pool sufficient, allowing vanilla FillList to run");
                    return true; // Let vanilla FillList run
                }
                else
                {
                    HaldorOverhaul.Log.LogWarning($"[StoreGuiPatches] Using manual FillList (items={itemCount}, list={finalListCount}, root={finalRoot != null})");
                    ManualFillList(__instance, items ?? new List<Trader.TradeItem>(), finalList ?? new List<GameObject>(), finalRoot);
                    return false; // Skip vanilla FillList
                }
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogError($"[StoreGuiPatches] FillList_Prefix failed: {ex.Message}\n{ex.StackTrace}");
                return true; // Fall back to vanilla if our implementation fails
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

                    // Preserve current scroll before we rebuild categories
                    Vector2? scrollPos = UIManager.GetBuyScrollPosition(__instance);
                    float? scrollNorm = UIManager.GetBuyScrollNormalized(__instance);

                    UIManager.ApplyBuyCategories(__instance, itemList, tradeItems, listRoot);

                    if (scrollPos.HasValue || scrollNorm.HasValue)
                        UIManager.RestoreBuyScroll(__instance, scrollPos, scrollNorm);
                }

                // Fill sell list only if panel is ready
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
