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
            if (Core.Data.ContainerRegistry.ChangedSinceDiscover())
            {
                RebuildAfterLateRegistrations();
            }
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

        /// <summary>
        /// The container registry and everything derived from ZNetScene's prefab lists, rebuilt once other mods' ZNetScene.Awake postfixes
        /// have run (the first frame after the world loaded, or whenever the lists change later). OnWorldReady runs inside the same postfix
        /// chain as theirs, in no fixed order, so a mod that registers a container piece there could be missed for the whole session.
        /// Only rebuilds lookups (the vacuum's names cache starts empty again, which costs a few chest loads); no item moves.
        /// </summary>
        private static void RebuildAfterLateRegistrations()
        {
            System.Collections.Generic.HashSet<string> before = new System.Collections.Generic.HashSet<string>(Core.Data.ContainerRegistry.PrefabNames);
            Core.Data.ContainerRegistry.Discover();
            Storage.ContainerRows.ResetCache(); // the build tables may have grown in the same postfixes
            VacuumEngine.Initialize();
            SortEngine.Initialize();
            Security.ItemIntegritySweep.Initialize();
            Storage.ContainerRowsEngine.Initialize();
            System.Collections.Generic.List<string> added = new System.Collections.Generic.List<string>();
            foreach (string name in Core.Data.ContainerRegistry.PrefabNames)
            {
                if (!before.Contains(name))
                {
                    added.Add(name);
                }
            }
            WonderlandDebug.LogAlways($"[ContainerRegistry] rebuilt after other mods' registrations: {before.Count} -> {Core.Data.ContainerRegistry.PrefabNames.Count} container type(s)"
                + (added.Count > 0 ? $"; new: {string.Join(", ", added)}" : "") + ".");
        }

        public void Shutdown()
        {
            SupplySwitch.Shutdown();
            ContainerPrefs.Shutdown();
        }
    }
}
