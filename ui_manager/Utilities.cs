using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HaldorOverhaul
{
    internal static partial class UIManager
    {
        private static void CacheLocalization()
        {
            if (_localizationCached) return;
            _localizationCached = true;

            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type locType = asm.GetType("Localization");
                    if (locType == null) continue;

                    _localizationInstance = locType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
                        ?? locType.GetField("instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);

                    if (_localizationInstance != null)
                    {
                        _localizeMethod = locType.GetMethod("Localize", new[] { typeof(string) });
                        break;
                    }
                }
            }
            catch { }
        }

        internal static string Localize(string token)
        {
            if (string.IsNullOrEmpty(token)) return token;

            CacheLocalization();

            if (_localizeMethod != null && _localizationInstance != null)
            {
                try
                {
                    if (_localizeMethod.Invoke(_localizationInstance, new object[] { token }) is string result && !string.IsNullOrEmpty(result))
                        return result;
                }
                catch { }
            }

            return (token.StartsWith("$") ? token.Substring(1) : token).Replace('_', ' ');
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

        private static void DestroyChildSafe(Transform parent, string name) =>
            UnityEngine.Object.Destroy(parent.Find(name)?.gameObject);

        private static void ClearBuyItemSelection(List<GameObject> buyList = null)
        {
            if (buyList == null) buyList = _currentStore != null ? StoreGuiPatches.GetItemList(_currentStore) : null;
            if (buyList == null) return;

            foreach (GameObject row in buyList)
            {
                row?.transform.Find("selected")?.gameObject.SetActive(false);
            }
        }

        private static void NormalizeBuySelection(List<GameObject> buyList, int targetIndex = -1)
        {
            if (buyList == null) return;
            if (targetIndex < 0) targetIndex = FindSelectedBuyIndex(buyList);

            for (int i = 0; i < buyList.Count; i++)
            {
                buyList[i]?.transform.Find("selected")?.gameObject.SetActive(i == targetIndex);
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

        // Scroll helpers
        internal static void ResetBuyListScroll(StoreGui gui)
        {
            ScrollRect scroll = GetBuyScrollRect(gui);
            if (scroll != null) scroll.velocity = Vector2.zero;
        }

        internal static Vector2? GetBuyScrollPosition(StoreGui gui) =>
            GetScrollPosition(GetBuyScrollRect(gui));

        internal static float? GetBuyScrollNormalized(StoreGui gui) =>
            GetBuyScrollRect(gui)?.verticalNormalizedPosition;

        internal static void RestoreBuyScroll(StoreGui gui, Vector2? anchored, float? normalized) =>
            RestoreScroll(GetBuyScrollRect(gui), anchored, normalized);

        private static ScrollRect GetBuyScrollRect(StoreGui gui) =>
            gui?.m_rootPanel?.transform.Find("ItemList/Items")?.GetComponent<ScrollRect>();

        private static ScrollRect GetSellScrollRect() =>
            _sellListRoot?.parent?.GetComponent<ScrollRect>() ?? _sellItemEnsureVisible?.GetComponent<ScrollRect>();

        private static Vector2? GetSellScrollPosition() => GetScrollPosition(GetSellScrollRect());

        private static float? GetSellScrollNormalized() => GetSellScrollRect()?.verticalNormalizedPosition;

        private static void RestoreSellScroll(Vector2? anchored, float? normalized) =>
            RestoreScroll(GetSellScrollRect(), anchored, normalized);

        private static Vector2? GetScrollPosition(ScrollRect scroll) =>
            scroll?.content?.anchoredPosition;

        private static void RestoreScroll(ScrollRect scroll, Vector2? anchored, float? normalized)
        {
            if (scroll == null) return;
            if (anchored.HasValue && scroll.content != null)
                scroll.content.anchoredPosition = anchored.Value;
            if (normalized.HasValue)
                scroll.verticalNormalizedPosition = normalized.Value;
        }

        // Ensure a category header is visible - scroll to show it at the top
        internal static void EnsureBuyHeaderVisible(StoreGui gui, string category)
        {
            if (gui == null || string.IsNullOrEmpty(category)) return;
            if (!_buyHeaderLookup.TryGetValue(category, out GameObject header) || header == null) return;

            RectTransform headerRect = header.transform as RectTransform;
            if (headerRect == null) return;

            ScrollRect scroll = GetBuyScrollRect(gui);
            if (scroll == null || scroll.content == null) return;

            // Get the header's sibling index to calculate its position in the list
            int siblingIndex = header.transform.GetSiblingIndex();

            // Scroll position = sibling index * item spacing (items are laid out top to bottom)
            float targetScrollY = siblingIndex * _itemSpacing;

            // Clamp to valid range
            if (scroll.viewport != null)
            {
                float maxScroll = Mathf.Max(0f, scroll.content.rect.height - scroll.viewport.rect.height);
                targetScrollY = Mathf.Clamp(targetScrollY, 0f, maxScroll);
            }

            scroll.content.anchoredPosition = new Vector2(scroll.content.anchoredPosition.x, targetScrollY);
            scroll.velocity = Vector2.zero;
        }

        internal static void EnsureSellHeaderVisible(string category)
        {
            if (string.IsNullOrEmpty(category)) return;
            if (!_sellHeaderLookup.TryGetValue(category, out GameObject header) || header == null) return;

            RectTransform headerRect = header.transform as RectTransform;
            if (headerRect == null) return;

            ScrollRect scroll = GetSellScrollRect();
            if (scroll == null || scroll.content == null) return;

            // Get the header's sibling index to calculate its position in the list
            int siblingIndex = header.transform.GetSiblingIndex();

            // Scroll position = sibling index * item spacing
            float targetScrollY = siblingIndex * _itemSpacing;

            // Clamp to valid range
            if (scroll.viewport != null)
            {
                float maxScroll = Mathf.Max(0f, scroll.content.rect.height - scroll.viewport.rect.height);
                targetScrollY = Mathf.Clamp(targetScrollY, 0f, maxScroll);
            }

            scroll.content.anchoredPosition = new Vector2(scroll.content.anchoredPosition.x, targetScrollY);
            scroll.velocity = Vector2.zero;
        }

        // Gamepad hints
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
    }
}
