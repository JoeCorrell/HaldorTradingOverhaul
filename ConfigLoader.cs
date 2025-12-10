using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using Newtonsoft.Json;

namespace HaldorTradingOverhaul
{
    public static class ConfigLoader
    {
        private static string ConfigDir => Paths.ConfigPath;

        private static string BuyFile =>
            Path.Combine(ConfigDir, "HaldorTradingOverhaul.haldor.buy.json");

        private static string SellFile =>
            Path.Combine(ConfigDir, "HaldorTradingOverhaul.haldor.sell.json");

        public static List<TradeEntry> BuyEntries { get; private set; } = new List<TradeEntry>();
        public static List<TradeEntry> SellEntries { get; private set; } = new List<TradeEntry>();

        public static void Initialize()
        {
            EnsureConfigFilesExist();
            LoadBuyConfig();
            LoadSellConfig();
        }

        private static void EnsureConfigFilesExist()
        {
            if (!File.Exists(BuyFile))
            {
                File.WriteAllText(BuyFile, DefaultBuyJson());
                HaldorTradingOverhaul.Log.LogInfo("[HaldorTradingOverhaul] Created default BUY config.");
            }

            if (!File.Exists(SellFile))
            {
                File.WriteAllText(SellFile, DefaultSellJson());
                HaldorTradingOverhaul.Log.LogInfo("[HaldorTradingOverhaul] Created default SELL config.");
            }
        }

        private static void LoadBuyConfig()
        {
            try
            {
                string json = File.ReadAllText(BuyFile);
                BuyEntries = JsonConvert.DeserializeObject<List<TradeEntry>>(json) ?? new List<TradeEntry>();
                HaldorTradingOverhaul.Log.LogInfo($"[HaldorTradingOverhaul] Loaded {BuyEntries.Count} BUY entries.");
            }
            catch (Exception ex)
            {
                HaldorTradingOverhaul.Log.LogError($"[HaldorTradingOverhaul] Error loading BUY config: {ex}");
                BuyEntries = new List<TradeEntry>();
            }
        }

        private static void LoadSellConfig()
        {
            try
            {
                string json = File.ReadAllText(SellFile);
                SellEntries = JsonConvert.DeserializeObject<List<TradeEntry>>(json) ?? new List<TradeEntry>();
                HaldorTradingOverhaul.Log.LogInfo($"[HaldorTradingOverhaul] Loaded {SellEntries.Count} SELL entries.");
            }
            catch (Exception ex)
            {
                HaldorTradingOverhaul.Log.LogError($"[HaldorTradingOverhaul] Error loading SELL config: {ex}");
                SellEntries = new List<TradeEntry>();
            }
        }

        private static string DefaultBuyJson()
        {
            var list = new List<TradeEntry>
            {
                new TradeEntry
                {
                    prefab = "Wood",
                    stack = 50,
                    price = 25,
                    requiredGlobalKey = "defeated_eikthyr"
                }
            };

            return JsonConvert.SerializeObject(list, Formatting.Indented);
        }

        private static string DefaultSellJson()
        {
            var list = new List<TradeEntry>
            {
                new TradeEntry
                {
                    prefab = "Wood",
                    stack = 1,
                    price = 1
                }
            };

            return JsonConvert.SerializeObject(list, Formatting.Indented);
        }
    }

    public class TradeEntry
    {
        // prefab name as used in recipes / ObjectDB
        public string prefab = "";
        // how many per trade
        public int stack = 1;
        // price in coins
        public int price = 1;
        // optional global key required to unlock
        public string requiredGlobalKey = "";
    }
}
