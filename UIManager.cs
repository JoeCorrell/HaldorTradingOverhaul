using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HaldorOverhaul
{
    internal static class UIManager
    {
        private const float PositionDelta = 35f;
        private const float SellPanelOffset = 250f;
        private static readonly HashSet<int> AdjustedStores = new HashSet<int>();

        // UI References
        private static GameObject _sellPanel;
        private static Button _sellButton;
        private static RectTransform _sellListRoot;
        private static GameObject _sellListElementPrefab;
        private static ScrollRectEnsureVisible _sellItemEnsureVisible;
        private static TMP_Text _playerCoinsText;
        private static int _lastInventoryHash = -1;

        // List sizing
        private static float _itemSpacing;
        private static float _itemListBaseSize;

        // State
        internal static readonly List<GameObject> SellItemList = new List<GameObject>();
        internal static readonly List<SellRow> SellRows = new List<SellRow>();
        private static readonly List<GameObject> _sellCategoryHeaders = new List<GameObject>();
        private static readonly List<string> _sellCategoryOrder = new List<string>();
        private static readonly Dictionary<string, GameObject> _sellHeaderLookup = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, bool> _sellCategoryCollapsed = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<GameObject> _buyCategoryHeaders = new List<GameObject>();
        private static readonly List<string> _buyCategoryOrder = new List<string>();
        private static readonly Dictionary<string, GameObject> _buyHeaderLookup = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, bool> _buyCategoryCollapsed = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<int> _hiddenBuyIndices = new HashSet<int>();
        private static readonly List<string> _buyIndexCategories = new List<string>();
        private static readonly string[] _categoryBuckets = new[]
        {
            "Weapons",
            "Armor",
            "Shields",
            "Ammo",
            "Consumables",
            "Materials",
            "Utility",
            "Trophies",
            "Crafting",
            "Misc"
        };
        private static int _selectedSellIndex = -1;
        private static StoreGui _currentStore;
        private static TMP_Text _gamepadHintText;
        private static bool _sellInProgress = false;

        private enum ActiveTab
        {
            Buy,
            Sell
        }

        private static ActiveTab _activeTab = ActiveTab.Buy;
        private static string _focusedBuyHeader;
        private static int _focusedBuyIndex = -1;
        private static string _focusedSellHeader;

        // Localization cache
        private static MethodInfo _localizeMethod;
        private static object _localizationInstance;
        private static bool _localizationCached;

        internal sealed class SellRow
        {
            public ItemDrop.ItemData Item;
            public int TotalPrice;
            public int Stack;
            public GameObject RowObject;
            public string Category;
        }

        private sealed class SellCandidate
        {
            public ItemDrop.ItemData Item;
            public int Price;
            public string Category;
        }

        private sealed class NavigationEntry
        {
            public string Category;
            public int Index;
            public bool IsHeader;
        }

        private static void CacheLocalization()
        {
            if (_localizationCached) return;
            _localizationCached = true;

            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type locType = asm.GetType("Localization");
                    if (locType != null)
                    {
                        PropertyInfo instanceProp = locType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static);
                        _localizationInstance = instanceProp?.GetValue(null);

                        if (_localizationInstance == null)
                        {
                            FieldInfo instanceField = locType.GetField("instance", BindingFlags.Public | BindingFlags.Static);
                            _localizationInstance = instanceField?.GetValue(null);
                        }

                        if (_localizationInstance != null)
                        {
                            _localizeMethod = locType.GetMethod("Localize", new[] { typeof(string) });
                        }
                        break;
                    }
                }
            }
            catch { }
        }

        private static bool UsingGamepad()
        {
            try { return ZInput.IsGamepadActive(); }
            catch { return false; }
        }

        private static void SetActiveTab(ActiveTab tab)
        {
            _activeTab = tab;
            UpdateGamepadHints(_currentStore);
        }

        internal static bool IsOpen()
        {
            try
            {
                // Check for null or destroyed Unity object
                if (_sellPanel == null)
                {
                    HaldorOverhaul.Log.LogDebug("[UIManager] IsOpen: _sellPanel is null");
                    return false;
                }
                // Unity's implicit bool conversion handles destroyed objects
                if (!_sellPanel)
                {
                    HaldorOverhaul.Log.LogDebug("[UIManager] IsOpen: _sellPanel is destroyed");
                    return false;
                }
                bool active = _sellPanel.activeInHierarchy;
                HaldorOverhaul.Log.LogDebug($"[UIManager] IsOpen: activeInHierarchy={active}");
                return active;
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogDebug($"[UIManager] IsOpen exception: {ex.Message}");
                return false;
            }
        }

        internal static int GetSelectedSellIndex()
        {
            return _selectedSellIndex;
        }

        internal static void OnStoreOpened(StoreGui gui)
        {
            if (gui == null || Player.m_localPlayer == null) return;

            CacheLocalization();
            SetActiveTab(ActiveTab.Buy);
            _focusedBuyHeader = null;
            _focusedSellHeader = null;
            _focusedBuyIndex = -1;

            bool needsRecreate = !StoreGuiPatches.IsInitialized();
            HaldorOverhaul.Log.LogDebug($"[UIManager] OnStoreOpened: needsRecreate={needsRecreate}, existingPanel={_sellPanel != null}, storeId={gui?.GetInstanceID() ?? -1}");

            if (_sellPanel == null || !_sellPanel)
            {
                needsRecreate = true;
            }
            else
            {
                try
                {
                    Transform panelTransform = _sellPanel.transform;
                    Transform parent = panelTransform?.parent;
                    if (panelTransform == null || parent == null || parent != gui.m_rootPanel.transform)
                    {
                        HaldorOverhaul.Log.LogInfo("[UIManager] Detected stale sell panel, recreating...");
                        needsRecreate = true;
                    }
                    else if (_sellListRoot == null || !_sellListRoot ||
                             _sellListElementPrefab == null || !_sellListElementPrefab ||
                             _sellButton == null || !_sellButton)
                    {
                        HaldorOverhaul.Log.LogInfo("[UIManager] Missing sell UI references, recreating...");
                        needsRecreate = true;
                    }
                }
                catch
                {
                    needsRecreate = true;
                }
            }

            if (needsRecreate)
            {
                ResetUIReferences();
                InitSellPanel(gui);
            }
            else
            {
                HaldorOverhaul.Log.LogDebug("[UIManager] OnStoreOpened: reusing existing sell panel");
            }

            _currentStore = gui;

            if (_sellPanel != null)
            {
                try { _sellPanel.SetActive(true); }
                catch { }
            }

            FillSellableList();
            UpdateCoinsDisplay(gui);
            UpdateGamepadHints(gui);
        }

        /// <summary>
        /// Reset all UI references when panel needs to be recreated.
        /// </summary>
        private static void ResetUIReferences()
        {
            HaldorOverhaul.Log.LogDebug("[UIManager] ResetUIReferences start");
            if (_sellPanel != null)
                UnityEngine.Object.Destroy(_sellPanel);

            _sellPanel = null;
            _sellButton = null;
            _sellListRoot = null;
            _sellListElementPrefab = null;
            _sellItemEnsureVisible = null;
            _playerCoinsText = null;
            SellItemList.Clear();
            SellRows.Clear();
            ClearCategoryHeaders(_sellCategoryHeaders, _sellHeaderLookup);
            ClearCategoryHeaders(_buyCategoryHeaders, _buyHeaderLookup);
            _sellCategoryOrder.Clear();
            _buyCategoryOrder.Clear();
            _sellCategoryCollapsed.Clear();
            _buyCategoryCollapsed.Clear();
            _hiddenBuyIndices.Clear();
            _buyIndexCategories.Clear();
            _selectedSellIndex = -1;
            _lastInventoryHash = -1;
            _currentStore = null;
            _sellInProgress = false;
            _focusedBuyHeader = null;
            _focusedSellHeader = null;
            _focusedBuyIndex = -1;
            _activeTab = ActiveTab.Buy;

            if (_gamepadHintText != null)
                UnityEngine.Object.Destroy(_gamepadHintText.gameObject);
            _gamepadHintText = null;

            // Also reset patch initialization flag
            StoreGuiPatches.ResetInitialization();
            HaldorOverhaul.Log.LogDebug("[UIManager] ResetUIReferences complete");
        }

        internal static void OnStoreClosed()
        {
            ResetUIReferences();
        }

        private static void InitSellPanel(StoreGui gui)
        {
            try
            {
                if (gui == null || gui.m_rootPanel == null || gui.m_listElement == null) return;

                _itemSpacing = gui.m_itemSpacing;

                int guiId = gui.GetInstanceID();
                bool alreadyAdjusted = AdjustedStores.Contains(guiId);

                try
                {
                    FieldInfo baseSizeField = typeof(StoreGui).GetField("m_itemlistBaseSize",
                        BindingFlags.NonPublic | BindingFlags.Instance);
                    _itemListBaseSize = baseSizeField != null ? (float)baseSizeField.GetValue(gui) : 300f;
                }
                catch { _itemListBaseSize = 300f; }

                // Clone buy panel
                _sellPanel = UnityEngine.Object.Instantiate(gui.m_rootPanel, gui.m_rootPanel.transform);
                _sellPanel.name = "StoreSell";
                _sellPanel.SetActive(true);
                _sellPanel.transform.localPosition = new Vector3(SellPanelOffset, 0f, 0f);

                if (!alreadyAdjusted)
                {
                    RectTransform rootRect = gui.m_rootPanel.GetComponent<RectTransform>();
                    rootRect.sizeDelta += new Vector2(0f, PositionDelta);

                    RectTransform listElementRect = gui.m_listElement.GetComponent<RectTransform>();
                    listElementRect.localPosition -= new Vector3(0f, PositionDelta, 0f);

                    Transform buyItemList = gui.m_rootPanel.transform.Find("ItemList");
                    if (buyItemList != null)
                        buyItemList.localPosition -= new Vector3(0f, PositionDelta, 0f);

                    Transform buyCoins = gui.m_rootPanel.transform.Find("coins");
                    if (buyCoins != null)
                        buyCoins.gameObject.SetActive(false);

                    Transform buyBorder = gui.m_rootPanel.transform.Find("border (1)");
                    if (buyBorder != null)
                    {
                        RectTransform borderRect = buyBorder.GetComponent<RectTransform>();
                        if (borderRect != null)
                            borderRect.anchorMax = new Vector2(2f, 1f);
                    }

                    AdjustedStores.Add(guiId);
                }

                // Remove duplicate elements
                DestroyChildSafe(_sellPanel.transform, "SellPanel");
                DestroyChildSafe(_sellPanel.transform, "border (1)");
                DestroyChildSafe(_sellPanel.transform, "bkg");

            // Align sell panel elements to match current buy panel positions
            Transform buyItemListAlign = gui.m_rootPanel.transform.Find("ItemList");
            Transform sellItemListTransform = _sellPanel.transform.Find("ItemList");
            if (sellItemListTransform != null && buyItemListAlign != null)
                sellItemListTransform.localPosition = buyItemListAlign.localPosition;

            Transform buyCoinsAlign = gui.m_rootPanel.transform.Find("coins");
            Transform sellCoins = _sellPanel.transform.Find("coins");
                if (sellCoins != null)
                {
                    sellCoins.gameObject.SetActive(true);

                    if (buyCoinsAlign != null)
                        sellCoins.localPosition = buyCoinsAlign.localPosition;

                    Transform coinsText = sellCoins.Find("coins");
                    if (coinsText != null)
                        _playerCoinsText = coinsText.GetComponent<TMP_Text>();
                    else
                        HaldorOverhaul.Log.LogWarning("[UIManager] InitSellPanel: coins text missing in sell panel");
                }
                else
                {
                    HaldorOverhaul.Log.LogWarning("[UIManager] InitSellPanel: could not find sell coins container");
                }

                // Get sell list components (fall back to deep search so layout changes don't break us)
                Transform sellItems = _sellPanel.transform.Find("ItemList/Items") ??
                                      FindChildRecursive(_sellPanel.transform, "Items");
                if (sellItems == null)
                {
                    HaldorOverhaul.Log.LogError("[UIManager] InitSellPanel failed: could not find Items container");
                    return;
                }

                Transform listRootTransform = sellItems.Find("ListRoot") ??
                                              FindChildRecursive(_sellPanel.transform, "ListRoot");
                Transform listElementTransform = sellItems.Find("ItemElement") ??
                                                 FindChildRecursive(_sellPanel.transform, "ItemElement");

                if (listRootTransform == null || listElementTransform == null)
                {
                    HaldorOverhaul.Log.LogError("[UIManager] InitSellPanel failed: ListRoot/ItemElement missing");
                    return;
                }

                _sellListRoot = listRootTransform.GetComponent<RectTransform>();
                _sellListElementPrefab = listElementTransform.gameObject;
                _sellItemEnsureVisible = sellItems.GetComponent<ScrollRectEnsureVisible>();

                _sellListElementPrefab.SetActive(false);

                // Clear cloned items
                for (int i = _sellListRoot.childCount - 1; i >= 0; i--)
                {
                    Transform child = _sellListRoot.GetChild(i);
                    if (child.gameObject != _sellListElementPrefab)
                        UnityEngine.Object.Destroy(child.gameObject);
                }

                // Set headers
                Transform buyTopic = gui.m_rootPanel.transform.Find("topic");
                if (buyTopic != null)
                {
                    TMP_Text buyHeader = buyTopic.GetComponent<TMP_Text>();
                    if (buyHeader != null)
                        buyHeader.text = "Buy";
                }

                Transform sellTopic = _sellPanel.transform.Find("topic");
                if (sellTopic != null)
                {
                    TMP_Text sellHeader = sellTopic.GetComponent<TMP_Text>();
                    if (sellHeader != null)
                        sellHeader.text = "Sell";
                }

                // Setup sell button
            Transform sellButtonTransform = _sellPanel.transform.Find("BuyButton");
            if (sellButtonTransform != null)
            {
                // Align sell button position with the buy button to avoid drift on reopen
                Transform buyButtonTransform = gui.m_rootPanel.transform.Find("BuyButton");
                if (buyButtonTransform != null)
                {
                    sellButtonTransform.localPosition = buyButtonTransform.localPosition;
                }
                else
                {
                    sellButtonTransform.localPosition -= new Vector3(0f, PositionDelta, 0f);
                }

                Transform textTransform = sellButtonTransform.Find("Text");
                if (textTransform != null)
                {
                    TMP_Text buttonLabel = textTransform.GetComponent<TMP_Text>();
                    if (buttonLabel != null)
                        buttonLabel.text = "Sell";
                }

                UIGamePad gamepad = sellButtonTransform.GetComponent<UIGamePad>();
                if (gamepad != null)
                    gamepad.m_zinputKey = ""; // prevent duplicate gamepad invoke; handled manually

                _sellButton = sellButtonTransform.GetComponent<Button>();
                if (_sellButton != null)
                {
                    _sellButton.onClick.RemoveAllListeners();
                        _sellButton.onClick.AddListener(OnSellButtonClicked);
                        _sellButton.interactable = false;
                    }
                }

                HaldorOverhaul.Log.LogInfo("[UIManager] Sell panel initialized");

                // Mark as initialized so patches start working
                StoreGuiPatches.MarkInitialized();
                HaldorOverhaul.Log.LogInfo("[UIManager] Marked as initialized");

                // Apply buy categories directly to the existing item list
                // (FillList already ran once before init, so items exist)
                try
                {
                    List<GameObject> buyList = StoreGuiPatches.GetItemList(gui);
                    List<Trader.TradeItem> tradeItems = StoreGuiPatches.GetTradeItems(gui);
                    RectTransform listRoot = StoreGuiPatches.GetListRoot(gui);
                    
                    HaldorOverhaul.Log.LogInfo($"[UIManager] Applying buy categories: buyList={buyList?.Count ?? -1}, tradeItems={tradeItems?.Count ?? -1}, listRoot={listRoot?.name ?? "NULL"}");
                    
                    if (buyList != null && buyList.Count > 0)
                    {
                        Vector2? scrollPos = GetBuyScrollPosition(gui);
                        float? scrollNorm = GetBuyScrollNormalized(gui);
                        ApplyBuyCategories(gui, buyList, tradeItems, listRoot);
                        if (scrollPos.HasValue || scrollNorm.HasValue)
                            RestoreBuyScroll(gui, scrollPos, scrollNorm);
                    }
                }
                catch (Exception ex)
                {
                    HaldorOverhaul.Log.LogError($"[UIManager] ApplyBuyCategories error: {ex.Message}");
                }
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogError($"[UIManager] InitSellPanel error: {ex.Message}");
                ResetUIReferences();
            }
        }

        private static void ClearCategoryHeaders(List<GameObject> headers, Dictionary<string, GameObject> lookup)
        {
            if (headers != null)
            {
                for (int i = headers.Count - 1; i >= 0; i--)
                {
                    GameObject header = headers[i];
                    if (header != null)
                        UnityEngine.Object.Destroy(header);
                }
                headers.Clear();
            }

            lookup?.Clear();
        }

        private static string GetItemCategory(ItemDrop.ItemData item)
        {
            if (item == null || item.m_shared == null)
                return "Misc";

            string typeName = item.m_shared.m_itemType.ToString();
            if (string.IsNullOrEmpty(typeName))
                return "Misc";

            string category = typeName switch
            {
                "OneHandedWeapon" => "Weapons",
                "TwoHandedWeapon" => "Weapons",
                "Bow" => "Weapons",
                "Tool" => "Utility",
                "Shield" => "Shields",
                "Helmet" => "Armor",
                "Chest" => "Armor",
                "Legs" => "Armor",
                "Shoulder" => "Armor",
                "Utility" => "Utility",
                "Ammo" => "Ammo",
                "Consumable" => "Consumables",
                "Trophie" => "Trophies",
                _ => typeName
            };

            if (category.IndexOf("Weapon", StringComparison.OrdinalIgnoreCase) >= 0)
                category = "Weapons";
            else if (category.IndexOf("Armor", StringComparison.OrdinalIgnoreCase) >= 0)
                category = "Armor";
            else if (category.IndexOf("Shield", StringComparison.OrdinalIgnoreCase) >= 0)
                category = "Shields";
            else if (category.IndexOf("Ammo", StringComparison.OrdinalIgnoreCase) >= 0)
                category = "Ammo";
            else if (category.IndexOf("Consum", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     category.IndexOf("Food", StringComparison.OrdinalIgnoreCase) >= 0)
                category = "Consumables";
            else if (category.IndexOf("Material", StringComparison.OrdinalIgnoreCase) >= 0)
                category = "Materials";
            else if (category.IndexOf("Utility", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     category.IndexOf("Tool", StringComparison.OrdinalIgnoreCase) >= 0)
                category = "Utility";
            else if (category.IndexOf("Troph", StringComparison.OrdinalIgnoreCase) >= 0)
                category = "Trophies";

            // Clamp to our bucket list
            foreach (string bucket in _categoryBuckets)
            {
                if (string.Equals(category, bucket, StringComparison.OrdinalIgnoreCase))
                    return bucket;
            }

            return "Misc";
        }

        private static string GetCategoryHeaderLabel(string category, bool collapsed)
        {
            return (collapsed ? "[+] " : "[-] ") + category;
        }

        private static GameObject CreateCategoryHeader(GameObject prefab, Transform parent, string category,
            bool collapsed, bool isSell)
        {
            if (prefab == null || parent == null) return null;

            GameObject header = UnityEngine.Object.Instantiate(prefab, parent);
            header.SetActive(true);
            header.name = (isSell ? "SellCategory_" : "BuyCategory_") + category;

            Transform iconTransform = header.transform.Find("icon");
            if (iconTransform != null)
                iconTransform.gameObject.SetActive(false);

            Transform coinTransform = header.transform.Find("coin_bkg");
            if (coinTransform != null)
                coinTransform.gameObject.SetActive(false);

            Transform quality = header.transform.Find("quality");
            if (quality != null)
                quality.gameObject.SetActive(false);

            Transform selected = header.transform.Find("selected");
            if (selected != null)
                selected.gameObject.SetActive(false);

            TMP_Text nameText = header.transform.Find("name")?.GetComponent<TMP_Text>();
            if (nameText != null)
                nameText.text = GetCategoryHeaderLabel(category, collapsed);
            else
                HaldorOverhaul.Log.LogWarning($"[UIManager] CreateCategoryHeader: name text missing for {category}");

            Button button = header.GetComponent<Button>();
            if (button != null)
            {
                button.onClick.RemoveAllListeners();
                if (isSell)
                    button.onClick.AddListener(() => ToggleSellCategory(category));
                else
                    button.onClick.AddListener(() => ToggleBuyCategory(category));
                button.interactable = true;
            }

            return header;
        }

        private static void UpdateHeaderLabel(GameObject header, string category, bool collapsed)
        {
            if (header == null) return;
            TMP_Text nameText = header.transform.Find("name")?.GetComponent<TMP_Text>();
            if (nameText != null)
                nameText.text = GetCategoryHeaderLabel(category, collapsed);
        }

        private static void PositionRow(RectTransform rect, float offset, int visualIndex)
        {
            if (rect == null) return;
            rect.anchoredPosition = new Vector2(offset, visualIndex * -_itemSpacing - offset);
        }

        private static void MarkHeaderSelected(Dictionary<string, GameObject> lookup, string category)
        {
            if (lookup == null) return;

            foreach (KeyValuePair<string, GameObject> kvp in lookup)
            {
                GameObject header = kvp.Value;
                if (header == null) continue;

                Transform selected = header.transform.Find("selected");
                if (selected != null)
                {
                    bool match = !string.IsNullOrEmpty(category) &&
                                 string.Equals(category, kvp.Key, StringComparison.OrdinalIgnoreCase);
                    selected.gameObject.SetActive(match);
                }
            }
        }

        private static void DestroyChildSafe(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child != null)
                UnityEngine.Object.Destroy(child.gameObject);
        }

        private static void ClearBuyItemSelection(List<GameObject> buyList = null)
        {
            buyList ??= _currentStore != null ? StoreGuiPatches.GetItemList(_currentStore) : null;
            if (buyList == null) return;

            for (int i = 0; i < buyList.Count; i++)
            {
                GameObject row = buyList[i];
                if (row == null) continue;
                Transform selected = row.transform.Find("selected");
                if (selected != null)
                    selected.gameObject.SetActive(false);
            }
        }

        private static void NormalizeBuySelection(List<GameObject> buyList, int targetIndex = -1)
        {
            if (buyList == null) return;

            if (targetIndex < 0)
                targetIndex = FindSelectedBuyIndex(buyList);

            for (int i = 0; i < buyList.Count; i++)
            {
                GameObject row = buyList[i];
                if (row == null) continue;
                Transform selected = row.transform.Find("selected");
                if (selected != null)
                    selected.gameObject.SetActive(i == targetIndex);
            }
        }

        private static Transform FindChildRecursive(Transform root, string name)
        {
            if (root == null || string.IsNullOrEmpty(name)) return null;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (string.Equals(child.name, name, StringComparison.OrdinalIgnoreCase))
                    return child;

                Transform found = FindChildRecursive(child, name);
                if (found != null)
                    return found;
            }

            return null;
        }

        internal static void FillSellableList()
        {
            HaldorOverhaul.Log.LogDebug("[UIManager] FillSellableList start");
            Vector2? scrollPos = GetSellScrollPosition();
            float? scrollNorm = GetSellScrollNormalized();
            // CRITICAL: Save selection BEFORE clearing
            int savedSelectionIndex = _selectedSellIndex;

            ClearSellList();

            if (_sellListRoot == null || _sellListElementPrefab == null || _currentStore == null)
            {
                HaldorOverhaul.Log.LogWarning($"[UIManager] FillSellableList aborted: listRoot={_sellListRoot != null}, prefab={_sellListElementPrefab != null}, store={_currentStore != null}");
                return;
            }

            Player player = Player.m_localPlayer;
            if (player == null)
            {
                HaldorOverhaul.Log.LogWarning("[UIManager] FillSellableList aborted: local player missing");
                return;
            }

            Inventory inv = ((Humanoid)player).GetInventory();
            if (inv == null)
            {
                HaldorOverhaul.Log.LogWarning("[UIManager] FillSellableList aborted: inventory missing");
                return;
            }

            List<ItemDrop.ItemData> allItems = inv.GetAllItems();
            int inventoryHash = CalculateInventoryHash(allItems);

            if (allItems == null || allItems.Count == 0)
            {
                HaldorOverhaul.Log.LogDebug("[UIManager] FillSellableList: no items to sell");
                _lastInventoryHash = inventoryHash;
                return;
            }

            string coinName = _currentStore.m_coinPrefab?.m_itemData?.m_shared?.m_name;
            HaldorOverhaul.Log.LogDebug($"[UIManager] FillSellableList: inventoryCount={allItems.Count}, coinName={coinName ?? "NULL"}");

            var sellConfigByPrefab = ConfigLoader.SellEntries
                .Where(e => !string.IsNullOrEmpty(e.prefab))
                .GroupBy(e => e.prefab, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            List<SellCandidate> candidates = new List<SellCandidate>();

            foreach (ItemDrop.ItemData item in allItems)
            {
                if (item == null || item.m_shared == null) continue;
                if (!string.IsNullOrEmpty(coinName) && item.m_shared.m_name == coinName) continue;

                string prefabName = item.m_dropPrefab != null ? item.m_dropPrefab.name : null;

                if (string.IsNullOrEmpty(prefabName))
                {
                    string sharedName = item.m_shared.m_name;
                    if (!string.IsNullOrEmpty(sharedName))
                    {
                        if (sharedName.StartsWith("$item_"))
                            prefabName = sharedName.Substring(6);
                        else if (sharedName.StartsWith("$"))
                            prefabName = sharedName.Substring(1);
                        else
                            prefabName = sharedName;
                    }
                }

                if (string.IsNullOrEmpty(prefabName)) continue;
                if (!sellConfigByPrefab.TryGetValue(prefabName, out TradeEntry entry)) continue;

                int totalPrice = CalculateSellPrice(entry, item.m_stack);
                if (totalPrice <= 0) continue;

                candidates.Add(new SellCandidate
                {
                    Item = item,
                    Price = totalPrice,
                    Category = GetItemCategory(item)
                });
            }

            HaldorOverhaul.Log.LogDebug($"[UIManager] FillSellableList: candidates={candidates.Count}");

            foreach (SellCandidate candidate in candidates)
            {
                AddSellRow(candidate.Item, candidate.Price, candidate.Category);
            }

            RelayoutSellList(true);

            // CRITICAL: Restore selection AFTER rebuilding
            if (savedSelectionIndex >= 0 && SellRows.Count > 0)
            {
                int restoredIndex = Mathf.Min(savedSelectionIndex, SellRows.Count - 1);
                SelectSellItemInternal(restoredIndex, false);
            }

            HaldorOverhaul.Log.LogDebug($"[UIManager] Filled sell list with {SellRows.Count} items");
            _lastInventoryHash = inventoryHash;

            if (scrollPos.HasValue || scrollNorm.HasValue)
                RestoreSellScroll(scrollPos, scrollNorm);
        }

        private static int CalculateSellPrice(TradeEntry entry, int stackSize)
        {
            int groupSize = Mathf.Max(1, entry.stack);
            float pricePerItem = (float)entry.price / groupSize;
            return Mathf.Max(1, Mathf.RoundToInt(pricePerItem * stackSize));
        }

        private static void AddSellRow(ItemDrop.ItemData item, int price, string category)
        {
            if (_sellListElementPrefab == null || _sellListRoot == null || _currentStore == null) return;

            GameObject element = UnityEngine.Object.Instantiate(_sellListElementPrefab, _sellListRoot);
            element.SetActive(true);

            RectTransform rowRect = element.transform as RectTransform;
            int index = SellRows.Count;

            float listWidth = _currentStore.m_listRoot.rect.width;
            float rowWidth = rowRect.rect.width;
            float offset = (listWidth - rowWidth) / 2f;
            rowRect.anchoredPosition = new Vector2(offset, index * -_itemSpacing - offset);

            // Icon
            Transform iconTransform = element.transform.Find("icon");
            if (iconTransform != null)
            {
                Image icon = iconTransform.GetComponent<Image>();
                if (icon != null)
                {
                    try { icon.sprite = item.GetIcon(); }
                    catch { }
                }
            }

            // Name
            Transform nameTransform = element.transform.Find("name");
            if (nameTransform != null)
            {
                TMP_Text nameText = nameTransform.GetComponent<TMP_Text>();
                if (nameText != null)
                {
                    string text = Localize(item.m_shared.m_name);
                    if (item.m_stack > 1)
                        text += " x" + item.m_stack;
                    nameText.text = text;
                }
            }

            // Price
            Transform priceTransform = element.transform.Find("coin_bkg/price");
            if (priceTransform != null)
            {
                TMP_Text priceText = priceTransform.GetComponent<TMP_Text>();
                if (priceText != null)
                    priceText.text = price.ToString();
            }

            // Disable tooltip
            Component tooltip = element.GetComponent("UITooltip");
            if (tooltip != null)
                UnityEngine.Object.Destroy(tooltip);

            // Setup click handler
            Button button = element.GetComponent<Button>();
            if (button != null)
            {
                button.onClick.RemoveAllListeners();
                int capturedIndex = index;
                button.onClick.AddListener(() => OnSellItemClicked(capturedIndex));
            }

            SellItemList.Add(element);
            SellRows.Add(new SellRow
            {
                Item = item,
                TotalPrice = price,
                Stack = item.m_stack,
                RowObject = element,
                Category = category
            });
        }

        private static bool IsSellIndexVisible(int index)
        {
            if (index < 0 || index >= SellRows.Count) return false;

            string category = SellRows[index]?.Category ?? "";
            bool collapsed = _sellCategoryCollapsed.TryGetValue(category, out bool state) && state;
            return !collapsed;
        }

        private static int FindNearestVisibleSellIndex(int index)
        {
            if (SellRows.Count == 0) return -1;
            if (IsSellIndexVisible(index)) return index;

            for (int offset = 1; offset < SellRows.Count; offset++)
            {
                int down = index + offset;
                if (down < SellRows.Count && IsSellIndexVisible(down))
                    return down;

                int up = index - offset;
                if (up >= 0 && IsSellIndexVisible(up))
                    return up;
            }

            return -1;
        }

        private static void RelayoutSellList(bool rebuildHeaders)
        {
            if (_sellListRoot == null || _sellListElementPrefab == null) return;

            if (rebuildHeaders)
            {
                ClearCategoryHeaders(_sellCategoryHeaders, _sellHeaderLookup);
                _sellCategoryOrder.Clear();

                // Ensure all buckets exist and default to collapsed
                foreach (string bucket in _categoryBuckets)
                {
                    if (!_sellCategoryCollapsed.ContainsKey(bucket))
                        _sellCategoryCollapsed[bucket] = true;
                    _sellCategoryOrder.Add(bucket);
                }

                foreach (SellRow row in SellRows)
                {
                    if (row == null || string.IsNullOrEmpty(row.Category)) continue;
                    if (!_sellCategoryCollapsed.ContainsKey(row.Category))
                        _sellCategoryCollapsed[row.Category] = true;
                    if (!_sellCategoryOrder.Contains(row.Category))
                        _sellCategoryOrder.Add(row.Category);
                }

                HaldorOverhaul.Log.LogDebug($"[UIManager] RelayoutSellList: buckets={_sellCategoryOrder.Count}, rows={SellRows.Count}");

                foreach (string category in _sellCategoryOrder)
                {
                    bool collapsed = _sellCategoryCollapsed.TryGetValue(category, out bool state) && state;
                    GameObject header = CreateCategoryHeader(_sellListElementPrefab, _sellListRoot, category, collapsed, true);
                    if (header != null)
                    {
                        _sellCategoryHeaders.Add(header);
                        _sellHeaderLookup[category] = header;
                    }
                    else
                    {
                        HaldorOverhaul.Log.LogWarning($"[UIManager] RelayoutSellList failed to create header for {category}");
                    }
                }
            }

            float listWidth = _currentStore != null && _currentStore.m_listRoot != null
                ? _currentStore.m_listRoot.rect.width
                : _sellListRoot.rect.width;

            RectTransform prefabRect = _sellListElementPrefab.GetComponent<RectTransform>();
            float rowWidth = prefabRect != null ? prefabRect.rect.width : listWidth;
            float offset = (listWidth - rowWidth) / 2f;

            int visualIndex = 0;

            foreach (string category in _sellCategoryOrder)
            {
                bool collapsed = _sellCategoryCollapsed.TryGetValue(category, out bool state) && state;
                if (_sellHeaderLookup.TryGetValue(category, out GameObject header) && header != null)
                {
                    header.SetActive(true);
                    UpdateHeaderLabel(header, category, collapsed);
                    PositionRow(header.transform as RectTransform, offset, visualIndex);
                    visualIndex++;
                }

                for (int i = 0; i < SellRows.Count; i++)
                {
                    SellRow row = SellRows[i];
                    if (row == null || string.IsNullOrEmpty(row.Category)) continue;
                    if (!string.Equals(row.Category, category, StringComparison.OrdinalIgnoreCase)) continue;

                    GameObject go = row.RowObject;
                    if (go == null) continue;

                    bool visible = !collapsed;
                    go.SetActive(visible);

                    Transform selected = go.transform.Find("selected");
                    if (selected != null)
                        selected.gameObject.SetActive(visible && i == _selectedSellIndex);

                    if (visible)
                    {
                        PositionRow(go.transform as RectTransform, offset, visualIndex);
                        visualIndex++;
                    }
                }
            }

            float contentHeight = visualIndex * _itemSpacing;
            float listHeight = Mathf.Max(_itemListBaseSize, contentHeight);
            _sellListRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, listHeight);

            if (_selectedSellIndex >= 0 && !IsSellIndexVisible(_selectedSellIndex))
            {
                int nextIndex = FindNearestVisibleSellIndex(_selectedSellIndex);
                SelectSellItemInternal(nextIndex, false);
            }

            if (_selectedSellIndex >= 0)
            {
                _focusedSellHeader = null;
                MarkHeaderSelected(_sellHeaderLookup, null);
            }
            else if (!string.IsNullOrEmpty(_focusedSellHeader))
            {
                MarkHeaderSelected(_sellHeaderLookup, _focusedSellHeader);
            }
        }

        private static void ToggleSellCategory(string category)
        {
            if (string.IsNullOrEmpty(category)) return;

            bool collapsed = _sellCategoryCollapsed.TryGetValue(category, out bool state) && state;
            _sellCategoryCollapsed[category] = !collapsed;
            HaldorOverhaul.Log.LogDebug($"[UIManager] ToggleSellCategory: {category} -> {!collapsed}");

            SetActiveTab(ActiveTab.Sell);
            _focusedSellHeader = category;
            MarkHeaderSelected(_sellHeaderLookup, category);
            RelayoutSellList(false);
            RestoreSellScroll(GetSellScrollPosition(), GetSellScrollNormalized());
        }

        private static void ClearSellList()
        {
            foreach (GameObject go in SellItemList)
            {
                if (go != null)
                    UnityEngine.Object.Destroy(go);
            }

            SellItemList.Clear();
            SellRows.Clear();
            ClearCategoryHeaders(_sellCategoryHeaders, _sellHeaderLookup);
            _sellCategoryOrder.Clear();
            // Keep collapse state so user choice persists while UI is open
            _selectedSellIndex = -1;
            _focusedSellHeader = null;
            MarkHeaderSelected(_sellHeaderLookup, null);

            if (_sellButton != null)
                _sellButton.interactable = false;

            HaldorOverhaul.Log.LogDebug("[UIManager] ClearSellList complete");
        }

        private static void OnSellItemClicked(int index)
        {
            HaldorOverhaul.Log.LogInfo($"[UIManager] Sell item clicked: index={index}");
            SelectSellItem(index, false);
        }

        /// <summary>
        /// Public method that also deselects buy side
        /// </summary>
        internal static void SelectSellItem(int index, bool center)
        {
            // Deselect buy side when selecting sell side
            if (index >= 0)
            {
                DeselectBuySide();
            }

            SelectSellItemInternal(index, center);
        }

        /// <summary>
        /// Internal method that doesn't touch buy side - used for restoring selection
        /// </summary>
        private static void SelectSellItemInternal(int index, bool center)
        {
            if (SellItemList.Count == 0)
                index = -1;
            else if (index >= 0)
            {
                index = Mathf.Clamp(index, 0, SellItemList.Count - 1);
                index = FindNearestVisibleSellIndex(index);
            }

            center = center || index == 0;
            _selectedSellIndex = index;
            if (index >= 0)
            {
                _focusedSellHeader = null;
                MarkHeaderSelected(_sellHeaderLookup, null);
                SetActiveTab(ActiveTab.Sell);
            }

            // Update visuals
            for (int i = 0; i < SellItemList.Count; i++)
            {
                GameObject row = SellItemList[i];
                if (row == null) continue;

                Transform selected = row.transform.Find("selected");
                if (selected != null)
                    selected.gameObject.SetActive(i == index);
            }

            // Scroll
            if (center && index >= 0 && index < SellItemList.Count && _sellItemEnsureVisible != null)
            {
                RectTransform itemRect = SellItemList[index].transform as RectTransform;
                if (itemRect != null)
                    _sellItemEnsureVisible.CenterOnItem(itemRect);
            }

            // Update button
            if (_sellButton != null)
                _sellButton.interactable = index >= 0;

            HaldorOverhaul.Log.LogDebug($"[UIManager] Selection: index={_selectedSellIndex}, interactable={_sellButton?.interactable}");
            if (index < 0)
                HaldorOverhaul.Log.LogDebug("[UIManager] No sell selection available after SelectSellItemInternal");
        }

        internal static void DeselectSellSide()
        {
            _selectedSellIndex = -1;
            _focusedSellHeader = null;
            MarkHeaderSelected(_sellHeaderLookup, null);

            for (int i = 0; i < SellItemList.Count; i++)
            {
                GameObject row = SellItemList[i];
                if (row == null) continue;

                Transform selected = row.transform.Find("selected");
                if (selected != null)
                    selected.gameObject.SetActive(false);
            }

            if (_sellButton != null)
                _sellButton.interactable = false;
        }

        internal static void DeselectBuySide()
        {
            if (_currentStore == null) return;
            _focusedBuyHeader = null;
            _focusedBuyIndex = -1;
            MarkHeaderSelected(_buyHeaderLookup, null);
            ClearBuyItemSelection();
            StoreGuiPatches.InvokeSelectItem(_currentStore, -1, false);
        }

        internal static void OnBuyItemSelected(int index)
        {
            _focusedBuyHeader = null;
            _focusedBuyIndex = index;
            MarkHeaderSelected(_buyHeaderLookup, null);
            if (index >= 0)
                SetActiveTab(ActiveTab.Buy);
        }

        private static void OnSellButtonClicked()
        {
            HaldorOverhaul.Log.LogInfo($"[UIManager] Sell button clicked! Index={_selectedSellIndex}");
            SellSelectedItem(_currentStore);
        }

        internal static void SellSelectedItem(StoreGui store)
        {
            if (store == null) return;
            if (SellRows.Count == 0) return;
            if (_sellInProgress) return;

            SetActiveTab(ActiveTab.Sell);
            int index = _selectedSellIndex;

            // Fallback: scan for visual selection
            if (index < 0 || index >= SellRows.Count)
            {
                for (int i = 0; i < SellItemList.Count; i++)
                {
                    GameObject rowGo = SellItemList[i];
                    if (rowGo == null) continue;

                    Transform selected = rowGo.transform.Find("selected");
                    if (selected != null && selected.gameObject.activeSelf)
                    {
                        index = i;
                        break;
                    }
                }
            }

            if (index < 0 || index >= SellRows.Count)
            {
                HaldorOverhaul.Log.LogWarning($"[UIManager] Invalid sell index: {index}");
                return;
            }

            Player player = Player.m_localPlayer;
            if (player == null) return;

            Inventory inv = ((Humanoid)player).GetInventory();
            if (inv == null) return;

            SellRow row = SellRows[index];
            if (row == null || row.Item == null) return;

            ItemDrop coinPrefab = store.m_coinPrefab;
            if (coinPrefab == null) return;

            int previousIndex = index;
            string itemName = Localize(row.Item.m_shared.m_name);
            int sellPrice = row.TotalPrice;

            Sprite itemIcon = null;
            try { itemIcon = row.Item.GetIcon(); }
            catch { }

            HaldorOverhaul.Log.LogInfo($"[UIManager] Selling '{itemName}' for {sellPrice} coins");

            _sellInProgress = true;
            try
            {
                bool removed = inv.RemoveItem(row.Item);
                if (!removed)
                {
                    HaldorOverhaul.Log.LogWarning("[UIManager] Failed to remove item");
                    return;
                }

                string coinPrefabName = coinPrefab.gameObject.name;
                inv.AddItem(coinPrefabName, sellPrice, coinPrefab.m_itemData.m_quality,
                    coinPrefab.m_itemData.m_variant, 0L, "", false);

                if (store.m_sellEffects != null)
                    store.m_sellEffects.Create(store.transform.position, Quaternion.identity, null, 1f, -1);

                string soldText = Localize("$msg_sold");
                ((Character)player).Message(MessageHud.MessageType.TopLeft, soldText + " " + itemName, sellPrice, itemIcon);

                HaldorOverhaul.Log.LogInfo($"[UIManager] Successfully sold '{itemName}'");

                // Refresh and restore selection
                FillSellableList();

                if (SellRows.Count > 0)
                    SelectSellItemInternal(Mathf.Min(previousIndex, SellRows.Count - 1), false);
            }
            finally
            {
                _sellInProgress = false;
            }

        }

        internal static void UpdateCoinsDisplay(StoreGui gui)
        {
            if (_playerCoinsText == null || gui == null) return;

            try
            {
                int coins = StoreGuiPatches.GetPlayerCoins(gui);
                _playerCoinsText.text = coins.ToString();
            }
            catch { }
        }

        internal static void ResetBuyListScroll(StoreGui gui)
        {
            if (gui == null || gui.m_rootPanel == null) return;

            Transform items = gui.m_rootPanel.transform.Find("ItemList/Items");
            if (items == null) return;

            ScrollRect scroll = items.GetComponent<ScrollRect>();
            if (scroll == null) return;

            scroll.velocity = Vector2.zero;

            if (scroll.content != null)
            {
                Vector2 pos = scroll.content.anchoredPosition;
                scroll.content.anchoredPosition = new Vector2(pos.x, scroll.content.anchoredPosition.y);
            }

            // Preserve user scroll; do not force verticalNormalizedPosition
        }

        internal static Vector2? GetBuyScrollPosition(StoreGui gui)
        {
            ScrollRect scroll = GetBuyScrollRect(gui);
            return scroll != null && scroll.content != null ? scroll.content.anchoredPosition : (Vector2?)null;
        }

        internal static float? GetBuyScrollNormalized(StoreGui gui)
        {
            ScrollRect scroll = GetBuyScrollRect(gui);
            return scroll != null ? scroll.verticalNormalizedPosition : (float?)null;
        }

        internal static void RestoreBuyScroll(StoreGui gui, Vector2? anchored, float? normalized)
        {
            ScrollRect scroll = GetBuyScrollRect(gui);
            if (scroll == null) return;

            if (anchored.HasValue && scroll.content != null)
                scroll.content.anchoredPosition = anchored.Value;

            if (normalized.HasValue)
                scroll.verticalNormalizedPosition = normalized.Value;
        }

        private static ScrollRect GetBuyScrollRect(StoreGui gui)
        {
            if (gui == null || gui.m_rootPanel == null) return null;

            Transform items = gui.m_rootPanel.transform.Find("ItemList/Items");
            if (items == null) return null;

            return items.GetComponent<ScrollRect>();
        }

        private static ScrollRect GetSellScrollRect()
        {
            if (_sellListRoot != null)
            {
                ScrollRect sr = _sellListRoot.parent?.GetComponent<ScrollRect>();
                if (sr != null) return sr;
            }

            if (_sellItemEnsureVisible != null)
            {
                ScrollRect sr = _sellItemEnsureVisible.GetComponent<ScrollRect>();
                if (sr != null) return sr;
            }

            return null;
        }

        private static Vector2? GetSellScrollPosition()
        {
            ScrollRect scroll = GetSellScrollRect();
            return scroll != null && scroll.content != null ? scroll.content.anchoredPosition : (Vector2?)null;
        }

        private static float? GetSellScrollNormalized()
        {
            ScrollRect scroll = GetSellScrollRect();
            return scroll != null ? scroll.verticalNormalizedPosition : (float?)null;
        }

        private static void RestoreSellScroll(Vector2? anchored, float? normalized)
        {
            ScrollRect scroll = GetSellScrollRect();
            if (scroll == null) return;

            if (anchored.HasValue && scroll.content != null)
                scroll.content.anchoredPosition = anchored.Value;

            if (normalized.HasValue)
                scroll.verticalNormalizedPosition = normalized.Value;
        }

        internal static void UpdateGamepadHints(StoreGui gui)
        {
            if (gui == null)
                return;

            if (!UsingGamepad())
            {
                if (_gamepadHintText != null)
                    _gamepadHintText.gameObject.SetActive(false);
                return;
            }

            EnsureGamepadHint(gui);
            if (_gamepadHintText == null)
                return;

            _gamepadHintText.gameObject.SetActive(true);
            string action = _activeTab == ActiveTab.Sell ? "A: Sell" : "A: Buy";
            _gamepadHintText.text = $"LB: Buy tab  RB: Sell tab  LS/D-Pad: Navigate  X: Toggle category  {action}";
        }

        private static void EnsureGamepadHint(StoreGui gui)
        {
            if (_gamepadHintText != null || gui == null || gui.m_rootPanel == null)
                return;

            TMP_Text template = gui.m_rootPanel.transform.Find("topic")?.GetComponent<TMP_Text>();
            if (template == null && _sellPanel != null)
                template = _sellPanel.transform.Find("topic")?.GetComponent<TMP_Text>();

            if (template == null)
                return;

            _gamepadHintText = UnityEngine.Object.Instantiate(template, gui.m_rootPanel.transform);
            _gamepadHintText.name = "GamepadHints";
            _gamepadHintText.text = "";

            RectTransform rt = _gamepadHintText.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, -30f);
            _gamepadHintText.alignment = TextAlignmentOptions.Center;
            _gamepadHintText.fontSize = Mathf.Max(14f, template.fontSize - 2f);
        }

        private static string GetBuyCategoryForIndex(int index)
        {
            if (index < 0) return null;
            if (_buyIndexCategories != null && index < _buyIndexCategories.Count)
                return _buyIndexCategories[index];
            return null;
        }

        private static List<NavigationEntry> BuildBuyNavigation(List<GameObject> buyList)
        {
            List<NavigationEntry> entries = new List<NavigationEntry>();
            if (buyList == null || buyList.Count == 0) return entries;

            foreach (string category in _buyCategoryOrder)
            {
                if (_buyHeaderLookup.TryGetValue(category, out GameObject header) && header != null)
                {
                    entries.Add(new NavigationEntry { Category = category, Index = -1, IsHeader = true });
                }

                bool collapsed = _buyCategoryCollapsed.TryGetValue(category, out bool state) && state;
                if (collapsed) continue;

                for (int i = 0; i < buyList.Count; i++)
                {
                    if (!IsBuyIndexVisible(i, buyList.Count)) continue;
                    string itemCategory = GetBuyCategoryForIndex(i);
                    if (!string.Equals(itemCategory, category, StringComparison.OrdinalIgnoreCase)) continue;

                    entries.Add(new NavigationEntry { Category = category, Index = i, IsHeader = false });
                }
            }

            return entries;
        }

        private static List<NavigationEntry> BuildSellNavigation()
        {
            List<NavigationEntry> entries = new List<NavigationEntry>();

            foreach (string category in _sellCategoryOrder)
            {
                if (_sellHeaderLookup.TryGetValue(category, out GameObject header) && header != null)
                {
                    entries.Add(new NavigationEntry { Category = category, Index = -1, IsHeader = true });
                }

                bool collapsed = _sellCategoryCollapsed.TryGetValue(category, out bool state) && state;
                for (int i = 0; i < SellRows.Count; i++)
                {
                    SellRow row = SellRows[i];
                    if (row == null) continue;
                    if (!string.Equals(row.Category, category, StringComparison.OrdinalIgnoreCase)) continue;
                    if (collapsed) continue;

                    entries.Add(new NavigationEntry { Category = category, Index = i, IsHeader = false });
                }
            }

            return entries;
        }

        private static int FindCurrentBuyNavigationIndex(List<NavigationEntry> entries, List<GameObject> buyList)
        {
            if (entries == null || entries.Count == 0) return -1;

            if (!string.IsNullOrEmpty(_focusedBuyHeader))
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    NavigationEntry entry = entries[i];
                    if (entry.IsHeader && string.Equals(entry.Category, _focusedBuyHeader, StringComparison.OrdinalIgnoreCase))
                        return i;
                }
            }

            if (_focusedBuyIndex >= 0)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    NavigationEntry entry = entries[i];
                    if (!entry.IsHeader && entry.Index == _focusedBuyIndex)
                        return i;
                }
            }

            int selected = FindSelectedBuyIndex(buyList);
            if (selected >= 0)
            {
                _focusedBuyIndex = selected;
                for (int i = 0; i < entries.Count; i++)
                {
                    NavigationEntry entry = entries[i];
                    if (!entry.IsHeader && entry.Index == selected)
                        return i;
                }
            }

            return -1;
        }

        private static int FindCurrentSellNavigationIndex(List<NavigationEntry> entries)
        {
            if (entries == null || entries.Count == 0) return -1;

            if (!string.IsNullOrEmpty(_focusedSellHeader))
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    NavigationEntry entry = entries[i];
                    if (entry.IsHeader && string.Equals(entry.Category, _focusedSellHeader, StringComparison.OrdinalIgnoreCase))
                        return i;
                }
            }

            if (_selectedSellIndex >= 0)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    NavigationEntry entry = entries[i];
                    if (!entry.IsHeader && entry.Index == _selectedSellIndex)
                        return i;
                }
            }

            return -1;
        }

        private static void FocusBuyEntry(StoreGui gui, NavigationEntry entry, bool center)
        {
            if (entry == null || gui == null) return;

            SetActiveTab(ActiveTab.Buy);

            if (entry.IsHeader)
            {
                _focusedBuyHeader = entry.Category;
                _focusedBuyIndex = -1;
                MarkHeaderSelected(_buyHeaderLookup, entry.Category);
                ClearBuyItemSelection(StoreGuiPatches.GetItemList(gui));
            }
            else
            {
                _focusedBuyHeader = null;
                _focusedBuyIndex = entry.Index;
                MarkHeaderSelected(_buyHeaderLookup, null);
                StoreGuiPatches.InvokeSelectItem(gui, entry.Index, center);
                NormalizeBuySelection(StoreGuiPatches.GetItemList(gui), entry.Index);
            }
        }

        private static void FocusSellEntry(NavigationEntry entry, bool center)
        {
            if (entry == null) return;

            SetActiveTab(ActiveTab.Sell);

            if (entry.IsHeader)
            {
                _focusedSellHeader = entry.Category;
                MarkHeaderSelected(_sellHeaderLookup, entry.Category);
                SelectSellItemInternal(-1, center);
            }
            else
            {
                _focusedSellHeader = null;
                MarkHeaderSelected(_sellHeaderLookup, null);
                SelectSellItem(entry.Index, center);
            }
        }

        internal static void SwitchToBuyTab(StoreGui gui, List<GameObject> buyList, bool centerOnSelect)
        {
            DeselectSellSide();
            SetActiveTab(ActiveTab.Buy);
            EnsureBuyTabFocus(gui, buyList);

            if (_focusedBuyIndex >= 0)
            {
                StoreGuiPatches.InvokeSelectItem(gui, _focusedBuyIndex, centerOnSelect);
                NormalizeBuySelection(buyList, _focusedBuyIndex);
            }
            else if (!string.IsNullOrEmpty(_focusedBuyHeader))
                MarkHeaderSelected(_buyHeaderLookup, _focusedBuyHeader);
        }

        internal static void SwitchToSellTab(bool centerOnSelect)
        {
            DeselectBuySide();
            SetActiveTab(ActiveTab.Sell);
            EnsureSellTabFocus();

            if (_selectedSellIndex >= 0)
                SelectSellItemInternal(_selectedSellIndex, centerOnSelect);
            else if (!string.IsNullOrEmpty(_focusedSellHeader))
                MarkHeaderSelected(_sellHeaderLookup, _focusedSellHeader);
        }

        internal static void EnsureTabFocus(StoreGui gui, List<GameObject> buyList)
        {
            if (_activeTab == ActiveTab.Sell)
                EnsureSellTabFocus();
            else
            {
                // Clear stray sell selection highlight while focusing buy tab
                MarkHeaderSelected(_sellHeaderLookup, null);
                _focusedSellHeader = null;
                _selectedSellIndex = -1;
                EnsureBuyTabFocus(gui, buyList);
            }
        }

        private static void EnsureBuyTabFocus(StoreGui gui, List<GameObject> buyList)
        {
            List<NavigationEntry> entries = BuildBuyNavigation(buyList);
            if (entries.Count == 0) return;

            int currentIndex = FindCurrentBuyNavigationIndex(entries, buyList);
            if (currentIndex >= 0)
            {
                FocusBuyEntry(gui, entries[currentIndex], false);
                return;
            }

            FocusBuyEntry(gui, entries[0], false);
        }

        private static void EnsureSellTabFocus()
        {
            List<NavigationEntry> entries = BuildSellNavigation();
            if (entries.Count == 0) return;

            int currentIndex = FindCurrentSellNavigationIndex(entries);
            if (currentIndex >= 0)
            {
                FocusSellEntry(entries[currentIndex], false);
                return;
            }

            FocusSellEntry(entries[0], false);
        }

        internal static void MoveActiveFocus(StoreGui gui, List<GameObject> buyList, int direction)
        {
            if (direction == 0) return;

            List<NavigationEntry> entries = _activeTab == ActiveTab.Sell
                ? BuildSellNavigation()
                : BuildBuyNavigation(buyList);

            if (entries.Count == 0) return;

            int currentIndex = _activeTab == ActiveTab.Sell
                ? FindCurrentSellNavigationIndex(entries)
                : FindCurrentBuyNavigationIndex(entries, buyList);

            int targetIndex = currentIndex;
            if (currentIndex < 0)
            {
                targetIndex = direction > 0 ? 0 : entries.Count - 1;
            }
            else
            {
                targetIndex = Mathf.Clamp(currentIndex + direction, 0, entries.Count - 1);
                if (targetIndex == currentIndex)
                    return;
            }

            NavigationEntry target = entries[targetIndex];
            if (_activeTab == ActiveTab.Sell)
                FocusSellEntry(target, true);
            else
                FocusBuyEntry(gui, target, true);
        }

        internal static void ToggleFocusedCategory(StoreGui gui, List<GameObject> buyList)
        {
            if (_activeTab == ActiveTab.Sell)
            {
                string category = _focusedSellHeader;
                if (string.IsNullOrEmpty(category) && _selectedSellIndex >= 0 && _selectedSellIndex < SellRows.Count)
                    category = SellRows[_selectedSellIndex]?.Category;

                if (!string.IsNullOrEmpty(category))
                    ToggleSellCategory(category);
                return;
            }

            // Always clear sell-side highlight when acting on buy tab
            MarkHeaderSelected(_sellHeaderLookup, null);
            _selectedSellIndex = -1;
            _focusedSellHeader = null;

            string buyCategory = _focusedBuyHeader;
            if (string.IsNullOrEmpty(buyCategory))
            {
                int index = _focusedBuyIndex >= 0 ? _focusedBuyIndex : FindSelectedBuyIndex(buyList);
                buyCategory = GetBuyCategoryForIndex(index);
            }

            if (!string.IsNullOrEmpty(buyCategory))
                ToggleBuyCategory(buyCategory);
        }

        internal static void ActivateFocused(StoreGui gui)
        {
            if (_activeTab == ActiveTab.Sell)
            {
                if (_selectedSellIndex >= 0)
                    SellSelectedItem(gui);
                return;
            }

            MarkHeaderSelected(_sellHeaderLookup, null);
            _selectedSellIndex = -1;
            _focusedSellHeader = null;

            int selected = _focusedBuyIndex >= 0 ? _focusedBuyIndex : FindSelectedBuyIndex(StoreGuiPatches.GetItemList(gui));
            if (selected < 0)
                return;

            _focusedBuyIndex = selected;
            MarkHeaderSelected(_buyHeaderLookup, null);
            StoreGuiPatches.InvokeSelectItem(gui, selected, false);
            StoreGuiPatches.InvokeBuySelectedItem(gui);
            NormalizeBuySelection(StoreGuiPatches.GetItemList(gui), selected);
        }

        internal static void RefreshBuyCategories(StoreGui gui)
        {
            if (gui == null) return;

            List<GameObject> buyList = StoreGuiPatches.GetItemList(gui);
            List<Trader.TradeItem> tradeItems = StoreGuiPatches.GetTradeItems(gui);

            ApplyBuyCategories(gui, buyList, tradeItems);
        }

        internal static void ApplyBuyCategories(StoreGui gui, List<GameObject> buyList, List<Trader.TradeItem> tradeItems, RectTransform explicitListRoot = null)
        {
            HaldorOverhaul.Log.LogInfo($"[UIManager] ApplyBuyCategories START: gui={gui != null}, buyList={buyList?.Count ?? -1}, tradeItems={tradeItems?.Count ?? -1}, explicitListRoot={explicitListRoot?.name ?? "NULL"}");
            
            if (gui == null) return;
            if (buyList == null || buyList.Count == 0)
            {
                HaldorOverhaul.Log.LogWarning("[UIManager] ApplyBuyCategories skipped: buyList empty");
                return;
            }

            // Ensure _itemSpacing is set
            if (_itemSpacing <= 0f)
            {
                _itemSpacing = gui.m_itemSpacing;
                if (_itemSpacing <= 0f)
                {
                    HaldorOverhaul.Log.LogWarning("[UIManager] Buy category build skipped: itemSpacing is 0");
                    return;
                }
            }

            RectTransform listRoot = explicitListRoot ?? gui.m_listRoot;
            if (listRoot == null)
            {
                Transform parent = buyList[0]?.transform?.parent;
                listRoot = parent as RectTransform;
            }

            if (listRoot == null)
            {
                HaldorOverhaul.Log.LogWarning("[UIManager] Buy category build skipped: no list root found.");
                return;
            }

            // Fallback: if tradeItems are missing or count doesn't match, pull directly from the trader
            if (tradeItems == null || tradeItems.Count != buyList.Count)
            {
                Trader trader = StoreGuiPatches.GetTrader(gui);
                if (trader != null)
                {
                    try
                    {
                        List<Trader.TradeItem> fallback = trader.GetAvailableItems();
                        if (fallback != null && fallback.Count > 0)
                        {
                            tradeItems = fallback;
                            HaldorOverhaul.Log.LogInfo($"[UIManager] Using trader fallback items for buy categories: {tradeItems.Count}");
                        }
                    }
                    catch (Exception ex)
                    {
                        HaldorOverhaul.Log.LogWarning($"[UIManager] Failed to fetch fallback trade items: {ex.Message}");
                    }
                }
            }
            
            HaldorOverhaul.Log.LogInfo($"[UIManager] ApplyBuyCategories using listRoot={listRoot.name}, childCount={listRoot.childCount}");

            // Disable Unity layout components so manual positioning is used (mirrors sell list behavior)
            VerticalLayoutGroup vlg = listRoot.GetComponent<VerticalLayoutGroup>();
            if (vlg != null) vlg.enabled = false;
            ContentSizeFitter csf = listRoot.GetComponent<ContentSizeFitter>();
            if (csf != null) csf.enabled = false;
            // Also disable on parent container if present
            Transform listParent = listRoot.parent;
            if (listParent != null)
            {
                VerticalLayoutGroup parentVlg = listParent.GetComponent<VerticalLayoutGroup>();
                if (parentVlg != null) parentVlg.enabled = false;
                ContentSizeFitter parentCsf = listParent.GetComponent<ContentSizeFitter>();
                if (parentCsf != null) parentCsf.enabled = false;
            }
            
            HaldorOverhaul.Log.LogInfo($"[UIManager] Layout disabled: VLG={vlg != null}, CSF={csf != null}, parentVLG={listParent?.GetComponent<VerticalLayoutGroup>() != null}");

            ClearCategoryHeaders(_buyCategoryHeaders, _buyHeaderLookup);
            _buyCategoryOrder.Clear();
            _hiddenBuyIndices.Clear();
            HaldorOverhaul.Log.LogInfo($"[UIManager] Building buy categories on list root '{listRoot.name}', items={buyList.Count}, spacing={_itemSpacing}");

            int count = tradeItems != null ? tradeItems.Count : buyList.Count;
            string[] categories = new string[count];

            foreach (string bucket in _categoryBuckets)
            {
                if (!_buyCategoryCollapsed.ContainsKey(bucket))
                    _buyCategoryCollapsed[bucket] = true; // default collapsed on open
                _buyCategoryOrder.Add(bucket);
            }

            for (int i = 0; i < count; i++)
            {
                ItemDrop.ItemData itemData = tradeItems != null && i < tradeItems.Count
                    ? tradeItems[i]?.m_prefab?.m_itemData
                    : null;
                string category = GetItemCategory(itemData);
                categories[i] = category;

                if (!_buyCategoryCollapsed.ContainsKey(category))
                    _buyCategoryCollapsed[category] = false;
            }

            _buyIndexCategories.Clear();
            _buyIndexCategories.AddRange(categories);

            float listWidth = listRoot.rect.width;
            GameObject prefab = gui.m_listElement != null ? gui.m_listElement : buyList[0];
            RectTransform prefabRect = prefab != null ? prefab.GetComponent<RectTransform>() : null;
            float rowWidth = prefabRect != null ? prefabRect.rect.width : listWidth;
            float offset = (listWidth - rowWidth) / 2f;
            LayoutElement prefabLayout = prefab != null ? prefab.GetComponent<LayoutElement>() : null;
            
            HaldorOverhaul.Log.LogInfo($"[UIManager] Buy layout: listWidth={listWidth}, rowWidth={rowWidth}, offset={offset}, spacing={_itemSpacing}");

            foreach (string category in _buyCategoryOrder)
            {
                bool collapsed = _buyCategoryCollapsed.TryGetValue(category, out bool state) && state;
                GameObject header = CreateCategoryHeader(prefab, listRoot, category, collapsed, false);
                if (header != null)
                {
                    if (prefabLayout != null)
                    {
                        LayoutElement layout = header.GetComponent<LayoutElement>() ?? header.AddComponent<LayoutElement>();
                        layout.minHeight = prefabLayout.minHeight;
                        layout.preferredHeight = prefabLayout.preferredHeight;
                        layout.flexibleHeight = prefabLayout.flexibleHeight;
                        layout.minWidth = prefabLayout.minWidth;
                        layout.preferredWidth = prefabLayout.preferredWidth;
                        layout.flexibleWidth = prefabLayout.flexibleWidth;
                        layout.ignoreLayout = true;
                    }
                    else
                    {
                        LayoutElement layout = header.GetComponent<LayoutElement>() ?? header.AddComponent<LayoutElement>();
                        layout.ignoreLayout = true;
                    }

                    _buyCategoryHeaders.Add(header);
                    _buyHeaderLookup[category] = header;
                    HaldorOverhaul.Log.LogInfo($"[UIManager] Buy header created: {category}, parent={header.transform.parent?.name ?? "NULL"}");
                }
                else
                {
                    HaldorOverhaul.Log.LogWarning($"[UIManager] Failed to create buy header for: {category}");
                }
            }

            int selectedIndex = FindSelectedBuyIndex(buyList);
            int visualIndex = 0;
            List<GameObject> ordered = new List<GameObject>();

            // CRITICAL FIX: Clear ALL selection highlights first to prevent double-highlight bug
            // This is needed because cloned UI elements may have "selected" already active
            for (int clearIdx = 0; clearIdx < buyList.Count; clearIdx++)
            {
                if (buyList[clearIdx] == null) continue;
                Transform selClear = buyList[clearIdx].transform.Find("selected");
                if (selClear != null)
                    selClear.gameObject.SetActive(false);
            }

            foreach (string category in _buyCategoryOrder)
            {
                bool collapsed = _buyCategoryCollapsed.TryGetValue(category, out bool state) && state;

                if (_buyHeaderLookup.TryGetValue(category, out GameObject header) && header != null)
                {
                    header.SetActive(true);
                    UpdateHeaderLabel(header, category, collapsed);
                    ordered.Add(header);
                }

                for (int i = 0; i < buyList.Count; i++)
                {
                    if (i >= count)
                    {
                        buyList[i]?.SetActive(false);
                        continue;
                    }

                    if (!string.Equals(categories[i], category, StringComparison.OrdinalIgnoreCase)) continue;

                    GameObject row = buyList[i];
                    if (row == null) continue;

                    LayoutElement rowLayout = row.GetComponent<LayoutElement>() ?? row.AddComponent<LayoutElement>();
                    rowLayout.ignoreLayout = true;

                    bool visible = !collapsed;
                    row.SetActive(visible);

                    Button button = row.GetComponent<Button>();
                    if (button != null)
                        button.interactable = visible;

                    Transform selected = row.transform.Find("selected");
                    if (!visible && selected != null)
                        selected.gameObject.SetActive(false);

                    if (!visible)
                    {
                        _hiddenBuyIndices.Add(i);
                    }
                    else
                    {
                        if (selected != null)
                            selected.gameObject.SetActive(i == selectedIndex);

                        ordered.Add(row);
                    }
                }
            }

            // Apply ordering and positioning
            for (int i = 0; i < ordered.Count; i++)
            {
                GameObject go = ordered[i];
                if (go == null) continue;
                go.transform.SetSiblingIndex(i);
                PositionRow(go.transform as RectTransform, offset, i);
                go.SetActive(true);
            }

            visualIndex = ordered.Count;

            // Hide any leftover children not used in layout
            HashSet<GameObject> used = new HashSet<GameObject>(ordered);
            for (int i = 0; i < listRoot.childCount; i++)
            {
                Transform child = listRoot.GetChild(i);
                if (child == null) continue;
                if (used.Contains(child.gameObject)) continue;
                child.gameObject.SetActive(false);
                child.SetSiblingIndex(listRoot.childCount - 1);
            }

            float contentHeight = visualIndex * _itemSpacing;
            float listHeight = Mathf.Max(_itemListBaseSize, contentHeight);
            listRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, listHeight);

            EnsureBuySelectionVisible(gui, buyList);
            NormalizeBuySelection(buyList, _focusedBuyIndex);
            HaldorOverhaul.Log.LogInfo($"[UIManager] Buy categories built. headers={_buyCategoryHeaders.Count}, rows={buyList.Count}, visualRows={visualIndex}");

            // If the list shrunk (buying items), try to keep scroll position stable
            ScrollRect scroll = listRoot.parent?.GetComponent<ScrollRect>();
            if (scroll != null && scroll.content == listRoot)
            {
                Vector2 anchored = scroll.content.anchoredPosition;
                scroll.content.anchoredPosition = anchored;
            }

            NormalizeBuySelection(buyList, FindSelectedBuyIndex(buyList));

            try
            {
                int childCount = listRoot.childCount;
                int sample = Math.Min(childCount, 15);
                for (int i = 0; i < sample; i++)
                {
                    Transform c = listRoot.GetChild(i);
                    RectTransform rt = c as RectTransform;
                    string pos = rt != null ? $"pos={rt.anchoredPosition}" : "";
                    HaldorOverhaul.Log.LogInfo($"[UIManager] Buy child[{i}]: {c.gameObject.name}, active={c.gameObject.activeSelf} {pos}");
                }
                HaldorOverhaul.Log.LogInfo($"[UIManager] Buy list children total: {childCount}");
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogWarning($"[UIManager] Failed to list buy children: {ex.Message}");
            }
        }

        private static int FindSelectedBuyIndex(List<GameObject> buyList)
        {
            if (buyList == null) return -1;

            for (int i = 0; i < buyList.Count; i++)
            {
                GameObject row = buyList[i];
                if (row == null) continue;

                Transform selected = row.transform.Find("selected");
                if (selected != null && selected.gameObject.activeSelf)
                    return i;
            }

            return -1;
        }

        private static void EnsureBuySelectionVisible(StoreGui gui, List<GameObject> buyList)
        {
            if (gui == null || buyList == null) return;

            if (!string.IsNullOrEmpty(_focusedBuyHeader))
            {
                MarkHeaderSelected(_buyHeaderLookup, _focusedBuyHeader);
                ClearBuyItemSelection(buyList);
                return;
            }

            int selected = FindSelectedBuyIndex(buyList);
            int fallbackIndex = FindNearestVisibleBuyIndex(selected >= 0 ? selected : 0, buyList.Count);

            if (_focusedBuyIndex >= 0 && IsBuyIndexVisible(_focusedBuyIndex, buyList.Count))
            {
                StoreGuiPatches.InvokeSelectItem(gui, _focusedBuyIndex, false);
                return;
            }

            if (selected >= 0 && IsBuyIndexVisible(selected, buyList.Count))
            {
                _focusedBuyIndex = selected;
                return;
            }

            StoreGuiPatches.InvokeSelectItem(gui, fallbackIndex, false);
            _focusedBuyIndex = fallbackIndex;
        }

        internal static bool IsBuyIndexVisible(int index, int totalCount)
        {
            return index >= 0 && index < totalCount && !_hiddenBuyIndices.Contains(index);
        }

        internal static int FindNearestVisibleBuyIndex(int index, int totalCount)
        {
            if (totalCount <= 0) return -1;

            index = Mathf.Clamp(index, 0, totalCount - 1);
            if (!_hiddenBuyIndices.Contains(index))
                return index;

            for (int offset = 1; offset < totalCount; offset++)
            {
                int down = index + offset;
                if (down < totalCount && !_hiddenBuyIndices.Contains(down))
                    return down;

                int up = index - offset;
                if (up >= 0 && !_hiddenBuyIndices.Contains(up))
                    return up;
            }

            return -1;
        }

        internal static int GetNextVisibleBuyIndex(int index, int direction, int totalCount)
        {
            if (totalCount <= 0) return -1;
            if (direction == 0) direction = 1;

            int start = index;
            int step = Math.Sign(direction);

            if (start < 0)
                start = step > 0 ? -1 : totalCount;

            for (int i = start + step; i >= 0 && i < totalCount; i += step)
            {
                if (!_hiddenBuyIndices.Contains(i))
                    return i;
            }

            return -1;
        }

        private static void ToggleBuyCategory(string category)
        {
            if (string.IsNullOrEmpty(category) || _currentStore == null) return;

            bool collapsed = _buyCategoryCollapsed.TryGetValue(category, out bool state) && state;
            _buyCategoryCollapsed[category] = !collapsed;
            HaldorOverhaul.Log.LogDebug($"[UIManager] ToggleBuyCategory: {category} -> {!collapsed}");
            SetActiveTab(ActiveTab.Buy);
            _focusedBuyHeader = category;
            _focusedBuyIndex = -1;

            List<GameObject> buyList = StoreGuiPatches.GetItemList(_currentStore);
            List<Trader.TradeItem> tradeItems = StoreGuiPatches.GetTradeItems(_currentStore);

            MarkHeaderSelected(_buyHeaderLookup, category);
            ClearBuyItemSelection(buyList);
            ApplyBuyCategories(_currentStore, buyList, tradeItems);
        }

        internal static void RefreshSellListIfInventoryChanged()
        {
            if (!IsOpen())
                return;

            Player player = Player.m_localPlayer;
            if (player == null) return;

            Inventory inv = ((Humanoid)player).GetInventory();
            if (inv == null) return;

            List<ItemDrop.ItemData> items = inv.GetAllItems();
            int hash = CalculateInventoryHash(items);

            if (hash != _lastInventoryHash)
            {
                FillSellableList();
            }
        }

        internal static string Localize(string token)
        {
            if (string.IsNullOrEmpty(token)) return token;

            CacheLocalization();

            if (_localizeMethod != null && _localizationInstance != null)
            {
                try
                {
                    string result = _localizeMethod.Invoke(_localizationInstance, new object[] { token }) as string;
                    if (!string.IsNullOrEmpty(result))
                        return result;
                }
                catch { }
            }

            string clean = token;
            if (clean.StartsWith("$"))
                clean = clean.Substring(1);

            return clean.Replace('_', ' ');
        }

        private static int CalculateInventoryHash(List<ItemDrop.ItemData> items)
        {
            if (items == null || items.Count == 0) return 0;

            unchecked
            {
                int hash = items.Count;
                for (int i = 0; i < items.Count; i++)
                {
                    ItemDrop.ItemData item = items[i];
                    if (item == null) continue;

                    hash = (hash * 397) ^ item.m_stack.GetHashCode();
                    hash = (hash * 397) ^ item.m_quality.GetHashCode();

                    if (item.m_dropPrefab != null)
                        hash = (hash * 397) ^ item.m_dropPrefab.name.GetHashCode();
                    else if (item.m_shared != null && item.m_shared.m_name != null)
                        hash = (hash * 397) ^ item.m_shared.m_name.GetHashCode();
                }

                return hash;
            }
        }
    }
}
