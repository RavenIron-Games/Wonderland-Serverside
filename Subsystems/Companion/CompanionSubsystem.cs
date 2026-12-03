using BepInEx.Configuration;
using HarmonyLib;
using ServerSync;
using Wonderland.Core;
using Wonderland.Subsystems.ItemFlow;

namespace Wonderland.Subsystems.Companion
{
    /// <summary>
    /// The server end of the optional Alice client companion (section 20). Everything it does is gated on
    /// AliceLinkEnabled, which is off by default; with it off this subsystem is a few dozen nanoseconds a frame.
    /// The one Harmony patch it depends on - the routed-RPC gate that consumes Alice's two RPCs - lives in
    /// Security/RoutedRpcGate.cs because it also carries the sender check and must be a single prefix; this
    /// subsystem reports whether that patch applied, and the link stays dark if it did not (an Alice hash that
    /// reaches ModEnforcement is an unknown hash, and enforcement kicks those).
    /// </summary>
    public class CompanionSubsystem : IWonderlandSubsystem
    {
        public string Name => "Companion";
        public bool IsEnabled => true;

        public void Initialize(ConfigFile config, ConfigSync configSync, Harmony harmony)
        {
            // CompanionLink.PatchReady is set by SecuritySubsystem, which applies the routed-RPC gate (it is a
            // security fix first and runs whether or not this link is switched on).
            SupplySwitch.Changed += CompanionLink.OnStationChanged;
            ContainerPrefs.Changed += CompanionVacuum.OnPrefsChanged;
            ZNet.WorldSaveStarted += CraftEscrow.OnWorldSaveStarted; // stamps the escrow journal with the moment a world snapshot is taken
            SubsystemRegistry.SafePatch(harmony, typeof(CompanionPatches.Patch_ZNet_Shutdown));
            WonderlandDebug.LogInfo($"[Alice] link {(CompanionLink.PatchReady ? "ready" : "NOT available - the routed-RPC gate did not patch")}; section 20 switch is {(WonderlandConfig.AliceLinkEnabled?.Value == true ? "ON" : "off")}.");
        }

        public void OnWorldReady()
        {
            CraftEscrow.Recover(); // hands back what a crash left in the journal; a no-op when there is no file
        }

        public void OnUpdate()
        {
            CompanionLink.OnUpdate(UnityEngine.Time.deltaTime);
        }

        public void Shutdown()
        {
            SupplySwitch.Changed -= CompanionLink.OnStationChanged;
            ContainerPrefs.Changed -= CompanionVacuum.OnPrefsChanged;
            ZNet.WorldSaveStarted -= CraftEscrow.OnWorldSaveStarted;
            CompanionLink.Shutdown();
        }
    }
}

namespace Wonderland.Subsystems.Companion
{
    public static class CompanionPatches
    {
        /// <summary>
        /// ZNet.Shutdown(save: true) saves the world and then stops everything. An open crafting or building
        /// reservation at that moment is items that are in neither a chest nor a bag; the world would be saved
        /// without them. They go back to the chests first (a chest someone has open is not waited for - its
        /// stacks go to a neighbour or the item cache). Runs whether or not the Alice link is on.
        /// </summary>
        [HarmonyPatch(typeof(ZNet), "Shutdown", typeof(bool))]
        public static class Patch_ZNet_Shutdown
        {
            [HarmonyPrefix]
            public static void Prefix()
            {
                try
                {
                    CraftEscrow.RefundAllNow("server shutting down");
                }
                catch (System.Exception ex)
                {
                    WonderlandDebug.LogError($"[CraftEscrow] refund at shutdown failed: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }
    }
}
