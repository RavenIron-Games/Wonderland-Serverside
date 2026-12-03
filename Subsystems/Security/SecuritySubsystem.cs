using BepInEx.Configuration;
using HarmonyLib;
using ServerSync;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Subsystems.Companion;

namespace Wonderland.Subsystems.Security
{
    public class SecuritySubsystem : IWonderlandSubsystem
    {
        public string Name => "Security";
        public bool IsEnabled => true;

        public void Initialize(ConfigFile config, ConfigSync configSync, Harmony harmony)
        {
            ModEnforcement.Initialize();
            // The one prefix on ZRoutedRpc.RPC_RoutedRPC: the sender check (this section) and the Alice link's
            // interception (section 20). The link stays dark if this patch fails - see CompanionLink.PatchReady.
            RoutedRpcGate.RunSelfTest(); // the gate does nothing unless the game's own ZPackage agrees with its byte offsets
            CompanionLink.PatchReady = SubsystemRegistry.SafePatch(harmony, typeof(RoutedRpcGate.Patch_ZRoutedRpc_RPC_RoutedRPC_Gate));
            SubsystemRegistry.SafePatch(harmony, typeof(ModEnforcementPatches.Patch_ZNet_RPC_PeerInfo));
            SubsystemRegistry.SafePatch(harmony, typeof(ModEnforcementPatches.Patch_ZRpc_HandlePackage));
            SubsystemRegistry.SafePatch(harmony, typeof(ModEnforcementPatches.Patch_ZRoutedRpc_HandleRoutedRPC));
            SubsystemRegistry.SafePatch(harmony, typeof(ModEnforcementPatches.Patch_ZNet_RPC_ServerSyncedPlayerData));
            SubsystemRegistry.SafePatch(harmony, typeof(ModEnforcementPatches.Patch_ZNet_Disconnect));
            SubsystemRegistry.SafePatch(harmony, typeof(ModEnforcementPatches.Patch_ZDOMan_CreateNewZDO));
            SubsystemRegistry.SafePatch(harmony, typeof(ModEnforcementPatches.Patch_ZDO_Deserialize));
            SubsystemRegistry.SafePatch(harmony, typeof(MapVisibilityPatches.Patch_ZNet_UpdatePlayerList));
            SubsystemRegistry.SafePatch(harmony, typeof(TerrainGuardPatches.Patch_ZDOMan_RPC_ZDOData));
            SubsystemRegistry.SafePatch(harmony, typeof(TerrainGuardPatches.Patch_ZDO_Deserialize_TerrainGuard));
            SubsystemRegistry.SafePatch(harmony, typeof(TerrainGuardPatches.Patch_ZRoutedRpc_RPC_RoutedRPC_TerrainGuard));
            SubsystemRegistry.SafePatch(harmony, typeof(TerrainGuardPatches.Patch_ZRoutedRpc_RouteRPC_TerrainGuard));
            SubsystemRegistry.SafePatch(harmony, typeof(TerrainGuardPatches.Patch_ZRoutedRpc_HandleRoutedRPC_TerrainGuard));
        }

        public void OnWorldReady()
        {
            GuardVersionGate.OnWorldReady(); // says whether the terrain/equipment guards and the sweep run on this game build
            SecurityAlerts.OnWorldReady();   // says whether security-log entries also go to the private admin webhook
            ItemTierClassifier.OnWorldReady(); // before the sweep and the guard ask for a single tier
            ItemIntegritySweep.Initialize();
            ModEnforcement.OnWorldReady();
            EquipmentGuard.OnWorldReady();
            TerrainGuard.OnWorldReady();
        }

        public void OnUpdate()
        {
            float dt = Time.deltaTime;
            ItemTierClassifier.OnUpdate(); // builds the tier table the first tick ObjectDB exists, rewrites it after a pin edit
            ItemIntegritySweep.OnUpdate(dt);
            VitalsGuard.OnUpdate(dt);
            PositionWatch.OnUpdate(dt);
            EquipmentGuard.OnUpdate(dt);
            TerrainGuard.OnUpdate(dt);
            ModEnforcement.OnUpdate(); // guard kicks whose in-world notice time is up
        }

        public void Shutdown()
        {
        }
    }
}
