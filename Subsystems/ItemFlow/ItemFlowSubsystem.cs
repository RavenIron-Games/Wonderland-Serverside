using BepInEx.Configuration;
using HarmonyLib;
using ServerSync;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Core.Data;

namespace Wonderland.Subsystems.ItemFlow
{
    public class ItemFlowSubsystem : IWonderlandSubsystem
    {
        public string Name => "ItemFlow";
        public bool IsEnabled => true;

        public void Initialize(ConfigFile config, ConfigSync configSync, Harmony harmony)
        {
            WaterBuoyancyEngine.Initialize(harmony);
            SubsystemRegistry.SafePatch(harmony, typeof(HarvestTriggerPatch));
            SubsystemRegistry.SafePatch(harmony, typeof(LatePickupPatch));
        }

        public void OnWorldReady()
        {
            Core.Data.ContainerRegistry.Discover();
            VacuumEngine.Initialize();
            ProductionSupplyEngine.Initialize();
            HiveEngine.Initialize();
            SupplySwitch.Initialize();
            ContainerPrefs.Initialize();
            SortEngine.Initialize();
            WaterBuoyancyEngine.OnWorldReady();
        }

        public void OnUpdate()
        {
            float dt = Time.deltaTime;
            EmoteSignals.OnUpdate(dt);
            VacuumEngine.OnUpdate(dt);
            ProductionSupplyEngine.OnUpdate(dt);
            HiveEngine.OnUpdate(dt);
            SupplySwitch.OnUpdate(dt);
            ContainerPrefs.OnUpdate(dt);
            SortEngine.OnUpdate(dt);
            WaterBuoyancyEngine.OnUpdate(dt);
        }

        public void Shutdown()
        {
            SupplySwitch.Shutdown();
            ContainerPrefs.Shutdown();
        }
    }
}
