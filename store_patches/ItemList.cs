using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace HaldorOverhaul
{
    public static partial class StoreGuiPatches
    {
        private static void ManualFillList(StoreGui instance, List<Trader.TradeItem> items, List<GameObject> itemList, RectTransform listRoot)
        {
            if (instance == null || items == null || itemList == null)
            {
                return;
            }

            if (items.Count == 0)
            {
                for (int i = 0; i < itemList.Count; i++)
                {
                    if (itemList[i] != null)
                        itemList[i].SetActive(false);
                }
                return;
            }

            if (itemList.Count == 0)
            {
                return;
            }

            int maxDisplayable = Mathf.Min(items.Count, itemList.Count);

            int playerCoins = GetPlayerCoins(instance);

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
                    break;
                }

                Trader.TradeItem tradeItem = items[i];
                GameObject uiElement = itemList[i];

                if (tradeItem == null)
                {
                    continue;
                }
                if (uiElement == null)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(tradeItem.m_requiredGlobalKey))
                {
                    bool hasKey = ZoneSystem.instance != null && ZoneSystem.instance.GetGlobalKey(tradeItem.m_requiredGlobalKey);

                    if (!hasKey)
                    {
                        uiElement.SetActive(false);
                        continue;
                    }
                }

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
                        string itemName = UIManager.Localize(tradeItem.m_prefab.m_itemData.m_shared.m_name);
                        if (tradeItem.m_stack > 1)
                            itemName += " x" + tradeItem.m_stack;
                        nameText.text = itemName;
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
                catch (Exception)
                {
                    if (i < 125)
                    {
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
                    }

                    if (rt != null)
                    {
                        root = rt;
                        if (_listRootField != null)
                            _listRootField.SetValue(__instance, rt);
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
                }

                if (listCount < itemCount)
                {
                    int needed = itemCount - listCount;
                    GameObject template = __instance.m_listElement;
                    Transform parent = __instance.m_listRoot;
                    if (template == null && list.Count > 0)
                        template = list[0];
                    if (parent == null)
                        parent = root;
                    if (parent == null && template != null)
                        parent = template.transform.parent;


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
    }
}
