using System;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HaldorOverhaul
{
    internal static partial class UIManager
    {
        internal static void OnStoreOpened(StoreGui gui)
        {
            if (gui == null || Player.m_localPlayer == null) return;

            CacheLocalization();
            SetActiveTab(ActiveTab.Buy);
            _focusedBuyHeader = null;
            _focusedSellHeader = null;
            _focusedBuyIndex = -1;

            bool needsRecreate = !StoreGuiPatches.IsInitialized();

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
                        needsRecreate = true;
                    }
                    else if (_sellListRoot == null || !_sellListRoot ||
                             _sellListElementPrefab == null || !_sellListElementPrefab ||
                             _sellButton == null || !_sellButton)
                    {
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

        private static void ResetUIReferences()
        {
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
            _buyInProgress = false;
            _focusedBuyHeader = null;
            _focusedSellHeader = null;
            _focusedBuyIndex = -1;
            _activeTab = ActiveTab.Buy;

            if (_gamepadHintText != null)
                UnityEngine.Object.Destroy(_gamepadHintText.gameObject);
            _gamepadHintText = null;

            StoreGuiPatches.ResetInitialization();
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

                DestroyChildSafe(_sellPanel.transform, "SellPanel");
                DestroyChildSafe(_sellPanel.transform, "border (1)");
                DestroyChildSafe(_sellPanel.transform, "bkg");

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

                // CRITICAL: Fix ScrollRect content reference after cloning
                // When we Instantiate the panel, the ScrollRect.content still points to the 
                // ORIGINAL buy panel's ListRoot. We must update it to point to OUR cloned ListRoot.
                ScrollRect sellScrollRect = sellItems.GetComponent<ScrollRect>();
                if (sellScrollRect != null && _sellListRoot != null)
                {
                    sellScrollRect.content = _sellListRoot;
                    HaldorOverhaul.Log.LogInfo("[UIManager] Fixed sell ScrollRect.content reference");
                }

                _sellListElementPrefab.SetActive(false);

                for (int i = _sellListRoot.childCount - 1; i >= 0; i--)
                {
                    Transform child = _sellListRoot.GetChild(i);
                    if (child.gameObject != _sellListElementPrefab)
                        UnityEngine.Object.Destroy(child.gameObject);
                }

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

            // Disable UIGamePad on vanilla buy button to prevent double-buy with controller
            Transform vanillaBuyButtonTransform = gui.m_rootPanel.transform.Find("BuyButton");
            if (vanillaBuyButtonTransform != null)
            {
                UIGamePad vanillaBuyGamepad = vanillaBuyButtonTransform.GetComponent<UIGamePad>();
                if (vanillaBuyGamepad != null)
                    UnityEngine.Object.Destroy(vanillaBuyGamepad);

                // Set Buy button text explicitly
                Transform buyTextTransform = vanillaBuyButtonTransform.Find("Text");
                TMP_Text buyButtonLabel = buyTextTransform?.GetComponent<TMP_Text>();
                if (buyButtonLabel != null)
                    buyButtonLabel.text = "Buy";
            }

            Transform sellButtonTransform = _sellPanel.transform.Find("BuyButton");
            if (sellButtonTransform != null)
            {
                if (vanillaBuyButtonTransform != null)
                {
                    sellButtonTransform.localPosition = vanillaBuyButtonTransform.localPosition;
                }
                else
                {
                    sellButtonTransform.localPosition -= new Vector3(0f, PositionDelta, 0f);
                }

                Transform textTransform = sellButtonTransform.Find("Text");
                TMP_Text buttonLabel = textTransform?.GetComponent<TMP_Text>();

                if (buttonLabel != null)
                    buttonLabel.text = "Sell";

                UIGamePad gamepad = sellButtonTransform.GetComponent<UIGamePad>();
                if (gamepad != null)
                    UnityEngine.Object.Destroy(gamepad);

                _sellButton = sellButtonTransform.GetComponent<Button>();
                if (_sellButton != null)
                {
                    _sellButton.onClick.RemoveAllListeners();
                    _sellButton.onClick.AddListener(OnSellButtonClicked);
                    _sellButton.interactable = false;
                }
            }


                StoreGuiPatches.MarkInitialized();

                try
                {
                    System.Collections.Generic.List<GameObject> buyList = StoreGuiPatches.GetItemList(gui);
                    System.Collections.Generic.List<Trader.TradeItem> tradeItems = StoreGuiPatches.GetTradeItems(gui);
                    RectTransform listRoot = StoreGuiPatches.GetListRoot(gui);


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
    }
}
