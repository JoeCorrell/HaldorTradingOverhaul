using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using Newtonsoft.Json;

namespace HaldorOverhaul
{
    public static class ConfigLoader
    {
        private static string ConfigDir => Paths.ConfigPath;
        private static string BuyFile => Path.Combine(ConfigDir, "HaldorOverhaul.haldor.buy.json");
        private static string SellFile => Path.Combine(ConfigDir, "HaldorOverhaul.haldor.sell.json");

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
                HaldorOverhaul.Log.LogInfo("[ConfigLoader] Created default BUY config.");
            }

            if (!File.Exists(SellFile))
            {
                File.WriteAllText(SellFile, DefaultSellJson());
                HaldorOverhaul.Log.LogInfo("[ConfigLoader] Created default SELL config.");
            }
        }

        private static void LoadBuyConfig()
        {
            try
            {
                string json = File.ReadAllText(BuyFile);
                BuyEntries = JsonConvert.DeserializeObject<List<TradeEntry>>(json) ?? new List<TradeEntry>();
                HaldorOverhaul.Log.LogInfo($"[ConfigLoader] Loaded {BuyEntries.Count} BUY entries.");
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogError($"[ConfigLoader] Error loading BUY config: {ex}");
                BuyEntries = new List<TradeEntry>();
            }
        }

        private static void LoadSellConfig()
        {
            try
            {
                string json = File.ReadAllText(SellFile);
                SellEntries = JsonConvert.DeserializeObject<List<TradeEntry>>(json) ?? new List<TradeEntry>();
                HaldorOverhaul.Log.LogInfo($"[ConfigLoader] Loaded {SellEntries.Count} SELL entries.");
            }
            catch (Exception ex)
            {
                HaldorOverhaul.Log.LogError($"[ConfigLoader] Error loading SELL config: {ex}");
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
        // These are the internal field names used by the mod.
        // The JsonProperty attributes control how they appear in the JSON files.

        [JsonProperty("item_prefab")]
        public string prefab = "";

        [JsonProperty("item_quantity")]
        public int stack = 1;

        [JsonProperty("item_price")]
        public int price = 1;

        [JsonProperty("must_defeated_boss")]
        public string requiredGlobalKey = "";
    }
}
