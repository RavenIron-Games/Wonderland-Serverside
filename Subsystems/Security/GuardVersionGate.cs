using System;
using System.Collections.Generic;
using Wonderland.Core;

namespace Wonderland.Subsystems.Security
{
    /// <summary>
    /// Fail-safe for the three guards that act on players and their things: the terrain guard (reverts ground, kicks), the
    /// equipment guard (kicks) and the container sweep (removes items, with ItemIntegritySweepCorrect). Each reads a game data
    /// format directly - the TCData blob, the VisEquipment ZDO keys, container inventories - and a game update can change
    /// one without a compile error: 1.0.30 added a field to TCData and the 1.12.4 terrain guard then refused every vanilla
    /// edit. So they run only on a Valheim build this Wonderland build was checked against, the way TortalPortal Lite's
    /// VersionMigration gates its repair passes. On any other build they stay off until Wonderland is updated, or until an
    /// admin sets GuardsAcceptUnverifiedBuild = true. Everything else in Wonderland runs as usual.
    /// </summary>
    public static class GuardVersionGate
    {
        /// <summary>
        /// Builds the guards were checked against. Grow it only after checking a new build; never assume forward
        /// compatibility. 1.0.30 and 1.0.31 (2026-11-29, Wonderland 1.12.5): TerrainComp.Save/Load read from the 1.0.31 server
        /// decompile (version 2, the snow timer after the paint section; 1.0.31 changed 38 lines, none in TerrainComp) and
        /// tested on 293 real version-2 and 112 version-1 blobs from a 1.0.30/1.0.31 world; VisEquipment's item and quality
        /// ZDO keys (VisEquipment.cs:458-607) and the slots EquipmentGuard reads unchanged; World 42 / Item 110 versions
        /// unchanged since 1.0.21 (VALHEIM-1.0.31-CHANGES-AND-VETTING-FACTS.md). Built and reference-checked against both
        /// 1.0.31 client and server.
        /// 1.0.32 (2026-11-30, Wonderland 1.12.9): the hotfix's only code change is Version.CurrentVersion 1.0.31 -> 1.0.32
        /// (whole-assembly decompile and IL diff of assembly_valheim, client and server, plus assembly_utils, gui_framework,
        /// SoftReferenceableAssets, Splatform, guiutils and postprocessing: 0 other lines), so TerrainComp, VisEquipment and
        /// the World 42 / Item 110 versions are byte-for-byte the 1.0.31 code; its fix is alt-biome data
        /// (VALHEIM-1.0.32-CHANGES-AND-VETTING-FACTS.md).
        /// </summary>
        private static readonly HashSet<string> VerifiedBuilds = new HashSet<string> { "1.0.30", "1.0.31", "1.0.32" };

        private static bool _read;
        private static bool _verified;
        private static string _running = "(unknown)";

        /// <summary>The bare game version (major.minor.patch) the server is running.</summary>
        public static string RunningVersion
        {
            get
            {
                Read();
                return _running;
            }
        }

        public static bool IsVerifiedBuild
        {
            get
            {
                Read();
                return _verified;
            }
        }

        /// <summary>True when the guards may act: a verified build, or the admin override.</summary>
        public static bool Allowed => IsVerifiedBuild || WonderlandConfig.GuardsAcceptUnverifiedBuild?.Value == true;

        private static void Read()
        {
            if (_read)
            {
                return;
            }
            _read = true;
            try
            {
                // CurrentVersion.ToString() is the bare major.minor.patch; GetVersionString() carries a platform prefix
                // ("l-1.0.31" on Steam Linux) and is for humans only.
                _running = Version.CurrentVersion.ToString();
            }
            catch (Exception ex)
            {
                WonderlandDebug.LogWarning($"[GuardVersionGate] could not read the game version: {ex.Message}");
            }
            _verified = VerifiedBuilds.Contains(_running);
        }

        /// <summary>One line at world start saying what the guards will do on this build.</summary>
        public static void OnWorldReady()
        {
            string list = string.Join(", ", VerifiedBuilds);
            if (IsVerifiedBuild)
            {
                WonderlandDebug.LogInfo($"[GuardVersionGate] Valheim {RunningVersion} is a verified build ({list}) - terrain guard, equipment guard and container sweep may run.");
            }
            else if (Allowed)
            {
                WonderlandDebug.LogWarning($"[GuardVersionGate] Valheim {RunningVersion} is NOT a build this Wonderland was checked against ({list}), but GuardsAcceptUnverifiedBuild = true - terrain guard, equipment guard and container sweep run anyway. Watch the security log for false kicks.");
            }
            else
            {
                WonderlandDebug.LogWarning($"[GuardVersionGate] Valheim {RunningVersion} is NOT a build this Wonderland was checked against ({list}) - terrain guard, equipment guard and container sweep are PAUSED until Wonderland is updated for it (or GuardsAcceptUnverifiedBuild = true). Nothing is reverted, kicked or removed by them meanwhile.");
            }
        }
    }
}
