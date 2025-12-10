using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

namespace HaldorTradingOverhaul
{
    [BepInPlugin(
        "HaldorTradingOverhaul",
        "Haldor Trading Overhaul",
        "1.0.0"
    )]
    public class HaldorTradingOverhaul : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal static Harmony HarmonyInstance;

        private void Awake()
        {
            Log = Logger;
            Log.LogInfo("[HaldorTradingOverhaul] Initializing...");

            // Load JSON configs for buy & sell
            ConfigLoader.Initialize();

            HarmonyInstance = new Harmony("HaldorTradingOverhaul");
            HarmonyInstance.PatchAll();

            Log.LogInfo("[HaldorTradingOverhaul] Initialized.");
        }

        private void OnDestroy()
        {
            HarmonyInstance?.UnpatchSelf();
            Log.LogInfo("[HaldorTradingOverhaul] Unloaded.");
        }
    }
}
