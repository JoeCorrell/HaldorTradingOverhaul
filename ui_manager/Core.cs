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
        private static readonly Dictionary<string, string[]> _categoryIconPrefabs = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            { "Weapons", new[] { "SwordBronze", "SwordIron", "AxeBronze", "Bow", "Club" } },
            { "Armor", new[] { "ArmorBronzeChest", "ArmorIronChest", "HelmetBronze", "ArmorLeatherChest" } },
            { "Shields", new[] { "ShieldWood", "ShieldBronzeBuckler", "ShieldIronSquare", "ShieldBanded" } },
            { "Ammo", new[] { "ArrowWood", "ArrowFire", "ArrowFlint", "ArrowBronze" } },
            { "Consumables", new[] { "MeadHealthMinor", "MeadStaminaMinor", "Honey", "Raspberry" } },
            { "Materials", new[] { "Wood", "Stone", "Coal", "Bronze", "Iron" } },
            { "Utility", new[] { "Hammer", "Hoe", "FishingRod", "Torch" } },
            { "Trophies", new[] { "TrophyBoar", "TrophyDeer", "TrophyNeck", "TrophyGreydwarf" } },
            { "Crafting", new[] { "Hammer", "SurtlingCore", "GreydwarfEye", "Resin" } },
            { "Misc", new[] { "Coins", "Ruby", "Amber", "AmberPearl" } }
        };
        private static readonly Dictionary<string, Sprite> _categoryIconCache = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        private static int _selectedSellIndex = -1;
        private static StoreGui _currentStore;
        private static TMP_Text _gamepadHintText;
        private static bool _sellInProgress = false;
        private static bool _buyInProgress = false;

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
            public int TotalPrice;      // Config price for ConfigStack amount
            public int Stack;           // Player's inventory stack
            public int ConfigStack;     // Amount to sell from config
            public GameObject RowObject;
            public string Category;
        }

        private sealed class SellCandidate
        {
            public ItemDrop.ItemData Item;
            public int Price;           // Config price
            public int ConfigStack;     // Config stack amount
            public string Category;
        }

        private sealed class NavigationEntry
        {
            public string Category;
            public int Index;
            public bool IsHeader;
        }

        private static bool UsingGamepad() => ZInput.IsGamepadActive();

        private static void SetActiveTab(ActiveTab tab)
        {
            _activeTab = tab;
            UpdateGamepadHints(_currentStore);
        }

        internal static bool IsOpen()
        {
            try
            {
                return _sellPanel != null && _sellPanel && _sellPanel.activeInHierarchy;
            }
            catch
            {
                return false;
            }
        }

        internal static int GetSelectedSellIndex() => _selectedSellIndex;
    }
}
