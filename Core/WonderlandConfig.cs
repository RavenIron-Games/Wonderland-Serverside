using System.Collections.Generic;
using BepInEx.Configuration;
using ServerSync;

namespace Wonderland.Core
{
    public static class WonderlandConfig
    {
        public static ConfigEntry<bool>? ServerConfigLocked;
        public static ConfigEntry<bool>? VerboseLogging;

        // Item flow - vacuum / auto-harvest
        public static ConfigEntry<bool>? VacuumEnabled;
        public static ConfigEntry<float>? VacuumInterval;
        public static ConfigEntry<int>? VacuumBatchSize;
        public static ConfigEntry<float>? VacuumRadius;
        public static ConfigEntry<float>? VacuumNearPlayersRadius;
        public static ConfigEntry<int>? VacuumDefaultsStyle;
        public static ConfigEntry<float>? ContainerLinkRadius;
        public static ConfigEntry<string>? VacuumExcludedContainers;
        public static ConfigEntry<string>? VacuumExcludedItems;
        public static ConfigEntry<bool>? VacuumEffectEnabled;
        public static ConfigEntry<string>? VacuumEffectPrefab;
        public static ConfigEntry<string>? VacuumSoundPrefab;
        public static ConfigEntry<bool>? AutoHarvestEnabled;
        public static ConfigEntry<float>? AutoHarvestRadius;

        // Item flow - water buoyancy
        public static ConfigEntry<bool>? AllItemsFloatEnabled;
        public static ConfigEntry<float>? FloatSurfaceOffset;
        public static ConfigEntry<float>? FloatSweepInterval;

        // World governor - world rates & carry capacity
        public static ConfigEntry<float>? CarryWeightMultiplier;
        public static ConfigEntry<float>? StaminaRegenRateMultiplier;

        // Status Effect Roster
        public static ConfigEntry<bool>? BuffRosterEnabled;
        public static ConfigEntry<bool>? BuffRoster_GP_Moder_Enabled;
        public static ConfigEntry<bool>? BuffRoster_GP_Moder_RequireBoat;
        public static ConfigEntry<bool>? BuffRoster_Potion_hasty_Enabled;
        public static ConfigEntry<bool>? BuffRoster_TrinketIronStamina_Enabled;
        public static ConfigEntry<bool>? BuffRoster_Potion_swimmer_Enabled;
        public static ConfigEntry<bool>? BuffRoster_TrinketChitinSwim_Enabled;
        public static ConfigEntry<bool>? BuffRoster_Warm_Enabled;
        public static ConfigEntry<bool>? BuffRoster_Potion_stamina_lingering_Enabled;
        public static ConfigEntry<bool>? BuffRoster_Potion_tasty_Enabled;
        public static ConfigEntry<bool>? BuffRoster_Rested_Enabled;
        public static ConfigEntry<bool>? BuffRoster_GP_Eikthyr_Enabled;
        public static ConfigEntry<bool>? BuffRoster_GP_Bonemass_Enabled;
        public static ConfigEntry<bool>? BuffRoster_GP_TheElder_Enabled;
        public static ConfigEntry<bool>? BuffRoster_GP_Yagluth_Enabled;
        public static ConfigEntry<bool>? BuffRoster_GP_Queen_Enabled;

        // Heartbeat
        public static ConfigEntry<bool>? HeartbeatEnabled;
        public static ConfigEntry<bool>? TickProfilerEnabled;
        public static ConfigEntry<float>? TickProfilerSlowFrameMs;
        public static ConfigEntry<float>? SweepBudgetMs;
        public static ConfigEntry<float>? HeartbeatIntervalMinutes;

        // Item flow - production supply
        public static ConfigEntry<bool>? ProductionSupplyEnabled;
        public static ConfigEntry<float>? ProductionSupplyInterval;
        public static ConfigEntry<int>? ProductionSupplyBatchSize;
        public static ConfigEntry<float>? ProductionSupplyRange;
        public static ConfigEntry<int>? ProductionSupplyReserve;
        public static ConfigEntry<string>? KilnWoodTypes;

        // 13 - Player Controls (vanilla emotes as the player-to-server signal)
        public static ConfigEntry<bool>? PlayerControlsEnabled;
        public static ConfigEntry<float>? ControlRange;
        public static ConfigEntry<string>? SupplyOffEmote;
        public static ConfigEntry<string>? SupplyOnEmote;
        public static ConfigEntry<string>? CacheClaimEmote;

        // Item flow - sort
        public static ConfigEntry<bool>? SortEnabled;
        public static ConfigEntry<float>? SortInterval;
        public static ConfigEntry<int>? SortBatchSize;

        // 5 - Container Rows
        public static ConfigEntry<bool>? ContainerRowsEnabled;
        public static ConfigEntry<float>? ContainerRowMultiplier;
        public static ConfigEntry<float>? ContainerRowsInterval;
        public static ConfigEntry<int>? ContainerRowsBatchSize;
        public static ConfigEntry<string>? ContainerRowsExcludedContainers;

        // Storage - stack size

        // Storage - grid growth

        // World governor - raids
        public static ConfigEntry<bool>? RaidBlockEnabled;
        public static ConfigEntry<string>? RaidBlockedBiomes;
        public static ConfigEntry<string>? RaidBlockedEvents;

        // World governor - night spawns
        public static ConfigEntry<bool>? NightSpawnBlockEnabled;
        public static ConfigEntry<string>? NightSpawnBlockedBiomes;
        public static ConfigEntry<string>? NightSpawnBlockedCreatures;
        public static ConfigEntry<string>? AlwaysBlockedCreatures;
        public static ConfigEntry<int>? SpawnDefaultsStyle;
        public static ConfigEntry<float>? BlockedCreatureWatchMinutes;

        /// <summary>Default NightSpawnBlockedCreatures (see its description). Scoped entries keep high-tier hostiles out of the starter lands only.</summary>
        public const string NightSpawnDefaultCreatures =
            "Draugr,Draugr_Elite,Wraith,Abomination,Deathsquito,Blob,BlobElite,StoneGolem," +
            "Seeker,SeekerBrood,SeekerBrute,SeekerQueen," +
            "Charred_Archer,Charred_Archer_Fader,Charred_Mage,Charred_Melee,Charred_Melee_Dyrnwyn,Charred_Melee_Fader,Charred_Twitcher,Charred_Twitcher_Summoned," +
            "Fenring,Fenring_Cultist,Fenring_Cultist_Hildir,Fenring_Cultist_Hildir_nochest," +
            "Goblin:Meadows|BlackForest,GoblinArcher:Meadows|BlackForest,GoblinBrute:Meadows|BlackForest,GoblinShaman:Meadows|BlackForest," +
            "GoblinDeepNorth:Meadows|BlackForest," +
            "Skeleton:Meadows,Hatchling:Meadows|BlackForest,Ulv:Meadows|BlackForest,Tick:Meadows|BlackForest,Gjall:Meadows|BlackForest," +
            "Volture:Meadows|BlackForest,Morgen:Meadows|BlackForest,BlobLava:Meadows|BlackForest,FallenValkyrie:Meadows|BlackForest";

        /// <summary>Default NightSpawnBlockedBiomes: the shared list a bare creature name is blocked in.</summary>
        public const string NightSpawnDefaultBiomes = "Meadows,BlackForest,Mistlands,AshLands,Plains";

        /// <summary>
        /// Default AlwaysBlockedCreatures: the four Fuling prefabs vanilla's spawn lists, the army_goblin raid and
        /// the Plains camp spawners place (1.0.32 data). Not listed on purpose: GoblinBruteBros and the _Hildir
        /// prefabs (quest bosses from one-shot spawners - a deleted one never comes back) and GoblinDeepNorth
        /// (its home is the Deep North; nothing vanilla puts it near the starter lands).
        /// </summary>
        public const string AlwaysBlockedDefaultCreatures =
            "Goblin:Meadows|BlackForest,GoblinArcher:Meadows|BlackForest,GoblinBrute:Meadows|BlackForest,GoblinShaman:Meadows|BlackForest";

        // World governor - player cap
        public static ConfigEntry<int>? MaxPlayerCount;
        public static ConfigEntry<bool>? CrossplayLobbyGuardEnabled;

        // World governor - structure upkeep
        public static ConfigEntry<bool>? StructureUpkeepEnabled;
        public static ConfigEntry<float>? StructureUpkeepInterval;
        public static ConfigEntry<float>? StructureUpkeepPlayerRadius;
        public static ConfigEntry<int>? StructureUpkeepSectorsPerSweep;
        public static ConfigEntry<bool>? StructureUpkeepPlayerBuiltOnly;
        public static ConfigEntry<float>? StructureUpkeepQuietSeconds;
        public static ConfigEntry<bool>? BoatUpkeepEnabled;
        public static ConfigEntry<float>? BoatUpkeepInterval;

        // Security - plant & terrain guard (section 19)
        public static ConfigEntry<bool>? PlacementGuardEnabled;
        public static ConfigEntry<int>? PlacementGuardMaxPlantBatch;
        public static ConfigEntry<bool>? TerrainGuardEnabled;
        public static ConfigEntry<bool>? TerrainGuardAdminBypass;
        public static ConfigEntry<int>? TerrainGuardMaxVerticesPerWrite;
        public static ConfigEntry<int>? TerrainGuardMaxVerticesPerMinute;
        public static ConfigEntry<int>? TerrainGuardMaxOpsPerMinute;
        public static ConfigEntry<int>? TerrainGuardMaxZonesPerMinute;
        public static ConfigEntry<bool>? TerrainGuardRevert;
        public static ConfigEntry<bool>? TerrainGuardKick;
        public static ConfigEntry<string>? TerrainGuardKickMessage;
        public static ConfigEntry<bool>? TerrainGuardLogAdminEdits;
        public static ConfigEntry<bool>? TerrainGuardDiscordNotify;
        public static ConfigEntry<string>? TerrainGuardDiscordTemplate;

        // Security - routed RPC sender check
        public static ConfigEntry<bool>? RoutedSenderGuardEnabled;

        // Alice link (the optional client companion)
        public static ConfigEntry<bool>? BeehivesAnywhere;
        public static ConfigEntry<string>? BeehiveBiomes;
        public static ConfigEntry<bool>? AliceLinkTidyChests;
        public static ConfigEntry<int>? PlayerBagRows;
        public static ConfigEntry<bool>? AliceLinkEnabled;
        public static ConfigEntry<bool>? AliceLinkProduction;
        public static ConfigEntry<bool>? AliceLinkContainers;
        public static ConfigEntry<float>? AliceLinkStationRange;
        public static ConfigEntry<float>? AliceLinkAreaRadius;
        public static ConfigEntry<int>? AliceLinkAreaMaxRows;
        public static ConfigEntry<float>? AliceLinkOpenRange;
        public static ConfigEntry<int>? AliceLinkRequestsPerSecond;
        public static ConfigEntry<int>? AliceLinkBurst;
        public static ConfigEntry<bool>? AliceLinkCrafting;
        public static ConfigEntry<bool>? AliceLinkBuildFromChests;
        public static ConfigEntry<bool>? AliceLinkCraftCheated;
        public static ConfigEntry<float>? AliceLinkCraftRange;
        public static ConfigEntry<int>? AliceLinkEscrowSeconds;
        public static ConfigEntry<int>? AliceLinkBuildEscrowSeconds;
        public static ConfigEntry<bool>? AliceLinkVacuum;
        public static ConfigEntry<bool>? AliceLinkVacuumRelease;
        public static ConfigEntry<bool>? AliceLinkVacuumNudge;
        public static ConfigEntry<bool>? AliceLinkContainerPrefs;
        public static ConfigEntry<bool>? AliceLinkVacuumToasts;

        // World governor - first spawn grant
        public static ConfigEntry<bool>? StarterGrantEnabled;
        public static ConfigEntry<string>? StarterKitItems;
        public static ConfigEntry<string>? StarterBoatPrefab;
        public static ConfigEntry<float>? StarterBoatSearchRadius;
        public static ConfigEntry<bool>? StarterBoatMapPin;

        // Discord Notify
        public static ConfigEntry<bool>? DiscordNotifyEnabled;
        public static ConfigEntry<string>? DiscordWebhookUrl;
        public static ConfigEntry<bool>? DiscordNotifyServerStatus;
        public static ConfigEntry<bool>? DiscordNotifyLogins;
        public static ConfigEntry<string>? DiscordUsername;
        public static ConfigEntry<string>? DiscordJoinMessage;
        public static ConfigEntry<string>? DiscordLeaveMessage;
        public static ConfigEntry<string>? DiscordServerOnlineMessage;
        public static ConfigEntry<string>? DiscordServerOfflineMessage;

        // Security
        public static ConfigEntry<bool>? VitalsGuardEnabled;
        public static ConfigEntry<float>? VitalsGuardInterval;
        public static ConfigEntry<float>? MaxHealthCeiling;
        public static ConfigEntry<float>? StaminaPlausibilityCeiling;
        public static ConfigEntry<bool>? PositionWatchEnabled;
        public static ConfigEntry<float>? PositionWatchInterval;
        public static ConfigEntry<float>? SpeedPlausibilityCeiling;
        public static ConfigEntry<float>? FlyDetectionTolerance;
        public static ConfigEntry<bool>? ItemIntegritySweepEnabled;
        public static ConfigEntry<float>? ItemIntegritySweepInterval;
        public static ConfigEntry<int>? ItemIntegritySweepBatchSize;
        public static ConfigEntry<bool>? ItemIntegritySweepCorrect;
        public static ConfigEntry<bool>? SecurityLogEnabled;
        public static ConfigEntry<string>? SecurityLogFileName;
        public static ConfigEntry<bool>? EquipmentGuardEnabled;
        public static ConfigEntry<float>? EquipmentGuardInterval;
        public static ConfigEntry<string>? MaxAllowedTier;
        public static ConfigEntry<string>? BannedItemsList;
        public static ConfigEntry<bool>? EquipmentGuardEnforceQuality;
        public static ConfigEntry<bool>? EquipmentGuardKick;
        public static ConfigEntry<string>? EquipmentGuardKickMessage;
        public static ConfigEntry<float>? EquipmentGuardKickGraceSeconds;
        public static ConfigEntry<bool>? GuardsAcceptUnverifiedBuild;
        public static ConfigEntry<string>? SecurityWebhookUrl;
        public static ConfigEntry<string>? SecurityWebhookMention;
        public static ConfigEntry<float>? SecurityWebhookCooldownSeconds;
        public static ConfigEntry<bool>? ForcePlayerMapPosition;
        public static ConfigEntry<bool>? ForcePlayerMapPositionAdminBypass;
        public static ConfigEntry<bool>? EquipmentGuardAdminBypass;
        public static ConfigEntry<string>? ProgressionItemExemptions;

        // Mod Enforcement
        public static ConfigEntry<bool>? ModEnforcementEnabled;
        public static ConfigEntry<bool>? ModEnforcementAdminBypass;
        public static ConfigEntry<bool>? ModEnforcementKick;
        public static ConfigEntry<string>? ModEnforcementKickMessage;
        public static ConfigEntry<bool>? ModEnforcementStrictVersion;
        public static ConfigEntry<bool>? ModEnforcementUseIncompatibleVersion;
        public static ConfigEntry<bool>? ModEnforcementInspectRoutedRpc;
        public static ConfigEntry<bool>? ModEnforcementActiveProbe;

        // Discord Notify - lifecycle & world events
        public static ConfigEntry<float>? DiscordLifecycleInterval;
        public static ConfigEntry<bool>? DiscordNotifyDeaths;
        public static ConfigEntry<string>? DiscordDeathMessage;
        public static ConfigEntry<bool>? DiscordNotifyFirstJoin;
        public static ConfigEntry<string>? DiscordFirstJoinMessage;
        public static ConfigEntry<bool>? DiscordNotifyBossDefeats;
        public static ConfigEntry<string>? DiscordBossDefeatMessage;
        public static ConfigEntry<bool>? DiscordNotifyHeartbeat;
        public static ConfigEntry<string>? DiscordHeartbeatMessage;
        public static ConfigEntry<float>? DiscordHeartbeatIntervalMinutes;
        public static ConfigEntry<string>? DiscordAvatarUrl;
        public static ConfigEntry<string>? DiscordMention;
        public static ConfigEntry<int>? DiscordTemplateStyle;

        // BarrkBOT export
        public static ConfigEntry<bool>? BarrkBotExportEnabled;
        public static ConfigEntry<float>? BarrkBotWriteSeconds;
        public static ConfigEntry<bool>? BarrkBotReportedExport;
        public static ConfigEntry<int>? BarrkBotReportMinSeconds;
        public static ConfigEntry<bool>? BarrkBotActivityExport;
        public static ConfigEntry<bool>? BarrkBotBaseExport;
        public static ConfigEntry<int>? BarrkBotStockTopItems;

        public static void Bind(ConfigFile config, ConfigSync configSync)
        {
            ServerConfigLocked = BindSynced(config, configSync, "1 - General", "ServerConfigLocked", true, "If true, only server admins can modify synced configuration.");
            configSync.AddLockingConfigEntry(ServerConfigLocked);
            VerboseLogging = BindLocal(config, "1 - General", "VerboseLogging", true, "Enable verbose diagnostic log messages, including every item transfer the mod makes. On by default: a suspected duplication is only diagnosable if the transfer that caused it was already being logged when it happened. Security findings and ledger rejections always log regardless of this setting.");
            HeartbeatEnabled = BindLocal(config, "1 - General", "HeartbeatEnabled", true, "Log one summary line periodically (see HeartbeatIntervalMinutes below) showing uptime and who's currently online, so an admin tailing the server log can confirm the mod is alive at a glance without needing VerboseLogging's full per-event detail. There's also a Discord version of this in section 14 (DiscordNotifyHeartbeat) - it shares this interval by default, or has its own via DiscordHeartbeatIntervalMinutes.");
            HeartbeatIntervalMinutes = BindLocal(config, "1 - General", "HeartbeatIntervalMinutes", 15f, "Minutes between heartbeat summary lines (the log one above, and the optional Discord one in section 14 unless DiscordHeartbeatIntervalMinutes gives it its own).");
            TickProfilerEnabled = BindLocal(config, "1 - General", "TickProfilerEnabled", true, "Log a line whenever a server frame takes longer than TickProfilerSlowFrameMs (with how much of it was Wonderland, per subsystem, and the player count), plus a 5-minute summary of frame times. A slow server frame is a stall every connected client feels as other players and creatures skipping. Costs a few microseconds per frame. Read at use time; safe to edit while running.");
            TickProfilerSlowFrameMs = BindLocal(config, "1 - General", "TickProfilerSlowFrameMs", 100f, "Frame length in milliseconds above which TickProfiler logs the frame (one line per second at most). A dedicated server normally runs 15-25 ms frames.");
            SweepBudgetMs = config.Bind("1 - General", "SweepBudgetMs", 2f, new ConfigDescription("Milliseconds of any one server frame each world-wide sweep (the vacuum round-robin, container rows, sort, production supply) and each repair pass (structures, boats) may use before it yields; whatever is left waits for the next frame. Each sweep still covers its BatchSize chunks per Interval, the work is just spread over the frames in between instead of landing in one. Up to 0.10.8 a sweep that reached a common chest type took 250-440 ms in a single frame. Read at use time; safe to edit while running.", new AcceptableValueRange<float>(0.25f, 50f)));

            VacuumEnabled = BindSynced(config, configSync, "2 - Vacuum & Auto-Harvest", "VacuumEnabled", true, "Enable containers auto-vacuuming matching ground items nearby. Match-required: only tops up an item type a container already holds.");
            VacuumInterval = BindSynced(config, configSync, "2 - Vacuum & Auto-Harvest", "VacuumInterval", 2f, "Seconds between vacuum passes - each pass checks the ground around every connected player (VacuumNearPlayersRadius) and advances the world-wide round-robin by VacuumBatchSize.", 0.5f, 30f);
            VacuumBatchSize = BindSyncedInt(config, configSync, "2 - Vacuum & Auto-Harvest", "VacuumBatchSize", 25, "How many chunks of the world-wide container round-robin to advance per pass. That background pass exists for chests nobody is standing near; the near-player pass is what makes drops disappear within seconds, so this rarely needs raising.", 1, 500);
            VacuumRadius = BindSynced(config, configSync, "2 - Vacuum & Auto-Harvest", "VacuumRadius", 15f, "Radius, in metres, around a container within which matching ground items are pulled in - a radius, not a width, so the default 15 reaches 30 m across.", 1f, 50f);
            VacuumNearPlayersRadius = BindSynced(config, configSync, "2 - Vacuum & Auto-Harvest", "VacuumNearPlayersRadius", 32f, "Ground items within this distance of a connected player are checked every VacuumInterval, so a drop beside you is in its chest within seconds, and an auto-harvest sweep's drops are vacuumed the moment they land. Only containers within VacuumRadius of a loose item are touched.", 8f, 64f);
            VacuumDefaultsStyle = BindLocal(config, "2 - Vacuum & Auto-Harvest", "VacuumDefaultsStyle", 0, "Internal: which shipped defaults this file's radii have already been rebased to (1 = 0.8.3: AutoHarvestRadius 4.5, VacuumRadius 15). Leave it alone - it only exists so a radius you deliberately set back to an old default is not moved again on the next start.");
            ContainerLinkRadius = BindSynced(config, configSync, "2 - Vacuum & Auto-Harvest", "ContainerLinkRadius", 10f, "Radius used to find a sibling container for the capacity overflow guard.", 1f, 50f);
            VacuumExcludedContainers = BindSynced(config, configSync, "2 - Vacuum & Auto-Harvest", "VacuumExcludedContainers", "", "Comma-separated container prefab names to exclude from vacuuming entirely.");
            VacuumExcludedItems = BindSynced(config, configSync, "2 - Vacuum & Auto-Harvest", "VacuumExcludedItems", "", "Comma-separated prefab names never to vacuum or auto-harvest. The item name (Carrot) covers both; for auto-harvest the plant's own prefab name (Pickable_Carrot) works too.");
            VacuumEffectEnabled = BindSynced(config, configSync, "2 - Vacuum & Auto-Harvest", "VacuumEffectEnabled", true, "Play a visual splash at a container when it vacuums ground items into it, so the pull is visible on a completely vanilla client.");
            VacuumEffectPrefab = BindSynced(config, configSync, "2 - Vacuum & Auto-Harvest", "VacuumEffectPrefab", "vfx_fermenter_add", "Vanilla effect prefab to spawn at a container when it vacuums ground items (default: 'vfx_fermenter_add' for the fermenter liquid splash).");
            VacuumSoundPrefab = BindSynced(config, configSync, "2 - Vacuum & Auto-Harvest", "VacuumSoundPrefab", "sfx_fermenter_add", "Vanilla sound effect prefab to spawn at a container when it vacuums ground items (default: 'sfx_fermenter_add' for the fermenter splash sound; leave empty to disable sound).");
            AutoHarvestEnabled = BindSynced(config, configSync, "2 - Vacuum & Auto-Harvest", "AutoHarvestEnabled", true, "When a player picks something, every other ripe one of the same type within AutoHarvestRadius is harvested with it and its items drop where it grew, for a matching container to vacuum. Covers berry bushes, mushrooms, thistle, dandelion, branches, flint, core stands and every farm crop (carrot, turnip, onion, barley, flax, seed plants, magecap, jotun puffs). Ores, tar, and dungeon loot are never swept.");
            AutoHarvestRadius = BindSynced(config, configSync, "2 - Vacuum & Auto-Harvest", "AutoHarvestRadius", 4.5f, "Radius, in metres, around the picked plant that is swept for others of the same type. A radius, not a width: the swept circle is twice this across, so the default 4.5 covers a 9 m wide patch - one plot, not the whole farm. The sweep runs half a second after the pick.", 1f, 30f);
            AllItemsFloatEnabled = BindSynced(config, configSync, "2 - Vacuum & Auto-Harvest", "AllItemsFloatEnabled", true, "Force all dropped items (metals, ores, armor, weapons, serpent scales) to float on water, completely server-side. Vanilla clients see them bobbing on the water surface and can collect them from boats or while swimming.");
            FloatSurfaceOffset = BindSynced(config, configSync, "2 - Vacuum & Auto-Harvest", "FloatSurfaceOffset", -0.25f, "Elevation offset relative to water level where floating items rest (-0.25 places items naturally half-submerged in the waterline).", -2f, 2f);
            FloatSweepInterval = BindSynced(config, configSync, "2 - Vacuum & Auto-Harvest", "FloatSweepInterval", 0.3f, "Seconds between water buoyancy scans around connected players.", 0.1f, 10f);

            CarryWeightMultiplier = BindSynced(config, configSync, "15 - World Modifiers & Capacity", "CarryWeightMultiplier", 2.0f, "Adjusts player max carry weight via Valheim's native world modifier rate. Completely server-side - vanilla clients display the new limit in their UI and auto-pickup up to this capacity with no client mods. 1.0 = vanilla default (300 base, 450 with Megingjord); 1.5 = 450 base, 675 with belt; 2.0 = 600 base, 900 with belt; 3.0 = 900 base, 1350 with belt.", 0.5f, 10f);
            StaminaRegenRateMultiplier = BindSynced(config, configSync, "15 - World Modifiers & Capacity", "StaminaRegenRateMultiplier", 3.0f, "How fast every player's stamina regenerates, server-wide. 1.0 = vanilla default; 3.0 (default here) = three times as fast. Uses Valheim's own native world-rate system (same mechanism as CarryWeightMultiplier above) - vanilla clients apply it automatically, no client mod needed. NOTE: if you also turn on a Status Effect Roster entry that boosts stamina regen (section 16), the two MULTIPLY together rather than add - e.g. this at 3.0x plus a roster effect worth +100% regen yields 6x total, not 4x.", 0.1f, 10f);

            BuffRosterEnabled = BindSynced(config, configSync, "16 - Status Effect Roster", "BuffRosterEnabled", true, "Turns the whole Status Effect Roster on or off. When on, Wonderland automatically gives every connected player a chosen set of real potion/buff effects from the game (pick which ones below) and keeps them active permanently - like drinking a potion that never runs out, with nothing to install on the player's end. Turn individual effects on or off with the settings below this one; this is just the master switch for all of them. One limitation worth knowing: the game gives this mod no way to cancel an effect early once it's granted, so turning an effect off here means it stops being renewed and fades out naturally over its own duration, rather than disappearing instantly.");
            BuffRoster_GP_Moder_Enabled = BindSynced(config, configSync, "16 - Status Effect Roster", "BuffRoster_GP_Moder_Enabled", true, "Gives players the Moder boss-power buff: +10% run speed, +300 extra carry weight, and resistance to frost damage. This is a real effect that already exists in the game (normally earned by beating the Moder boss) - this setting just gives it to everyone for free, automatically. Live-confirmed working with RequireBoat below (2026-09-11): grants the instant you take a ship's wheel, including after getting off and back on the same or a different ship.");
            BuffRoster_GP_Moder_RequireBoat = BindSynced(config, configSync, "16 - Status Effect Roster", "BuffRoster_GP_Moder_RequireBoat", true, "If on (the default), the Moder buff above only applies while a player is ACTIVELY STEERING a ship - hands on the wheel, not just standing on deck - matching what that power is really for in vanilla (sailing against the wind). Read directly off the ship's own steering-user field, the same signal the game itself uses to know who's driving. Live-confirmed 2026-09-11: grants immediately on taking the wheel, and grants again immediately on re-taking it (same ship or a different one) after letting go, even if the previous grant had barely started its own re-up cycle. If off, everyone gets the buff constantly, on land or at sea. 'Gone' after letting go still means fading over the effect's own duration, not an instant cutoff - see the note on BuffRosterEnabled above about why.");
            BuffRoster_Potion_hasty_Enabled = BindSynced(config, configSync, "16 - Status Effect Roster", "BuffRoster_Potion_hasty_Enabled", true, "Gives every player the Tonic of Ratatosk potion effect: +15% run speed plus a temporary skill boost. Real vanilla potion, just never wearing off.");
            BuffRoster_TrinketIronStamina_Enabled = BindSynced(config, configSync, "16 - Status Effect Roster", "BuffRoster_TrinketIronStamina_Enabled", true, "Gives players another +15% run speed, from a different vanilla trinket effect. With all three run-speed buffs on by default (this one plus Moder and Tonic of Ratatosk above), players get +40% run speed total - that's the most this mod can give, since there's no bigger speed effect anywhere in the game to grant.");
            BuffRoster_Potion_swimmer_Enabled = BindSynced(config, configSync, "16 - Status Effect Roster", "BuffRoster_Potion_swimmer_Enabled", true, "Cuts stamina cost while swimming in half - and ONLY while swimming, running and jumping cost the same as normal.");
            BuffRoster_TrinketChitinSwim_Enabled = BindSynced(config, configSync, "16 - Status Effect Roster", "BuffRoster_TrinketChitinSwim_Enabled", true, "Cuts stamina cost while swimming by 80% (swimming only, same as the setting above) and makes players swim 50% faster. The strongest swim buff this mod can grant. Stacks with the setting above for even cheaper swimming.");
            BuffRoster_Warm_Enabled = BindSynced(config, configSync, "16 - Status Effect Roster", "BuffRoster_Warm_Enabled", false, "Doubles stamina and eitr regeneration for every player, permanently. Off by default - if you also turn on StaminaRegenRateMultiplier above, the two multiply together rather than add, so combining them gives a bigger boost than you might expect (see that setting's description for the exact math).");
            BuffRoster_Potion_stamina_lingering_Enabled = BindSynced(config, configSync, "16 - Status Effect Roster", "BuffRoster_Potion_stamina_lingering_Enabled", false, "Boosts stamina regen by 25% for every player. Off by default - same stacking caution as Warm above if you also use StaminaRegenRateMultiplier.");
            BuffRoster_Potion_tasty_Enabled = BindSynced(config, configSync, "16 - Status Effect Roster", "BuffRoster_Potion_tasty_Enabled", false, "Doubles stamina regen for every player. Off by default - same stacking caution as Warm above. Also the chattiest effect in this list behind the scenes: this particular vanilla effect naturally wears off in just 10 seconds, so keeping it active means re-applying it roughly every 4 seconds per player - harmless, just worth knowing if you're watching server logs closely.");
            BuffRoster_Rested_Enabled = BindSynced(config, configSync, "16 - Status Effect Roster", "BuffRoster_Rested_Enabled", false, "Gives every player the same buff you get from resting at a campfire: better health/stamina/eitr regen and faster skill gain, permanently. Off by default - same stacking caution as Warm above with StaminaRegenRateMultiplier, and this is the single chattiest effect in the roster behind the scenes (it naturally wears off after 1 second in vanilla, so it needs constant re-applying to stay active) - harmless, just the busiest one.");
            BuffRoster_GP_Eikthyr_Enabled = BindSynced(config, configSync, "16 - Status Effect Roster", "BuffRoster_GP_Eikthyr_Enabled", false, "Gives every player Eikthyr's boss power: stamina costs for running, jumping, AND swimming all cut by 60% at once (compare to the Swimmer effects above, which only touch swimming). Off by default.");
            BuffRoster_GP_Bonemass_Enabled = BindSynced(config, configSync, "16 - Status Effect Roster", "BuffRoster_GP_Bonemass_Enabled", false, "Gives every player Bonemass's boss power: free blocking (no stamina cost) plus some real resistance to physical damage (blunt/slash/pierce). Off by default.");
            BuffRoster_GP_TheElder_Enabled = BindSynced(config, configSync, "16 - Status Effect Roster", "BuffRoster_GP_TheElder_Enabled", false, "Gives every player The Elder's boss power: 30% faster health regen, plus extra damage dealt when chopping wood or mining with a pickaxe. Off by default.");
            BuffRoster_GP_Yagluth_Enabled = BindSynced(config, configSync, "16 - Status Effect Roster", "BuffRoster_GP_Yagluth_Enabled", false, "Gives every player Yagluth's boss power: a farming skill boost, 10% extra damage with every weapon type, and lightning resistance. Off by default.");
            BuffRoster_GP_Queen_Enabled = BindSynced(config, configSync, "16 - Status Effect Roster", "BuffRoster_GP_Queen_Enabled", false, "Gives every player The Queen's boss power: free sneaking (no stamina cost), doubled eitr regen, and poison resistance. Off by default.");

            ProductionSupplyEnabled = BindSynced(config, configSync, "3 - Production Supply", "ProductionSupplyEnabled", true, "Auto-feed fuel and ore/process material to fireplaces and smelters from linked containers, even with nobody online.");
            ProductionSupplyInterval = BindSynced(config, configSync, "3 - Production Supply", "ProductionSupplyInterval", 3f, "Seconds between production supply sweep batches.", 0.5f, 30f);
            ProductionSupplyBatchSize = BindSyncedInt(config, configSync, "3 - Production Supply", "ProductionSupplyBatchSize", 20, "How many fireplace/smelter ZDOs to advance each scanner by per sweep.", 1, 500);
            ProductionSupplyRange = BindSynced(config, configSync, "3 - Production Supply", "ProductionSupplyRange", 15f, "Radius to search for linked source containers.", 1f, 50f);
            ProductionSupplyReserve = BindSyncedInt(config, configSync, "3 - Production Supply", "ProductionSupplyReserve", 1, "Minimum stock of a matching item a source container always keeps - never pulled below this.", 0, 999);
            KilnWoodTypes = BindSynced(config, configSync, "3 - Production Supply", "KilnWoodTypes", "Wood", "Comma-separated item prefab names the auto-supply may load into charcoal kilns (any smelter-family station whose only product is Coal). Default is plain Wood only, so fine wood, core wood and blackwood sitting in a linked chest are never turned into coal behind your back. Empty allows every wood the kiln accepts. Players feeding a kiln by hand are vanilla and unaffected.");

            SortEnabled = BindSynced(config, configSync, "4 - Sort", "SortEnabled", true, "Enable background stack consolidation (merging partial stacks) within containers.");
            SortInterval = BindSynced(config, configSync, "4 - Sort", "SortInterval", 30f, "Seconds between sort sweep batches.", 5f, 300f);
            SortBatchSize = BindSyncedInt(config, configSync, "4 - Sort", "SortBatchSize", 10, "How many container ZDOs to advance the scanner by per sweep.", 1, 500);

            ContainerRowsEnabled = BindSynced(config, configSync, "5 - Container Rows", "ContainerRowsEnabled", true, "Grow every player-built container to ContainerRowMultiplier times its vanilla rows, rendered by completely vanilla clients. Vanilla's own load path accepts item rows beyond the prefab grid and resizes the chest to fit them (client Container.UpdateRows), so the server only has to keep one stack parked in the last row. Width and stack sizes cannot be changed this way: a vanilla client refuses extra columns and clamps stacks on load.");
            ContainerRowMultiplier = BindSynced(config, configSync, "5 - Container Rows", "ContainerRowMultiplier", 2f, "Multiplier on each player-built container's vanilla row count. 2 doubles it: a 5x2 wood chest becomes 5x4, an 8x4 reinforced chest 8x8. 1 leaves containers at vanilla size. Total rows are capped at 32.", 1f, 4f);
            ContainerRowsInterval = BindSynced(config, configSync, "5 - Container Rows", "ContainerRowsInterval", 5f, "Seconds between anchor sweep batches.", 0.5f, 60f);
            ContainerRowsBatchSize = BindSyncedInt(config, configSync, "5 - Container Rows", "ContainerRowsBatchSize", 25, "How many container ZDOs to advance the scanner by per sweep.", 1, 500);
            ContainerRowsExcludedContainers = BindSynced(config, configSync, "5 - Container Rows", "ContainerRowsExcludedContainers", "", "Comma-separated container prefab names to keep at vanilla size. World-spawned containers (tombstones, treasure and dungeon chests, cargo crates) are never grown regardless.");


            PlayerControlsEnabled = BindSynced(config, configSync, "13 - Player Controls", "PlayerControlsEnabled", true, "Let players operate Wonderland from a completely vanilla client with emotes. A stock client never sends a custom slash command to the server (it runs locally and prints 'not a recognized command'), and plain chat is only delivered to other players, so a player alone on the server produces no chat traffic at all. Emotes are written into the character ZDO and always reach the server, from the emote wheel on any platform or typed in chat (/nonono, /thumbsup, /comehere). The server answers with an on-screen message.");
            ControlRange = BindSynced(config, configSync, "13 - Player Controls", "ControlRange", 5f, "How close, in metres, a player must stand to the kiln, smelter or fire an emote is aimed at. The nearest one within this range is the target.", 1f, 20f);
            SupplyOffEmote = BindSynced(config, configSync, "13 - Player Controls", "SupplyOffEmote", "nonono", "Emote that switches the auto-supply OFF for the nearest station: Wonderland stops loading it, whatever is inside burns out, hand-feeding still works. Vanilla emote names: wave, sit, challenge, cheer, nonono, thumbsup, point, blowkiss, bow, cower, cry, despair, flex, comehere, headbang, kneel, laugh, roar, shrug, dance, relax, toast, rest, vibe, loveyou.");
            SupplyOnEmote = BindSynced(config, configSync, "13 - Player Controls", "SupplyOnEmote", "thumbsup", "Emote that switches the auto-supply back ON for the nearest station.");
            CacheClaimEmote = BindSynced(config, configSync, "13 - Player Controls", "CacheClaimEmote", "comehere", "Emote that drops cached items (the overflow guard's item cache) at the player's feet - cached stacks within 30m first, or every cached stack in the world if none are nearby. Nothing happens when the cache is empty.");

            RaidBlockEnabled = BindSynced(config, configSync, "6 - Raids", "RaidBlockEnabled", true, "Block configured raid events from triggering in configured biomes.");
            RaidBlockedBiomes = BindSynced(config, configSync, "6 - Raids", "RaidBlockedBiomes", "Meadows,BlackForest", "Comma-separated Heightmap.Biome names to block high-tier raids in.");
            RaidBlockedEvents = BindSynced(config, configSync, "6 - Raids", "RaidBlockedEvents", "seeker,charred,goblin,gjall,moder,wolves,skeletons", "Comma-separated case-insensitive substrings matched against the raid event name. Vanilla raid names: army_eikthyr, army_theelder, foresttrolls, army_bonemass, skeletons, blobs, wolves, army_moder (drakes), bats, army_goblin (Fulings), surtlings, army_gjall, army_seekers, army_charred, hildirboss1-3. Defaults keep every raid above Black Forest tier out of the starter lands: Seekers, Charred, Fulings (army_goblin - the old default fulling never matched anything), Gjall, drakes (army_moder), wolves and skeletons. Blocking a raid here never touches the same creatures spawning normally or tamed ones.");

            NightSpawnBlockEnabled = BindSynced(config, configSync, "7 - Night Spawns", "NightSpawnBlockEnabled", true, "Destroy configured hostile creature spawns the instant the server learns about them at night in configured biomes.");
            NightSpawnBlockedBiomes = BindSynced(config, configSync, "7 - Night Spawns", "NightSpawnBlockedBiomes", NightSpawnDefaultBiomes, "Which biomes night-spawn blocking applies in (comma-separated: Meadows, BlackForest, Swamp, Mountain, Plains, Mistlands, AshLands, DeepNorth, Ocean). A creature only gets blocked if it's BOTH on the creature list below AND spawns in one of these biomes - so if you add a new creature below and it still isn't being blocked, check that its biome is listed here too. Mistlands/AshLands/Plains are already included by default to cover the Seeker, Charred, and Fenring creatures below.");
            NightSpawnBlockedCreatures = BindSynced(config, configSync, "7 - Night Spawns", "NightSpawnBlockedCreatures", NightSpawnDefaultCreatures, "Which creatures get stopped if they spawn at night (comma-separated, exact in-game prefab names - a typo just means that entry silently does nothing). Two forms: a bare name (Draugr) is blocked in every biome of NightSpawnBlockedBiomes above; a scoped name (Goblin:Meadows|BlackForest) is blocked only in the biomes after the colon, separated by |, whatever the shared list says - use it for a creature that must stay at home in its own biome (Fulings in the Plains) but never reach the starter lands. Defaults: the Draugr/Wraith/Abomination/Blob/Stone Golem family, the Seeker (Mistlands), Charred (AshLands) and Fenring (Hildir) families, and every higher-tier hostile kept out of the Meadows and Black Forest: the Fuling family (vanilla sends packs of 3 hunting players there at night once Yagluth is dead), Skeleton (Meadows only, after Bonemass; Skeleton_Meadows is the native one and is left alone), drakes, Ulvs, ticks, Gjall, Voltures, Morgens, lava blobs and Fallen Valkyries. Tameables (Wolf, Lox, Asksvin) are deliberately not listed: a tamed cub growing up at night counts as a new spawn and would be deleted. Stops both creatures a player's game spawns and creatures the server spawns itself (e.g. NoodlesMcDoodles ServerRunsWorld). This list only acts at night; a creature that must be kept out by day as well goes in AlwaysBlockedCreatures below.");
            AlwaysBlockedCreatures = BindSynced(config, configSync, "7 - Night Spawns", "AlwaysBlockedCreatures", AlwaysBlockedDefaultCreatures, "Creatures stopped whenever they appear in the named biomes, DAY AND NIGHT (comma-separated, exact prefab names). Scoped entries only - Prefab:Biome|Biome - and a bare name is ignored with a warning, so a creature can never be removed from its home biome by a missing colon. Uses the same switch as the night list (NightSpawnBlockEnabled). Default: the Fuling family out of the Meadows and Black Forest around the clock. The night list alone let Fulings through by day: the Fuling raid spawns day and night anywhere round the players it targets (a raid centred in the Plains spills over the border), a Plains zone on a biome border spawns its Fulings on ground the map calls Meadows, and Fuling camps on a Plains edge place their villagers when the area is first visited. Fulings in the Plains are untouched. Add |Mountain to an entry to also stop the hunting packs of three vanilla sends at night in the mountains once Yagluth is dead (they run downhill at any player in reach). A biome here means what the map shows at the spot OR what the game's own spawn rule calls it: the two differ within about a zone (64 m) of a border, and either one being listed stops the creature. This stops spawns only: a Fuling that spawned in the Plains and walks or chases a player across the border is not touched. Empty = off.");

            BlockedCreatureWatchMinutes = BindSynced(config, configSync, "7 - Night Spawns", "BlockedCreatureWatchMinutes", 5f, "Logging only - nothing is removed. Every this many minutes the server looks for creatures of AlwaysBlockedCreatures that are standing in their blocked biomes anyway, and writes one log line for each new one: where it is, and what its own spawn flags say about how it got there (night pack, raid creature, night spawn, or no flags = camp villager, day spawn, another mod or an admin). Use it to tell a creature that walked in from one the block missed. Each creature the block does stop is logged as well, whatever VerboseLogging says. 0 = no watch.", 0f, 120f);
            SpawnDefaultsStyle = BindLocal(config, "7 - Night Spawns", "SpawnDefaultsStyle", 0, "Internal: which shipped default lists this file's RaidBlockedEvents and NightSpawnBlockedCreatures have already been rebased to (1 = the 1.12.10 lists, 2 = 1.12.11: GoblinBruteBros off the night list). Leave it alone - it only exists so a list you deliberately set back to an old default is not moved again on the next start.");

            MaxPlayerCount = BindSyncedInt(config, configSync, "8 - Player Cap", "MaxPlayerCount", 10, "Maximum concurrent connected players. Vanilla hardcodes 10; this can raise or lower it. On a crossplay (-crossplay) server, PlayFab's own lobby registration is separately hardcoded to 10 and cannot be raised by this or any mod - Steam-direct joins can exceed 10, but PlayFab/Xbox joins past the 10th are still rejected by PlayFab itself. A startup log warning appears if this is set above 10 while crossplay is active.", 1, 256);
            MaxPlayerCount.SettingChanged += (_, _) => Subsystems.WorldGovernor.PlayerCapGovernor.ApplySteamMaxPlayers("MaxPlayerCount changed");
            CrossplayLobbyGuardEnabled = BindLocal(config, "8 - Player Cap", "CrossplayLobbyGuardEnabled", true, "Crossplay (-crossplay) servers only. Vanilla registers the server as a PlayFab lobby and activates it (makes it findable by join code, name, IP and the server list) only after a join-code uniqueness check; when that check finds an ownerless lobby left behind by the previous run - the join code is the same every boot - vanilla throws, never activates, and nobody can join until a restart. With this on, that answer takes vanilla's own regenerate-join-code path instead and any other error in the check is retried. Does nothing on a Steam-only server. Read at use time; safe to edit while running.");

            StructureUpkeepEnabled = BindSynced(config, configSync, "9 - Structure Upkeep", "StructureUpkeepEnabled", true, "Periodically reset building piece health back to max, preventing decay. Boats have their own loop and rate in section 18.");
            StructureUpkeepInterval = BindSynced(config, configSync, "9 - Structure Upkeep", "StructureUpkeepInterval", 60f, "Seconds between structure upkeep sweep batches.", 5f, 600f);
            StructureUpkeepPlayerRadius = BindSynced(config, configSync, "9 - Structure Upkeep", "StructureUpkeepPlayerRadius", 128f, "Metres around each connected player checked for damaged pieces every sweep. Decay only ever happens inside a client's active area (a 1.5-zone box, up to ~128m from the player), so this pass is what actually keeps up with wear; the default covers that whole envelope.", 16f, 512f);
            StructureUpkeepSectorsPerSweep = BindSyncedInt(config, configSync, "9 - Structure Upkeep", "StructureUpkeepSectorsPerSweep", 512, "How many populated 64m sectors the background full-map sweep walks per sweep interval. This is the slow backstop for damage that predates the feature or happened in an unvisited zone; the per-player pass above does the real-time work. (Replaces StructureUpkeepBatchSize, whose unit was different.)", 1, 20000);
            StructureUpkeepPlayerBuiltOnly = BindSynced(config, configSync, "9 - Structure Upkeep", "StructureUpkeepPlayerBuiltOnly", true, "Only repair pieces a player placed (the piece has a creator). World-generated ruins are spawned deliberately pre-damaged; turning this off will gradually restore every abandoned village and dungeon on the map to pristine.");
            StructureUpkeepQuietSeconds = BindSynced(config, configSync, "9 - Structure Upkeep", "StructureUpkeepQuietSeconds", 0f, "Repair hold (no heal under attack). 0 = off: upkeep repairs every damaged piece on each pass, as before 1.12.12. Above 0: a piece or boat that lost health less than this many seconds ago is left alone, so a raid's damage adds up instead of being reset every pass. Any loss counts, a hit from anyone (the piece's owner included) or weather wear, because the server cannot tell them apart; rain wear stops at half health, so rained-on pieces are healed one quiet window later. Suggested for PvP servers: 300. Read at use time; safe to edit while running.", 0f, 3600f);
            BoatUpkeepEnabled = BindSynced(config, configSync, "18 - Boat Upkeep", "BoatUpkeepEnabled", true, "Repair damaged boats (Raft, Karve, Longship, Drakkar) to full health on their own schedule, independent of structure upkeep. A boat someone is aboard or beside is repaired through that player's own game (vanilla's repair message, no hammer, no effects); a boat nobody is near is written by the server. Read at use time; safe to edit while running.");
            BoatUpkeepInterval = BindSynced(config, configSync, "18 - Boat Upkeep", "BoatUpkeepInterval", 60f, "Seconds between boat repair passes. Each pass looks around every connected player (StructureUpkeepPlayerRadius) and walks the world's hulls in the background within the frame budget. A boat under attack is repaired to full on each pass, so a short interval makes it hard to sink.", 5f, 600f);

            PlacementGuardEnabled = BindSynced(config, configSync, "19 - Plant & Terrain Guard", "PlacementGuardEnabled", true, "Stop bulk planting: a client that creates more crops than PlacementGuardMaxPlantBatch within half a second (a planting mod - vanilla places one piece per 0.4 s) has that batch removed and is kicked with the section-12 kick message; adminlist admins are exempt (ModEnforcementAdminBypass). Was ModEnforcementPlacementGuard in section 12; carried across automatically.");
            PlacementGuardMaxPlantBatch = BindSyncedInt(config, configSync, "19 - Plant & Terrain Guard", "PlacementGuardMaxPlantBatch", 4, "Most crop/plant placements allowed in any 0.5 s burst before the placement guard acts. Vanilla places one piece per 0.4 s. Was ModEnforcementMaxPlantBatch in section 12; carried across automatically.", 2, 20);
            TerrainGuardEnabled = BindSynced(config, configSync, "19 - Plant & Terrain Guard", "TerrainGuardEnabled", true, "Judge every terrain edit a client sends (the zone's _TerrainCompiler data) against what vanilla tools can produce - each op is counted by the game itself and marks at most a 3 m disc plus a 7x7 paint square (about 78 vertices; 454 for Deep North snow) - and stop bulk edits: a modded client flattening or raising an area in one stroke, an oversized hoe, a scripted hoe. Read at use time; safe to edit while running.");
            TerrainGuardAdminBypass = BindSynced(config, configSync, "19 - Plant & Terrain Guard", "TerrainGuardAdminBypass", true, "Accept every terrain edit from an adminlist admin, whatever client mod produced it (Infinity Hammer, World Edit Commands, an oversized hoe). Their edits are logged (TerrainGuardLogAdminEdits) and become the new known-good ground.");
            TerrainGuardMaxVerticesPerWrite = BindSyncedInt(config, configSync, "19 - Plant & Terrain Guard", "TerrainGuardMaxVerticesPerWrite", 1500, "Absolute ceiling on heightmap vertices (1 m grid, height or paint) one incoming terrain write may change, whatever its op count says. A write normally carries one op (~78 vertices); a few seconds of lag can bundle several - 1500 is about eight seconds of hoeing flat out. Below this the write is still held to 130 vertices per op it records (470 in the Deep North), and an op radius above vanilla's (6 m; 10 m Deep North) is refused outright. On a pre-1.0 world a non-admin running the vanilla 'optterrain' console command can fold legacy ground edits into one write and trip this; run it as an admin.", 200, 20000);
            TerrainGuardMaxVerticesPerMinute = BindSyncedInt(config, configSync, "19 - Plant & Terrain Guard", "TerrainGuardMaxVerticesPerMinute", 15000, "Most vertices one player may change across all their writes in any rolling 60 s window. A hoe's hard cap is 2.5 uses a second = about 11,700 marks a minute counting re-touched ground; sustained play is well under half that. In the Deep North, where the world itself paints terrain faster than any ceiling (hearths melt snow five times a second, every step is a snow op), only HEIGHT changes count against it - a bulk edit needs heights, and no world op there moves more than 13.", 1000, 500000);
            TerrainGuardMaxOpsPerMinute = BindSyncedInt(config, configSync, "19 - Plant & Terrain Guard", "TerrainGuardMaxOpsPerMinute", 600, "Most terrain ops (as counted by the game) one player may record in any rolling 60 s window. Vanilla places one hoe/cultivator op per 0.4 s = 150 a minute at the hard cap, a pickaxe about one a swing, and a burning building adds one per piece that catches. Not applied in the Deep North (see TerrainGuardMaxVerticesPerMinute).", 50, 50000);
            TerrainGuardMaxZonesPerMinute = BindSyncedInt(config, configSync, "19 - Plant & Terrain Guard", "TerrainGuardMaxZonesPerMinute", 30, "Most distinct 64 m zones one player may edit in any rolling 60 s window. Running flat out while hoeing crosses about 7 zones a minute, plus the neighbours an op at a zone edge touches - about 12 is the vanilla ceiling.", 4, 500);
            TerrainGuardRevert = BindSynced(config, configSync, "19 - Plant & Terrain Guard", "TerrainGuardRevert", true, "Put the zone's ground back the way it was before the offending write (the server keeps the previous copy) on every player's screen, the offender's included, and take the compiler off that client so its further edits go nowhere.");
            TerrainGuardKick = BindSynced(config, configSync, "19 - Plant & Terrain Guard", "TerrainGuardKick", true, "Disconnect the offending client. Off = flag, revert, keep them connected (each further edit is judged again).");
            TerrainGuardKickMessage = BindSynced(config, configSync, "19 - Plant & Terrain Guard", "TerrainGuardKickMessage", "Bulk terrain editing is not allowed on this server.", "Shown to the player the terrain guard stops, as a centre banner and a chat line: 5 seconds before the kick (TerrainGuardKick on), or when their edit is undone without a kick (TerrainGuardKick off).");
            TerrainGuardLogAdminEdits = BindSynced(config, configSync, "19 - Plant & Terrain Guard", "TerrainGuardLogAdminEdits", true, "Log an admin's edits that would have tripped the guard ('admin bypass, accepted'), so the bypass can be seen working.");
            TerrainGuardDiscordNotify = BindLocal(config, "19 - Plant & Terrain Guard", "TerrainGuardDiscordNotify", false, "Post a line to the Discord webhook (section 14) when the guard stops an edit. Off until the wording is approved.");
            TerrainGuardDiscordTemplate = BindLocal(config, "19 - Plant & Terrain Guard", "TerrainGuardDiscordTemplate", ":shield: **Terrain guard** - {action} **{player}** ({platform}): {what} near ({x}, {z}). Ground restored.", "Discord line for a stopped edit. Placeholders: {player} {platform} {what} (the finding, e.g. '4122 vertices rewritten with no op recorded (direct write)') {x} {z} {action} (\"kicked\" or \"flagged\").");

            RoutedSenderGuardEnabled = BindSynced(config, configSync, "12 - Security", "RoutedSenderGuardEnabled", true, "Drop a routed RPC whose claimed sender is not the connection it arrived on. A vanilla client always writes its own id there; a modded one can write anyone's (or 0, which skips the mod-enforcement check), which let it get an innocent player kicked as 'non-vanilla' while it escaped, and made the pickup and auto-harvest handlers trust a forged peer. The real sender is logged to the security audit (at most once a minute per player); adminlist admins are not checked. Read at use time; safe to edit while running.");

            BeehivesAnywhere = BindSynced(config, configSync, "21 - Beehives", "BeehivesAnywhere", false, "Let beehives make honey in biomes the game refuses (vanilla says 'The bees don't like this biome'). Works for every player: where nobody's game runs the hive the server makes the honey itself, at the hive's normal rate and cap. Without Alice an EMPTY hive there still says the bees don't like the biome and shows no bees, but it fills and is collected as usual; the server cannot see roofs, so there the open-space rule is not applied. With Alice (section 20 on) the hive behaves completely normally. Safe to edit while running.");
            BeehiveBiomes = BindSynced(config, configSync, "21 - Beehives", "BeehiveBiomes", "All", "Which biomes BeehivesAnywhere unlocks: All (modded biomes too), or a comma-separated list of Meadows, BlackForest, Swamp, Mountain, Plains, Mistlands, AshLands, DeepNorth, Ocean. A modded biome can be given as its number. Biomes the game already allows always work.");
            AliceLinkEnabled = BindLocal(config, "20 - Alice Link", "AliceLinkEnabled", false, "Talk to Alice, the optional PC-only client companion mod. Off = the server never advertises itself and behaves exactly as it does with no Alice anywhere. On = a client that has Alice answers the server's hello and gets the extras below; every other client is untouched (vanilla clients ignore the hello). Alice only ever shows or switches what the server already does, so a server with this on works the same for a player without it. Local to this server (not synced to clients, which need not carry ServerSync). Read at use time; safe to edit while running - switching it off stops all Alice traffic within seconds.");
            AliceLinkProduction = BindLocal(config, "20 - Alice Link", "AliceLinkProduction", true, "Let Alice players see why a kiln, smelter or fire is or is not being fed and switch fuel and ore supply on and off per station, or for every station around them. Needs ProductionSupplyEnabled (section 3). The emote switches keep working with or without this.");
            AliceLinkContainers = BindLocal(config, "20 - Alice Link", "AliceLinkContainers", true, "Tell Alice the real grid size of every grown chest (so the extra rows show correctly), let an Alice player ask the server to open a chest whose owner's game cannot (the vanilla 'it just will not open' case), and recover the item cache from a key press.");
            AliceLinkTidyChests = BindLocal(config, "20 - Alice Link", "AliceLinkTidyChests", true, "Keep grown chests (section 5) tidy for Alice players: while nobody without Alice is within 160 m of a chest, no stack is parked in its bottom row and what the server puts in goes to the top. A player without Alice still needs the parked stack to see the extra rows, so near one everything works as before. Only matters while AliceLinkEnabled is on.");
            PlayerBagRows = BindSyncedInt(config, configSync, "22 - Player Bag", "PlayerBagRows", 4, "Least rows every player's own bag has, 4 to 9. 4 = off (the game's size). NEEDS ALICE: a server cannot change a bag, so a player without Alice keeps their own. Uses the game's own bag size, the one traders sell rows for: it is saved with the character, so players KEEP the rows on other servers and without Alice, and lowering this later takes nothing away. Only ever adds rows.", 4, 9);
            AliceLinkStationRange = BindLocalRange(config, "20 - Alice Link", "AliceLinkStationRange", 12f, "Metres: furthest an Alice player may stand from one station and still switch it (measured from their character on the server, not from anything the client says).", 2f, 40f);
            AliceLinkAreaRadius = BindLocalRange(config, "20 - Alice Link", "AliceLinkAreaRadius", 32f, "Metres: largest radius an Alice player may use to list or bulk-switch stations around themselves.", 4f, 100f);
            AliceLinkAreaMaxRows = BindLocalRange(config, "20 - Alice Link", "AliceLinkAreaMaxRows", 128, "Most stations one Alice query or bulk switch returns or changes.", 8, 400);
            AliceLinkOpenRange = BindLocalRange(config, "20 - Alice Link", "AliceLinkOpenRange", 8f, "Metres: furthest an Alice player may be from a chest and ask the server to open it for them (measured from their character on the server).", 2f, 20f);
            AliceLinkRequestsPerSecond = BindLocalRange(config, "20 - Alice Link", "AliceLinkRequestsPerSecond", 20, "Messages per second one player's Alice may send before the server drops the excess. A real client sends a handful.", 5, 100);
            AliceLinkBurst = BindLocalRange(config, "20 - Alice Link", "AliceLinkBurst", 40, "Messages one player's Alice may send in a sudden burst before the per-second limit bites.", 10, 400);
            AliceLinkCrafting = BindLocal(config, "20 - Alice Link", "AliceLinkCrafting", true, "Let an Alice player craft and upgrade with materials from the chests around their crafting station. The server takes the materials out of the chests in one step, holds them in escrow for the few seconds of the craft, and hands them back (to the same chest, else a neighbour, else the item cache) if the craft does not happen. Nothing is ever put in the player's bag.");
            AliceLinkBuildFromChests = BindLocal(config, "20 - Alice Link", "AliceLinkBuildFromChests", true, "Let an Alice player build with materials from the chests around them. Same escrow as crafting: the missing materials of the piece in their hand are held for them while they build, and go back to the chests the moment they put the hammer away.");
            AliceLinkCraftCheated = BindLocal(config, "20 - Alice Link", "AliceLinkCraftCheated", true, "Let crafting and building from chests use stacks the game has marked as cheated (items from admin commands, or loot from creatures hit with cheated gear - the mark spreads to a whole stack when one marked item is merged into it, and the vacuum merges like the game does). On (default since 1.13.1): those stacks are used like any other. NOTE: what is crafted from a cheated chest stack is NOT marked cheated, because chest materials never pass through the bag where the game would put the mark on the result. Off: cheated stacks are never taken from chests, and Alice 0.15.1+ stops counting them in its menus. A config file saved by 1.13.0 or older keeps the value it has (off) until you change it.");
            AliceLinkCraftRange = BindLocalRange(config, "20 - Alice Link", "AliceLinkCraftRange", 20f, "Metres: how far from the crafting station (or from the player, when building or crafting with no station) chests are searched for materials. Only player-built chests the player may open (privacy, guard stones) that nobody has open.", 4f, 50f);
            AliceLinkEscrowSeconds = BindLocalRange(config, "20 - Alice Link", "AliceLinkEscrowSeconds", 30, "Seconds a crafting or upgrading reservation is held before the server hands it back. Longer than the longest craft: an upgrade takes about 8 s plus 1 s per target quality at the station, less with skill, so a quality-10 upgrade at low skill is around 18 s. The hold only matters when a client vanishes without disconnecting; a disconnect hands the reservation back at once.", 10, 120);
            AliceLinkBuildEscrowSeconds = BindLocalRange(config, "20 - Alice Link", "AliceLinkBuildEscrowSeconds", 60, "Seconds a building reservation is held before the server hands it back. Alice reserves the next piece's materials ahead of the click so placing stays instant, renews the reservation before it ends, and cancels it when the piece is put away; this is only the backstop for a player who vanishes.", 20, 300);
            AliceLinkVacuum = BindLocal(config, "20 - Alice Link", "AliceLinkVacuum", true, "Let Alice cooperate with the vacuum (section 4). Needs VacuumEnabled. Master switch for the four below; off = the vacuum treats every player exactly as it does without Alice. The vacuum itself, and what a player without Alice sees of it, never changes.");
            AliceLinkVacuumRelease = BindLocal(config, "20 - Alice Link", "AliceLinkVacuumRelease", true, "When a chest wants a ground stack that an Alice player's game owns, ask that game to hand the stack to the server instead of claiming it and waiting a second for the owner to notice. The stack moves into the chest the moment the server's own copy proves the hand-over; if the player is picking it up, does not answer, or anything looks off, nothing moves and the ordinary claim-and-wait path applies. Nothing is ever moved on the client's word alone.");
            AliceLinkVacuumNudge = BindLocal(config, "20 - Alice Link", "AliceLinkVacuumNudge", true, "Let an Alice player's game tell the server about the item drops it just created (mined, killed, dropped) so the vacuum looks at them within a fraction of a second instead of at its next pass. Only stacks that player's game owns, near that player's character, are looked at; the vacuum's own rules still decide everything.");
            AliceLinkContainerPrefs = BindLocal(config, "20 - Alice Link", "AliceLinkContainerPrefs", true, "Let Alice players set per-chest vacuum settings on chests they may open: vacuum on or off, only a listed set of item types, a sink that takes whatever no matching chest wants, or a shorter reach. Settings live in Wonderland.ContainerPrefs.<world>.dat. With this off (or the Alice link off) every stored setting is ignored and the vacuum behaves as it always did; the file is kept, so switching it back on restores them.");
            AliceLinkVacuumToasts = BindLocal(config, "20 - Alice Link", "AliceLinkVacuumToasts", true, "Tell Alice players standing near a chest what the vacuum just put in it (an aggregated 'Wood x40 -> Chest' line). Sent only after the chest was really written.");

            StarterGrantEnabled = BindSynced(config, configSync, "10 - Starter Grant", "StarterGrantEnabled", true, "Grant a one-time starter kit and boat the first time a character is seen in this world. Recorded as a world global key per character (wonderland_starter_<playerID>), saved with the world.");
            StarterKitItems = BindSynced(config, configSync, "10 - Starter Grant", "StarterKitItems", "Wood:50,Stone:10,Flint:5,AxeFlint:1,KnifeFlint:1,SpearFlint:1,PickaxeAntler:1", "Comma-separated PrefabName:Amount pairs spawned as ground items at spawn.");
            StarterBoatPrefab = BindSynced(config, configSync, "10 - Starter Grant", "StarterBoatPrefab", "Karve", "Vanilla hull prefab name granted (e.g. Raft, Karve, VikingShip).");
            StarterBoatSearchRadius = BindSynced(config, configSync, "10 - Starter Grant", "StarterBoatSearchRadius", 200f, "Radius to search for water near spawn to place the boat in. The search always starts at the shoreline nearest the player and works outward, so this is a ceiling, not a target.", 20f, 1500f);
            StarterBoatMapPin = BindSynced(config, configSync, "10 - Starter Grant", "StarterBoatMapPin", true, "Send a vanilla map pin discovery to the player's map marking the starter boat.");

            DiscordNotifyEnabled = BindLocal(config, "14 - Discord Notify", "DiscordNotifyEnabled", true, "Master switch for Discord webhook announcements. Has no effect until DiscordWebhookUrl is set.");
            DiscordWebhookUrl = BindLocal(config, "14 - Discord Notify", "DiscordWebhookUrl", "", "Discord webhook URL to post announcements to (Server Settings -> Integrations -> Webhooks in Discord). Local to this server only - never synced to clients, unlike most settings above.");
            DiscordNotifyServerStatus = BindLocal(config, "14 - Discord Notify", "DiscordNotifyServerStatus", true, "Announce when the server comes online (world finished loading) and when it shuts down.");
            DiscordNotifyLogins = BindLocal(config, "14 - Discord Notify", "DiscordNotifyLogins", true, "Announce when a player connects or disconnects.");
            DiscordUsername = BindLocal(config, "14 - Discord Notify", "DiscordUsername", "Wonderland", "Display name the webhook posts under in Discord. Empty uses the webhook's own configured name.");
            DiscordJoinMessage = BindLocal(config, "14 - Discord Notify", "DiscordJoinMessage", "🟢 **{player}** ({platform}) joined **{world}**\n-# {playercount} online · {players}", "Message posted when a player connects. Placeholders (any template can use any of them): {player} {platform} {boss} {world} {uptime} {playercount} {players} {time} {version} {mention}. {platform} is where {player} is playing from - PC, Xbox, PlayStation or Switch 2 (blank if the game did not say) - and each name in {players} carries its own in brackets; {time} is a live Discord timestamp ('5 minutes ago', shown in each reader's own timezone); {mention} is DiscordMention below (blank = simply removed). Discord markdown works: **bold**, *italic*, `code`; write \\n for a new line and start a line with -# for Discord's small grey subtext.");
            DiscordLeaveMessage = BindLocal(config, "14 - Discord Notify", "DiscordLeaveMessage", "🔴 **{player}** ({platform}) left **{world}**\n-# {playercount} online · {players}", "Message posted when a player disconnects ({playercount}/{players} are who is left). Placeholders (any template can use any of them): {player} {platform} {boss} {world} {uptime} {playercount} {players} {time} {version} {mention}. {platform} is where {player} is playing from - PC, Xbox, PlayStation or Switch 2 (blank if the game did not say) - and each name in {players} carries its own in brackets; {time} is a live Discord timestamp ('5 minutes ago', shown in each reader's own timezone); {mention} is DiscordMention below (blank = simply removed). Discord markdown works: **bold**, *italic*, `code`; write \\n for a new line and start a line with -# for Discord's small grey subtext.");
            DiscordServerOnlineMessage = BindLocal(config, "14 - Discord Notify", "DiscordServerOnlineMessage", "🟢 **{world}** is online · started {time}\n-# Wonderland {version}", "Message posted once the world has finished loading. Placeholders (any template can use any of them): {player} {platform} {boss} {world} {uptime} {playercount} {players} {time} {version} {mention}. {platform} is where {player} is playing from - PC, Xbox, PlayStation or Switch 2 (blank if the game did not say) - and each name in {players} carries its own in brackets; {time} is a live Discord timestamp ('5 minutes ago', shown in each reader's own timezone); {mention} is DiscordMention below (blank = simply removed). Discord markdown works: **bold**, *italic*, `code`; write \\n for a new line and start a line with -# for Discord's small grey subtext.");
            DiscordServerOfflineMessage = BindLocal(config, "14 - Discord Notify", "DiscordServerOfflineMessage", "🔴 **{world}** is offline · {time}", "Message posted on shutdown. Placeholders (any template can use any of them): {player} {platform} {boss} {world} {uptime} {playercount} {players} {time} {version} {mention}. {platform} is where {player} is playing from - PC, Xbox, PlayStation or Switch 2 (blank if the game did not say) - and each name in {players} carries its own in brackets; {time} is a live Discord timestamp ('5 minutes ago', shown in each reader's own timezone); {mention} is DiscordMention below (blank = simply removed). Discord markdown works: **bold**, *italic*, `code`; write \\n for a new line and start a line with -# for Discord's small grey subtext.");

            VitalsGuardEnabled = BindSynced(config, configSync, "12 - Security", "VitalsGuardEnabled", true, "Flag max HP above a configured ceiling and implausible current stamina. Detect-only: neither can be corrected from the server - the owning client rewrites both every second and discards stale server writes while moving.");
            VitalsGuardInterval = BindSynced(config, configSync, "12 - Security", "VitalsGuardInterval", 5f, "Seconds between vitals checks.", 1f, 60f);
            MaxHealthCeiling = BindSynced(config, configSync, "12 - Security", "MaxHealthCeiling", 0f, "Max HP above this is flagged in the security log (once per distinct value per player). 0 disables.", 0f, 5000f);
            StaminaPlausibilityCeiling = BindSynced(config, configSync, "12 - Security", "StaminaPlausibilityCeiling", 500f, "Current stamina above this is flagged (detect-only - there is no real max to clamp to). 0 disables.", 0f, 5000f);
            PositionWatchEnabled = BindSynced(config, configSync, "12 - Security", "PositionWatchEnabled", true, "Flag implausible movement speed and likely fly/noclip.");
            PositionWatchInterval = BindSynced(config, configSync, "12 - Security", "PositionWatchInterval", 3f, "Seconds between position checks.", 0.5f, 30f);
            SpeedPlausibilityCeiling = BindSynced(config, configSync, "12 - Security", "SpeedPlausibilityCeiling", 40f, "Movement speed (m/s) above which a player is flagged.", 5f, 200f);
            FlyDetectionTolerance = BindSynced(config, configSync, "12 - Security", "FlyDetectionTolerance", 15f, "Meters a player's Y can exceed expected ground height before being flagged. Deliberately generous - mining/caving produces real negative deltas too.", 1f, 200f);
            ItemIntegritySweepEnabled = BindSynced(config, configSync, "12 - Security", "ItemIntegritySweepEnabled", true, "Periodically check every tracked container's inventory for fabricated items. Containers only - a player's own bag is never networked to the server, so there is nothing there to check.");
            ItemIntegritySweepInterval = BindSynced(config, configSync, "12 - Security", "ItemIntegritySweepInterval", 30f, "Seconds between integrity sweep batches.", 5f, 600f);
            ItemIntegritySweepBatchSize = BindSyncedInt(config, configSync, "12 - Security", "ItemIntegritySweepBatchSize", 25, "How many container ZDOs to advance the scanner by per sweep.", 1, 500);
            ItemIntegritySweepCorrect = BindSynced(config, configSync, "12 - Security", "ItemIntegritySweepCorrect", false, "If true, remove implausible items outright instead of only logging them.");
            SecurityLogEnabled = BindLocal(config, "12 - Security", "SecurityLogEnabled", true, "Write security audit flags to a separate dedicated log file in addition to console/LogOutput.");
            SecurityLogFileName = BindLocal(config, "12 - Security", "SecurityLogFileName", "logs/wonderland_security.log", "Relative path from BepInEx root for the dedicated security log file.");
            EquipmentGuardEnabled = BindSynced(config, configSync, "12 - Security", "EquipmentGuardEnabled", true, "Periodically scan connected players for equipped banned, cheat, or over-tier items, or impossible quality.");
            EquipmentGuardInterval = BindSynced(config, configSync, "12 - Security", "EquipmentGuardInterval", 5f, "Seconds between equipment guard scans.", 1f, 60f);
            MaxAllowedTier = BindSynced(config, configSync, "12 - Security", "MaxAllowedTier", "Auto", "Maximum allowed item progression tier on the server. 'Auto' (default) dynamically tracks world boss defeats (starts at BlackForest, unlocks Swamp on The Elder, Mountain on Bonemass, Plains on Moder, Mistlands on Yagluth, Ashlands on The Queen, DeepNorth on Fader). Or set to a fixed tier override: None, Meadows, BlackForest, Swamp, Mountain, Plains, Mistlands, Ashlands. 'None' disables progression checking. Item tiers are derived from the game's recipe/smelter/station data at world start; the resulting table is written to BepInEx/config/Wonderland.ProgressionTiers.txt.");
            BannedItemsList = BindSynced(config, configSync, "12 - Security", "BannedItemsList", "SwordCheat,SledgeCheat,ClubCheat,ArmorIronChestCheater,HelmetCheater", "Comma-separated list of item prefab names that are strictly banned from being equipped or stored.");
            EquipmentGuardEnforceQuality = BindSynced(config, configSync, "12 - Security", "EquipmentGuardEnforceQuality", true, "Flag items whose equipped quality exceeds the item's maximum legitimate quality. Items whose recipe uses an upgrader resource (Valheim 1.0's upgrader crafting stations) are exempt, since they legitimately exceed the base max quality.");
            EquipmentGuardKick = BindSynced(config, configSync, "12 - Security", "EquipmentGuardKick", false, "If true, automatically kicks players who equip banned items or items exceeding MaxAllowedTier. If false, logs the violation only.");
            EquipmentGuardKickMessage = BindSynced(config, configSync, "12 - Security", "EquipmentGuardKickMessage", "Security violation: Unauthorized or high-tier equipment detected", "Message shown to a player the equipment guard is about to kick, as a centre banner. {item} is the item (shown in the player's language), {slot} where it is worn, {seconds} the time left to take it off (0 at the kick itself). Example: Take off {item} ({slot}) - it is ahead of this world. Disconnecting in {seconds} s.");
            EquipmentGuardKickGraceSeconds = BindSynced(config, configSync, "12 - Security", "EquipmentGuardKickGraceSeconds", 20f, "With EquipmentGuardKick on: seconds of flagged gear a player may wear in total before the kick, added up over every flagged item (5 s of a helmet + 10 s of a sword + 5 s of a chest piece = 20 s). The banner repeats every scan with the time left; the clock pauses while nothing flagged is worn (a weapon moved to the back still counts as worn), carries over a reconnect, and starts fresh after a kick so a returning player has the full time to take their gear off. Counted in EquipmentGuardInterval steps. 0 = kick on the first scan.", 0f, 120f);
            GuardsAcceptUnverifiedBuild = BindSynced(config, configSync, "12 - Security", "GuardsAcceptUnverifiedBuild", false, "Fail-safe: the terrain guard, the equipment guard and the container sweep read game data formats directly, so they run only on the Valheim builds this Wonderland build was checked against (logged at world start by [GuardVersionGate]). After a game update they pause - nothing reverted, kicked or removed by them - until Wonderland is updated. true runs them anyway on an unchecked build: only after checking the security log for false kicks.");
            SecurityWebhookUrl = BindLocal(config, "12 - Security", "SecurityWebhookUrl", "", "PRIVATE. A Discord webhook for an admins-only channel: every security-log entry (terrain guard stops, equipment guard flags and kicks, container sweep removals, mod enforcement) is posted there too. Separate from DiscordWebhookUrl, which is usually a public world feed. Kept in this server file only: never synced to clients, never logged. Empty = security log file only.");
            SecurityWebhookMention = BindLocal(config, "12 - Security", "SecurityWebhookMention", "", "Optional: <@&ROLE_ID> or <@USER_ID> to ping with each security alert. Empty = nobody is pinged (nothing in an alert can ping, a player named @everyone included).");
            SecurityWebhookCooldownSeconds = BindLocalRange(config, "12 - Security", "SecurityWebhookCooldownSeconds", 60f, "After an alert about a player (or a place) in one category, further ones within this time are counted and summed up in the next alert instead of each being posted. The whole feed is also held to 10 posts a minute.", 0f, 3600f);
            EquipmentGuardAdminBypass = BindSynced(config, configSync, "12 - Security", "EquipmentGuardAdminBypass", true, "If true, authenticated server admins on adminlist.txt completely bypass all equipment, quality, and progression tier checks.");
            ProgressionItemExemptions = BindSynced(config, configSync, "12 - Security", "ProgressionItemExemptions", "Feathers,BoneFragments,Resin,Flint,Wood,Stone,LeatherScraps,DeerHide,ArrowWood,ArrowFlint,ArrowFire,Raspberry,Blueberries,Mushroom,MushroomYellow,MushroomBlue,Dandelion,Honey,Thistle", "Comma-separated prefab names that override the derived tier table. 'Prefab' = unrestricted at any tier; 'Prefab:Tier' = pinned to that tier, raising or lowering whatever was derived (e.g. Feathers, CustomItem:Swamp). Hot-reloaded. Check BepInEx/config/Wonderland.ProgressionTiers.txt to see what was derived for each item before pinning.");
            ForcePlayerMapPosition = BindSynced(config, configSync, "12 - Security", "ForcePlayerMapPosition", false, "Force all players to be publicly visible on the map and minimap for all players, overriding the client-side 'Visible to other players' checkbox.");
            ForcePlayerMapPositionAdminBypass = BindSynced(config, configSync, "12 - Security", "ForcePlayerMapPositionAdminBypass", true, "If true, authenticated server admins can toggle off their map visibility to spectate in stealth.");

            ModEnforcementEnabled = BindSynced(config, configSync, "12 - Security", "ModEnforcementEnabled", true, "Enforce that connecting clients are vanilla Valheim clients. Non-vanilla clients are flagged and kicked.");
            ModEnforcementAdminBypass = BindSynced(config, configSync, "12 - Security", "ModEnforcementAdminBypass", true, "Bypass mod enforcement for authenticated server admins based solely on the server passing the adminlist check.");
            ModEnforcementKick = BindSynced(config, configSync, "12 - Security", "ModEnforcementKick", true, "If true, automatically disconnects/kicks non-vanilla clients. If false, logs audit flags only.");
            ModEnforcementKickMessage = BindSynced(config, configSync, "12 - Security", "ModEnforcementKickMessage", "Vanilla enforcement enabled, connect fairly with vanilla only client", "Disconnect/kick message clearly displayed to kicked clients.");
            ModEnforcementStrictVersion = BindSynced(config, configSync, "12 - Security", "ModEnforcementStrictVersion", true, "Enforce strict vanilla regex validation on client version strings during PeerInfo handshake.");
            ModEnforcementUseIncompatibleVersion = BindSynced(config, configSync, "12 - Security", "ModEnforcementUseIncompatibleVersion", true, "If true (default), disconnected clients receive 'Failed to connect: Incompatible version' (ErrorVersion), signaling that their modded client does not match this server. If false, sends 'Kicked' (ErrorKicked).");
            ModEnforcementInspectRoutedRpc = BindSynced(config, configSync, "12 - Security", "ModEnforcementInspectRoutedRpc", true, "Intercept in-game routed RPCs and kick clients sending non-vanilla RPC method hashes.");
            ModEnforcementActiveProbe = BindSynced(config, configSync, "12 - Security", "ModEnforcementActiveProbe", true, "Actively probe connecting clients with known mod framework handshake challenges (ServerSync, Jotunn, ValheimPlus, AzuAntiCheat) to detect modded clients.");

            DiscordLifecycleInterval = BindLocal(config, "14 - Discord Notify", "DiscordLifecycleInterval", 3f, "Seconds between the sweep that detects player deaths.");
            DiscordNotifyDeaths = BindLocal(config, "14 - Discord Notify", "DiscordNotifyDeaths", true, "Post in Discord whenever a connected player dies.");
            DiscordDeathMessage = BindLocal(config, "14 - Discord Notify", "DiscordDeathMessage", "💀 **{player}** died\n-# {playercount} online", "Message posted when a player dies. Placeholders (any template can use any of them): {player} {platform} {boss} {world} {uptime} {playercount} {players} {time} {version} {mention}. {platform} is where {player} is playing from - PC, Xbox, PlayStation or Switch 2 (blank if the game did not say) - and each name in {players} carries its own in brackets; {time} is a live Discord timestamp ('5 minutes ago', shown in each reader's own timezone); {mention} is DiscordMention below (blank = simply removed). Discord markdown works: **bold**, *italic*, `code`; write \\n for a new line and start a line with -# for Discord's small grey subtext.");
            DiscordNotifyFirstJoin = BindLocal(config, "14 - Discord Notify", "DiscordNotifyFirstJoin", true, "Post a welcome message in Discord the first time a new ACCOUNT (Steam / PlayStation / Xbox ID) ever joins this world. Decided from Valheim's own persisted player history in the world file, so anyone already in that history (everyone who has logged in since the Valheim 1.0 world format) is never welcomed as new, and a veteran rolling a new alt character isn't either. Independent of Starter Grant (section 10).");
            DiscordFirstJoinMessage = BindLocal(config, "14 - Discord Notify", "DiscordFirstJoinMessage", "🎉 Welcome **{player}** ({platform}) to **{world}** — first time here! {mention}\n-# Say hi 👋", "Message posted the first time an account joins (see DiscordNotifyFirstJoin); {player} is the character name they logged in with. Placeholders (any template can use any of them): {player} {platform} {boss} {world} {uptime} {playercount} {players} {time} {version} {mention}. {platform} is where {player} is playing from - PC, Xbox, PlayStation or Switch 2 (blank if the game did not say) - and each name in {players} carries its own in brackets; {time} is a live Discord timestamp ('5 minutes ago', shown in each reader's own timezone); {mention} is DiscordMention below (blank = simply removed). Discord markdown works: **bold**, *italic*, `code`; write \\n for a new line and start a line with -# for Discord's small grey subtext.");
            DiscordNotifyBossDefeats = BindLocal(config, "14 - Discord Notify", "DiscordNotifyBossDefeats", true, "Post in Discord when one of the five classic bosses (Eikthyr, The Elder, Bonemass, Moder, Yagluth) is defeated for the first time. Only fires once per boss per world - restarting the server won't re-post it.");
            DiscordNotifyHeartbeat = BindLocal(config, "14 - Discord Notify", "DiscordNotifyHeartbeat", false, "Post a periodic 'server is alive' status update in Discord, showing uptime and who's currently online - handy for a community to check who's playing without opening the game. Shares HeartbeatIntervalMinutes (section 1) with the log heartbeat unless DiscordHeartbeatIntervalMinutes below is set. Off by default since posting to a channel every 15 minutes adds up over a day - turn on if your community wants it, and set DiscordHeartbeatIntervalMinutes (e.g. 60) if that is too chatty for your channel.");
            DiscordHeartbeatMessage = BindLocal(config, "14 - Discord Notify", "DiscordHeartbeatMessage", "💚 **{world}** · up **{uptime}** · **{playercount}** online\n-# {players}", "Message posted for the Discord heartbeat above. Placeholders (any template can use any of them): {player} {platform} {boss} {world} {uptime} {playercount} {players} {time} {version} {mention}. {platform} is where {player} is playing from - PC, Xbox, PlayStation or Switch 2 (blank if the game did not say) - and each name in {players} carries its own in brackets; {time} is a live Discord timestamp ('5 minutes ago', shown in each reader's own timezone); {mention} is DiscordMention below (blank = simply removed). Discord markdown works: **bold**, *italic*, `code`; write \\n for a new line and start a line with -# for Discord's small grey subtext.");
            DiscordHeartbeatIntervalMinutes = config.Bind("14 - Discord Notify", "DiscordHeartbeatIntervalMinutes", 0f, new ConfigDescription("Minutes between Discord heartbeat posts. 0 (the default) shares HeartbeatIntervalMinutes from section 1 with the log heartbeat; any other value gives the Discord post its own timer - e.g. 60 for an hourly roster while the log keeps its 15-minute pulse. Anything between 0 and 1 is treated as 1 minute - Discord rate-limits webhooks.", new AcceptableValueRange<float>(0f, 1440f)));
            DiscordTemplateStyle = BindLocal(config, "14 - Discord Notify", "DiscordTemplateStyle", 0, "Internal: which message-template style this file has already been migrated to (1 = the 0.8.0 two-line style, 2 = 0.8.1 with the player's platform in the join / leave / first-join headline). Leave it alone - it only exists so a template you deliberately set back to the old wording is not migrated again on the next start.");
            DiscordAvatarUrl = BindLocal(config, "14 - Discord Notify", "DiscordAvatarUrl", "", "Image URL to post with as the avatar. Empty (the default) uses the webhook's own avatar as set up in Discord. Any public https image works - e.g. upload wonderland.png anywhere in your Discord, right-click it -> Copy Link.");
            DiscordMention = BindLocal(config, "14 - Discord Notify", "DiscordMention", "", "What the {mention} placeholder turns into - a role like <@&123456789012345678>, a user like <@123456789012345678>, or @everyone / @here. Empty (the default) means {mention} is removed and nothing is ever pinged; player names in messages can never ping either way. To get an id: Discord Settings -> Advanced -> Developer Mode, then right-click the role/user -> Copy ID. A role must have 'Allow anyone to @mention this role' on for a webhook ping to work. Used by the boss-defeat and first-join templates by default.");
            DiscordBossDefeatMessage = BindLocal(config, "14 - Discord Notify", "DiscordBossDefeatMessage", "⚔️ **{boss}** has fallen on **{world}**! {mention}\n-# {playercount} online: {players}", "Message posted when a boss is defeated. Placeholders (any template can use any of them): {player} {platform} {boss} {world} {uptime} {playercount} {players} {time} {version} {mention}. {platform} is where {player} is playing from - PC, Xbox, PlayStation or Switch 2 (blank if the game did not say) - and each name in {players} carries its own in brackets; {time} is a live Discord timestamp ('5 minutes ago', shown in each reader's own timezone); {mention} is DiscordMention below (blank = simply removed). Discord markdown works: **bold**, *italic*, `code`; write \\n for a new line and start a line with -# for Discord's small grey subtext.");

            BarrkBotExportEnabled = BindLocal(config, "17 - BarrkBOT Export", "BarrkBotExportEnabled", true, "Write BepInEx/config/Wonderland/barrkbot_wonderland.json for BarrkBOT (the community Discord bot that answers questions from files mods write on this box): who is online, per-player sessions / connected time / deaths, world progress (bosses), the world rates in force, and lifetime automation counters - all measured by the server itself. Harmless with no BarrkBOT installed; it is just a small JSON file. Off removes the file and pauses tracking (what was recorded stays in Wonderland.BarrkBot.<world>.dat). Local to this server, never synced to clients.");
            BarrkBotWriteSeconds = BindLocal(config, "17 - BarrkBOT Export", "BarrkBotWriteSeconds", 60f, "Seconds between rewrites of the export file (minimum 10). BarrkBOT sweeps every minute and calls a file stale after 60 minutes, so 60 is plenty.");
            BarrkBotReportedExport = BindLocal(config, "17 - BarrkBOT Export", "BarrkBotReportedExport", false, "Let Alice players who chose to share tell the server their own crafts, pieces built, trees felled, boss last hits and best skill, and write them - labelled as reported by the players themselves, never mixed into the server-measured file - to BepInEx/config/Wonderland/barrkbot_wonderland_reported.json for BarrkBOT. Off by default: it needs AliceLinkEnabled (section 20), a player must say yes in Alice first (nothing is sent before), and the numbers are the player's own word, kept apart in their own file. Switching it off deletes the file and Alice stops asking; what players reported is kept in the registry. A report that is implausibly large for the time since the last one is dropped whole, audited, and costs nobody anything.");
            BarrkBotReportMinSeconds = BindLocalRange(config, "17 - BarrkBOT Export", "BarrkBotReportMinSeconds", 60, "Seconds Alice players wait between two reports of their own statistics (a report sooner than 80% of this is answered 'too often'). Only used while BarrkBotReportedExport is on.", 30, 600);
            BarrkBotActivityExport = BindLocal(config, "17 - BarrkBOT Export", "BarrkBotActivityExport", false, "Write BepInEx/config/Wonderland/barrkbot_wonderland_activity.json: per player, measured by the server for everyone (console included) with nothing installed on their side - ground covered, time at the wheel of a ship, biomes visited and where they spend the most time, boss defeats they stood near, the materials the server took from chests for their crafts, and which client they connect with. Never a live position, never kills (a server cannot count those). Off by default: it is a new file BarrkBOT will pick up and read out; switch it on when you want it answered. Counters start when it is switched on; switching it off deletes the file and stops tracking.");
            BarrkBotBaseExport = BindLocal(config, "17 - BarrkBOT Export", "BarrkBotBaseExport", false, "Write BepInEx/config/Wonderland/barrkbot_wonderland_base.json: what the world's player-built chests hold right now (a snapshot from the last completed pass, never live), how the automatic smelter/kiln/fire feeding is doing, the last 24 hours of the vacuum, auto-harvest and station feeding, and Alice's counters. Measured by the server, once every ten minutes, in small slices that never take a noticeable bite of a frame. Off by default (a new file BarrkBOT will pick up and read out); switching it off deletes the file.");
            BarrkBotStockTopItems = BindLocalRange(config, "17 - BarrkBOT Export", "BarrkBotStockTopItems", 40, "How many item types the chest stock in barrkbot_wonderland_base.json lists, most plentiful first (0 leaves the stock block out entirely). Keep it modest: BarrkBOT's local provider reads at most 6,000 characters of a file.", 0, 100);

            MigrateLegacyConfig(config);
            MigrateDiscordTemplates(config);
            MigrateVacuumDefaults(config);
            MigrateSpawnDefaults(config);
        }

        /// <summary>Highest spawn-list defaults style this build knows (SpawnDefaultsStyle). 1 = the 1.12.10 lists,
        /// 2 = 1.12.11 (GoblinBruteBros off the night list: nothing vanilla spawns Hildir's brothers at night, so the
        /// entry could only ever delete the quest boss).</summary>
        private const int CurrentSpawnDefaultsStyle = 2;

        /// <summary>NightSpawnBlockedCreatures default of 1.12.10, the only release that had GoblinBruteBros on it.</summary>
        private const string NightSpawnDefaultCreatures11210 =
            "Draugr,Draugr_Elite,Wraith,Abomination,Deathsquito,Blob,BlobElite,StoneGolem," +
            "Seeker,SeekerBrood,SeekerBrute,SeekerQueen," +
            "Charred_Archer,Charred_Archer_Fader,Charred_Mage,Charred_Melee,Charred_Melee_Dyrnwyn,Charred_Melee_Fader,Charred_Twitcher,Charred_Twitcher_Summoned," +
            "Fenring,Fenring_Cultist,Fenring_Cultist_Hildir,Fenring_Cultist_Hildir_nochest," +
            "Goblin:Meadows|BlackForest,GoblinArcher:Meadows|BlackForest,GoblinBrute:Meadows|BlackForest,GoblinShaman:Meadows|BlackForest," +
            "GoblinBruteBros:Meadows|BlackForest,GoblinDeepNorth:Meadows|BlackForest," +
            "Skeleton:Meadows,Hatchling:Meadows|BlackForest,Ulv:Meadows|BlackForest,Tick:Meadows|BlackForest,Gjall:Meadows|BlackForest," +
            "Volture:Meadows|BlackForest,Morgen:Meadows|BlackForest,BlobLava:Meadows|BlackForest,FallenValkyrie:Meadows|BlackForest";

        /// <summary>RaidBlockedEvents default through 1.12.9. Its "fulling" matched no raid: the Fuling raid is army_goblin.</summary>
        private const string RaidDefaultEventsBefore11210 = "seeker,charred,fulling,gjall";

        /// <summary>NightSpawnBlockedCreatures default through 1.12.9: no Fuling, drake or other starter-land entry.</summary>
        private const string NightSpawnDefaultCreaturesBefore11210 =
            "Draugr,Draugr_Elite,Wraith,Abomination,Deathsquito,Blob,BlobElite,StoneGolem,Seeker,SeekerBrood,SeekerBrute,SeekerQueen,Charred_Archer,Charred_Archer_Fader,Charred_Mage,Charred_Melee,Charred_Melee_Dyrnwyn,Charred_Melee_Fader,Charred_Twitcher,Charred_Twitcher_Summoned,Fenring,Fenring_Cultist,Fenring_Cultist_Hildir,Fenring_Cultist_Hildir_nochest";

        /// <summary>
        /// 1.12.10 changed both default lists and left servers updated in place on the old ones (BepInEx keeps the
        /// file's value), so a server nobody edited by hand still let the Fuling raid through. Same rule as
        /// MigrateDiscordTemplates: a list still holding its exact previous default belongs to the mod and follows
        /// the new default; anything an admin changed is left alone. One-shot per style.
        /// </summary>
        private static void MigrateSpawnDefaults(ConfigFile config)
        {
            if (SpawnDefaultsStyle == null || SpawnDefaultsStyle.Value >= CurrentSpawnDefaultsStyle)
            {
                return;
            }
            int moved = 0;
            if (SpawnDefaultsStyle.Value < 1) // 1.12.9 and earlier lists -> 1.12.10
            {
                moved += MoveOffOldDefault(RaidBlockedEvents, RaidDefaultEventsBefore11210);
                moved += MoveOffOldDefault(NightSpawnBlockedCreatures, NightSpawnDefaultCreaturesBefore11210);
            }
            if (SpawnDefaultsStyle.Value < 2) // the 1.12.10 night list -> 1.12.11
            {
                moved += MoveOffOldDefault(NightSpawnBlockedCreatures, NightSpawnDefaultCreatures11210);
            }
            if (moved > 0)
            {
                WonderlandDebug.LogAlways($"[Config] {moved} of RaidBlockedEvents / NightSpawnBlockedCreatures were still on an earlier version's default list and have been moved to the {WonderlandPlugin.ModVersion} defaults (before 1.12.10 the raid list's 'fulling' never matched the Fuling raid, army_goblin; 1.12.10's night list held GoblinBruteBros, which could only ever delete Hildir's quest boss) - edit them in sections 6 and 7 if you want a different list.");
            }
            SpawnDefaultsStyle.Value = CurrentSpawnDefaultsStyle;
            config.Save();
        }

        /// <summary>Highest radii-defaults style this build knows (VacuumDefaultsStyle). 1 = 0.8.3: AutoHarvestRadius
        /// 8 -> 4.5 (one plot, not the farm) and VacuumRadius 10 -> 15 (30 m across).</summary>
        private const int CurrentVacuumDefaultsStyle = 1;

        /// <summary>Same rule as MigrateDiscordTemplates: a radius still holding its exact previous default belongs
        /// to the mod and follows the new default; anything an admin changed is left alone. One-shot per style.</summary>
        private static void MigrateVacuumDefaults(ConfigFile config)
        {
            if (VacuumDefaultsStyle == null || VacuumDefaultsStyle.Value >= CurrentVacuumDefaultsStyle)
            {
                return;
            }
            int moved = 0;
            if (VacuumDefaultsStyle.Value < 1) // 0.8.2 and earlier radii -> 0.8.3
            {
                moved += MoveOffOldDefault(AutoHarvestRadius, 8f);
                moved += MoveOffOldDefault(VacuumRadius, 10f);
            }
            if (moved > 0)
            {
                WonderlandDebug.LogAlways($"[Config] {moved} radius setting(s) were still on an earlier version's default and have been moved to the {WonderlandPlugin.ModVersion} defaults (AutoHarvestRadius {AutoHarvestRadius?.Value:0.#}, VacuumRadius {VacuumRadius?.Value:0.#} - each a radius, so twice that across) - set them back in section 2 if you preferred the old reach.");
            }
            VacuumDefaultsStyle.Value = CurrentVacuumDefaultsStyle;
            config.Save();
        }

        /// <summary>Highest template style this build knows; DiscordTemplateStyle records how far a .cfg has been
        /// brought. 1 = 0.8.0 (two lines, subtext, live timestamps), 2 = 0.8.1 (platform in the join / leave /
        /// first-join headline).</summary>
        private const int CurrentTemplateStyle = 2;

        /// <summary>
        /// BepInEx keeps whatever value is already in the .cfg on Bind, so a server updated in place would keep
        /// posting an older default forever. Each step below moves an entry still holding its exact previous
        /// default to the current default; anything an admin has edited differs from that string and is left
        /// exactly as it is. Steps run in order from the style the file is at, so a 0.7.2 file goes straight to
        /// the current default in step 1 (and step 2 then finds nothing on the 0.8.0 default), while a 0.8.0 file
        /// only takes step 2. One-shot: an admin who sets a template back to an old wording keeps it.
        /// </summary>
        private static void MigrateDiscordTemplates(ConfigFile config)
        {
            if (DiscordTemplateStyle == null || DiscordTemplateStyle.Value >= CurrentTemplateStyle)
            {
                return;
            }
            int style = DiscordTemplateStyle.Value;
            int moved = 0;
            if (style < 1) // 0.7.2 one-liners -> current
            {
                moved += MoveOffOldDefault(DiscordJoinMessage, "🟢 **{player}** joined the server");
                moved += MoveOffOldDefault(DiscordLeaveMessage, "🔴 **{player}** left the server");
                moved += MoveOffOldDefault(DiscordServerOnlineMessage, "🟢 **{world}** server is online");
                moved += MoveOffOldDefault(DiscordServerOfflineMessage, "🔴 **{world}** server is offline");
                moved += MoveOffOldDefault(DiscordDeathMessage, "\U0001F480 **{player}** died");
                moved += MoveOffOldDefault(DiscordFirstJoinMessage, "\U0001F389 **{player}** joined {world} for the first time - welcome!");
                moved += MoveOffOldDefault(DiscordBossDefeatMessage, "⚔️ **{boss}** has been defeated on {world}!");
                moved += MoveOffOldDefault(DiscordHeartbeatMessage, "\U0001F49A **{world}** heartbeat - up {uptime} | {playercount} player(s) online: {players}");
            }
            if (style < 2) // 0.8.0 headlines without the platform -> current
            {
                moved += MoveOffOldDefault(DiscordJoinMessage, "🟢 **{player}** joined **{world}**\n-# {playercount} online · {players}");
                moved += MoveOffOldDefault(DiscordLeaveMessage, "🔴 **{player}** left **{world}**\n-# {playercount} online · {players}");
                moved += MoveOffOldDefault(DiscordFirstJoinMessage, "🎉 Welcome **{player}** to **{world}** — first time here! {mention}\n-# Say hi 👋");
            }
            if (moved > 0)
            {
                WonderlandDebug.LogAlways($"[Config] {moved} Discord message template(s) were still on an earlier version's default and have been moved to the {WonderlandPlugin.ModVersion} style - edit them in section 14 if you preferred the old wording.");
            }
            DiscordTemplateStyle.Value = CurrentTemplateStyle;
            config.Save();
        }

        private static int MoveOffOldDefault(ConfigEntry<string>? entry, string previousDefault)
        {
            if (entry == null || entry.Value != previousDefault)
            {
                return 0;
            }
            entry.Value = (string)entry.DefaultValue;
            return 1;
        }

        private static int MoveOffOldDefault(ConfigEntry<float>? entry, float previousDefault)
        {
            if (entry == null || entry.Value != previousDefault)
            {
                return 0;
            }
            entry.Value = (float)entry.DefaultValue;
            return 1;
        }

        // ------------------------------------------------------------------
        // Legacy config migration (Fatty's pattern - see Fatty/Configuration/ConfigManager.cs).
        //
        // The server-only rebuild renamed or dropped every key from the pre-rebuild mod. BepInEx keys a
        // setting by its (section, key) pair, so a rename makes Bind() find nothing: the new entry
        // starts at its default and the admin's tuned value is left behind in the .cfg as a silent
        // orphan. ConfigFile keeps every line it read but never bound to in its OrphanedEntries
        // dictionary (ConfigDefinition -> raw unparsed string) - reached by reflection since its
        // accessibility isn't part of BepInEx's public contract, and a migration that fails has to
        // stay a one-line log rather than take the whole config down.
        // ------------------------------------------------------------------
        private static void MigrateLegacyConfig(ConfigFile config)
        {
            bool removedAny = false;

            // Renamed, same concept, straightforward carry-across.
            removedAny |= TryMigrate(config, "3 - Inventory & Vacuum", "ContainerVacuumEnabled", VacuumEnabled);
            removedAny |= TryMigrate(config, "3 - Inventory & Vacuum", "ContainerVacuumRadius", VacuumRadius);
            removedAny |= TryMigrate(config, "3 - Inventory & Vacuum", "ContainerVacuumInterval", VacuumInterval);
            removedAny |= TryMigrate(config, "5 - Production & AutoFuel", "AutoFuelLightSources", ProductionSupplyEnabled);
            removedAny |= TryMigrate(config, "5 - Production & AutoFuel", "AutoFuelRadius", ProductionSupplyRange);
            removedAny |= TryMigrate(config, "8 - World & Portals & Raids", "BlockHighTierRaidsInLowBiomes", RaidBlockEnabled);
            // 0.1.0 -> 0.2.0: the Vitality section went away (its max-HP floor was verified impossible
            // server-side); its check interval moved next to the vitals guard it actually timed.
            removedAny |= TryMigrate(config, "11 - Vitality", "VitalityCheckInterval", VitalsGuardInterval);
            // 0.10.11 -> 0.11.0: the placement guard moved out of section 12 into its own section beside the
            // terrain guard, and lost the ModEnforcement prefix.
            removedAny |= TryMigrate(config, "12 - Security", "ModEnforcementPlacementGuard", PlacementGuardEnabled);
            removedAny |= TryMigrate(config, "12 - Security", "ModEnforcementMaxPlantBatch", PlacementGuardMaxPlantBatch);

            // Everything else pre-rebuild (combat/movement tuning, HUD, portals, craft-from-chests,
            // farming) has no destination - those features were cut, not renamed, per the plan doc.
            // Rather than hand-listing every one of those ~25 old keys here (a maintenance burden that
            // drifts the moment either list changes), whatever is left in OrphanedEntries after the
            // real migrations above is reported once as a single summary line, so an admin who goes
            // looking for a setting that vanished gets an answer instead of silence.
            var leftoverKeys = RemainingOrphanKeys(config);
            if (leftoverKeys.Count > 0)
            {
                WonderlandDebug.LogAlways($"[Config] {leftoverKeys.Count} setting(s) from the pre-rebuild mod no longer apply (that feature was removed in the server-only rebuild) and will be dropped from the config file: {string.Join(", ", leftoverKeys)}");
                removedAny = true;
            }

            if (removedAny)
            {
                config.Save();
            }
        }

        private static System.Collections.IDictionary GetOrphans(ConfigFile config)
        {
            try
            {
                var property = typeof(ConfigFile).GetProperty("OrphanedEntries",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                return property?.GetValue(config, null) as System.Collections.IDictionary;
            }
            catch
            {
                return null;
            }
        }

        private static List<string> RemainingOrphanKeys(ConfigFile config)
        {
            var names = new List<string>();
            var orphans = GetOrphans(config);
            if (orphans == null)
            {
                return names;
            }
            var keysToRemove = new List<object>();
            foreach (System.Collections.DictionaryEntry entry in orphans)
            {
                if (entry.Key is ConfigDefinition def)
                {
                    names.Add(def.Key);
                    keysToRemove.Add(entry.Key);
                }
            }
            foreach (object key in keysToRemove)
            {
                orphans.Remove(key);
            }
            return names;
        }

        /// <summary>
        /// Carries a renamed setting's raw value across to its new ConfigEntry, whatever T is - a
        /// value that can't be parsed as T is not worth guessing at, so the new entry just keeps its
        /// default and the admin is told why. Returns true if the orphan was found (and therefore
        /// removed) regardless of whether the value could be parsed, since the dead line needs
        /// dropping from the file either way.
        /// </summary>
        private static bool TryMigrate<T>(ConfigFile config, string oldSection, string oldKey, ConfigEntry<T>? target)
        {
            if (target == null)
            {
                return false;
            }

            var orphans = GetOrphans(config);
            if (orphans == null)
            {
                return false;
            }

            var oldDefinition = new ConfigDefinition(oldSection, oldKey);
            if (!orphans.Contains(oldDefinition))
            {
                return false;
            }

            string raw = orphans[oldDefinition] as string;
            orphans.Remove(oldDefinition);

            try
            {
                T value = (T)System.ComponentModel.TypeDescriptor.GetConverter(typeof(T)).ConvertFromInvariantString(raw);
                if (Equals(value, target.Value))
                {
                    return true;
                }
                target.Value = value;
                WonderlandDebug.LogAlways($"[Config] carried your old '{oldKey}' setting ({value}) across to '{target.Definition.Key}' (the setting was renamed or moved to another section).");
            }
            catch (System.Exception ex)
            {
                WonderlandDebug.LogWarning($"[Config] could not read the old '{oldKey}' setting (value was '{raw}'): {ex.Message}. '{target.Definition.Key}' keeps its default.");
            }
            return true;
        }

        private static ConfigEntry<float> BindSynced(ConfigFile cfg, ConfigSync sync, string section, string key, float def, string desc, float min = float.MinValue, float max = float.MaxValue)
        {
            ConfigDescription description = (min != float.MinValue && max != float.MaxValue)
                ? new ConfigDescription(desc, new AcceptableValueRange<float>(min, max))
                : new ConfigDescription(desc);

            var entry = cfg.Bind(section, key, def, description);
            sync.AddConfigEntry(entry);
            return entry;
        }

        private static ConfigEntry<int> BindSyncedInt(ConfigFile cfg, ConfigSync sync, string section, string key, int def, string desc, int min = int.MinValue, int max = int.MaxValue)
        {
            ConfigDescription description = (min != int.MinValue && max != int.MaxValue)
                ? new ConfigDescription(desc, new AcceptableValueRange<int>(min, max))
                : new ConfigDescription(desc);

            var entry = cfg.Bind(section, key, def, description);
            sync.AddConfigEntry(entry);
            return entry;
        }

        private static ConfigEntry<bool> BindSynced(ConfigFile cfg, ConfigSync sync, string section, string key, bool def, string desc)
        {
            var entry = cfg.Bind(section, key, def, new ConfigDescription(desc));
            sync.AddConfigEntry(entry);
            return entry;
        }

        private static ConfigEntry<string> BindSynced(ConfigFile cfg, ConfigSync sync, string section, string key, string def, string desc)
        {
            var entry = cfg.Bind(section, key, def, new ConfigDescription(desc));
            sync.AddConfigEntry(entry);
            return entry;
        }

        private static ConfigEntry<T> BindLocalRange<T>(ConfigFile cfg, string section, string key, T def, string desc, T min, T max) where T : System.IComparable
        {
            return cfg.Bind(section, key, def, new ConfigDescription(desc, new AcceptableValueRange<T>(min, max)));
        }

        private static ConfigEntry<T> BindLocal<T>(ConfigFile cfg, string section, string key, T def, string desc)
        {
            return cfg.Bind(section, key, def, new ConfigDescription(desc));
        }
    }
}
