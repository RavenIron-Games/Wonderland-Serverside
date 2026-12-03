using System;
using System.Collections.Generic;
using System.IO;
using AliceLink;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Core.Data;

namespace Wonderland.Subsystems.ItemFlow
{
    /// <summary>
    /// Per-station switches for the production supply. Two ways in, one state:
    ///
    /// - A player standing next to a station with a vanilla emote (see EmoteSignals for why emotes and not
    ///   chat). OFF stops the supply to that station altogether; ON puts it back exactly as if nobody had ever
    ///   touched it (fuel and ore both fed). This is the control every player has, with or without Alice.
    /// - Alice, the optional client companion (Subsystems/Companion), which can also switch FUEL and ORE
    ///   separately - a smelter that should burn coal from the chest but be fed its ore by hand - and every
    ///   station around the player at once. It goes through TrySet below; there is no second copy of the state.
    ///
    /// "Off" means Wonderland stops loading fuel and/or material into that kiln, smelter or fire; whatever is
    /// already inside burns out as vanilla would, and players can still feed it by hand. Nothing is moved, so
    /// there is nothing to lose. A station nobody has switched is StationFlags.All and has no entry here at all:
    /// the default IS the behaviour of every earlier version, so Alice-only state starts out as a no-op.
    ///
    /// State lives in a mod-side file rather than on the station's own ZDO: the owning client rewrites that ZDO
    /// every second while the station runs, so a server write there races the owner, while a file only the
    /// server writes cannot lose. The file keys a station by its prefab and exact position (ZdoPersistKey),
    /// never by its ZDOID: a ZDOID is renumbered every time the world is read off disk (ZDO.Load), so a file
    /// keyed by it quietly switches off whatever object carries the old number after the next restart, and
    /// forgets the stations the players actually switched - which is what builds before 1.12.0 did. The table
    /// in memory is keyed by ZDOID, valid for the session; the file is read back once the world is up and
    /// every line is matched to its station by position. Entries whose station no longer exists are pruned
    /// on every save, and nothing is written while lines are still unmatched.
    ///
    /// File format (Wonderland.SupplyOff.&lt;world&gt;.dat), one station per line: "@prefab;x;y;z" = switched off
    /// entirely, "F @prefab;x;y;z" = fuel supply off, "O @prefab;x;y;z" = ore supply off. A station can carry
    /// any combination. Lines in the older "user:id" form (with or without the F/O letter) cannot be matched
    /// to anything any more and are skipped with one log line; a build that predates this format finds none of
    /// the new lines parseable and feeds every station as it always did.
    /// </summary>
    public static class SupplySwitch
    {
        private const float SaveInterval = 15f;

        // Only stations whose flags differ from StationFlags.All. A key with value All never exists.
        private static readonly Dictionary<ZDOID, StationFlags> _flags = new Dictionary<ZDOID, StationFlags>();

        // The file key of each switched station (ZdoPersistKey): worked out while the ZDO is at hand, so a save never needs the ZDO table.
        private static readonly Dictionary<ZDOID, string> _keys = new Dictionary<ZDOID, string>();

        // Lines read from the file that are not yet matched to a station: the world's ZDOs are looked up by position once it is ready.
        private struct PendingStation
        {
            public StationFlags Clear;
            public int Prefab;
            public Vector3 Position;
        }

        private static readonly List<PendingStation> _pending = new List<PendingStation>();
        private const int ResolvePerFrame = 64;
        private static int _resolveIndex;
        private static int _unmatched;
        private static int _legacyLines;
        private static bool _dirty;
        private static float _saveTimer;

        /// <summary>Raised after any station's flags change, from an emote or from Alice. The Companion
        /// subsystem pushes the new state to the Alice players standing near it.</summary>
        public static event Action<ZDOID, StationFlags>? Changed;

        /// <summary>Stations switched off entirely (what the BarrkBOT export has always called switched off).</summary>
        public static int Count
        {
            get
            {
                int n = 0;
                foreach (StationFlags flags in _flags.Values)
                {
                    if ((flags & StationFlags.Enabled) == 0)
                    {
                        n++;
                    }
                }
                return n;
            }
        }

        /// <summary>Stations that are on but have fuel or ore supply switched off (Alice only).</summary>
        public static int PartialCount => _flags.Count - Count;

        public static StationFlags GetFlags(ZDOID station)
        {
            return _flags.Count > 0 && _flags.TryGetValue(station, out StationFlags flags) ? flags : StationFlags.All;
        }

        /// <summary>The station is switched off entirely - the emote OFF, or Alice's Enabled bit cleared.</summary>
        public static bool IsOff(ZDOID station)
        {
            return _flags.Count > 0 && _flags.TryGetValue(station, out StationFlags flags) && (flags & StationFlags.Enabled) == 0;
        }

        /// <summary>Fuel may be loaded: the station is on and its fuel supply is on.</summary>
        public static bool FuelAllowed(ZDOID station)
        {
            return (GetFlags(station) & (StationFlags.Enabled | StationFlags.FuelOn)) == (StationFlags.Enabled | StationFlags.FuelOn);
        }

        /// <summary>Ore / process material may be loaded: the station is on and its ore supply is on.</summary>
        public static bool OreAllowed(ZDOID station)
        {
            return (GetFlags(station) & (StationFlags.Enabled | StationFlags.OreOn)) == (StationFlags.Enabled | StationFlags.OreOn);
        }

        /// <summary>
        /// Applies a switch request: for every bit set in <paramref name="mask"/> the station takes the matching
        /// bit of <paramref name="values"/>, or has that bit flipped when <paramref name="toggle"/> is set.
        /// Bits outside the mask are untouched. Returns true when the flags actually changed.
        /// </summary>
        public static bool TrySet(ZDOID station, StationFlags mask, StationFlags values, bool toggle, out StationFlags result)
        {
            mask &= StationFlags.All;
            StationFlags before = GetFlags(station);
            StationFlags after = toggle ? before ^ mask : (before & ~mask) | (values & mask);
            result = after;
            return Store(station, after);
        }

        private static bool Store(ZDOID station, StationFlags after)
        {
            StationFlags before = GetFlags(station);
            if (after == before)
            {
                return false;
            }
            if (after == StationFlags.All)
            {
                _flags.Remove(station);
                _keys.Remove(station);
            }
            else
            {
                _flags[station] = after;
                if (!_keys.ContainsKey(station))
                {
                    ZDO? zdo = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(station) : null;
                    if (zdo != null && zdo.IsValid())
                    {
                        _keys[station] = ZdoPersistKey.Make(zdo);
                    }
                }
            }
            _dirty = true;
            try
            {
                Changed?.Invoke(station, after);
            }
            catch (Exception ex)
            {
                WonderlandDebug.LogWarning($"[SupplySwitch] a Changed subscriber threw: {ex.Message}");
            }
            return true;
        }

        public static string Describe(StationFlags flags)
        {
            if ((flags & StationFlags.Enabled) == 0)
            {
                return "auto-supply OFF";
            }
            if (flags == StationFlags.All)
            {
                return "auto-supply ON";
            }
            return "auto-supply ON (fuel " + ((flags & StationFlags.FuelOn) != 0 ? "on" : "OFF") + ", ore " + ((flags & StationFlags.OreOn) != 0 ? "on" : "OFF") + ")";
        }

        public static void Initialize()
        {
            Load();
            EmoteSignals.Register(OnEmote);
        }

        public static void OnUpdate(float dt)
        {
            if (_pending.Count > 0)
            {
                ResolvePending();
            }
            if (!_dirty)
            {
                return;
            }
            _saveTimer += dt;
            if (_saveTimer >= SaveInterval)
            {
                Save();
            }
        }

        public static void Shutdown()
        {
            if (_dirty)
            {
                Save();
            }
        }

        private static void OnEmote(ConnectedCharacter who, string emote)
        {
            bool turnOff = EmoteSignals.Is(emote, WonderlandConfig.SupplyOffEmote?.Value, "nonono");
            bool turnOn = !turnOff && EmoteSignals.Is(emote, WonderlandConfig.SupplyOnEmote?.Value, "thumbsup");
            if (!turnOff && !turnOn)
            {
                return;
            }

            float range = Mathf.Clamp(WonderlandConfig.ControlRange?.Value ?? 5f, 1f, 20f);
            if (!ProductionSupplyEngine.TryFindNearestStation(who.Position, range, out ZDO station, out string name))
            {
                PlayerNotify.Toast(who, $"Wonderland: no kiln, smelter or fire within {range:0}m");
                return;
            }

            // OFF stops everything and remembers any finer fuel/ore choice an Alice player made; ON is the reset -
            // a player without Alice cannot see those finer switches, so "ON" has to mean fed, full stop.
            Store(station.m_uid, turnOff ? GetFlags(station.m_uid) & ~StationFlags.Enabled : StationFlags.All);
            PlayerNotify.Toast(who, turnOff ? $"{name}: auto-supply OFF" : $"{name}: auto-supply ON");
            WonderlandDebug.LogAlways($"[SupplySwitch] {who.Name} switched {name} {station.m_uid} auto-supply {(turnOff ? "OFF" : "ON")} at {station.GetPosition():F0} ({Count} station(s) off).");
        }

        private static string FilePath()
        {
            string world = ZNet.instance != null ? ZNet.instance.GetWorldName() : "default";
            return Path.Combine(BepInEx.Paths.ConfigPath, $"Wonderland.SupplyOff.{world}.dat");
        }

        /// <summary>Matches the lines read from the file to their stations, a few per frame, as soon as the world's ZDOs can be queried.</summary>
        private static void ResolvePending()
        {
            if (!ZdoPersistKey.WorldReady)
            {
                return;
            }
            int end = Math.Min(_pending.Count, _resolveIndex + ResolvePerFrame);
            for (; _resolveIndex < end; _resolveIndex++)
            {
                PendingStation p = _pending[_resolveIndex];
                ZDO? station = ZdoPersistKey.Find(p.Prefab, p.Position);
                if (station == null)
                {
                    _unmatched++;
                    continue;
                }
                _flags[station.m_uid] = GetFlags(station.m_uid) & ~p.Clear;
                _keys[station.m_uid] = ZdoPersistKey.Make(station);
            }
            if (_resolveIndex < _pending.Count)
            {
                return;
            }
            WonderlandDebug.LogAlways($"[SupplySwitch] loaded {_flags.Count} switched station(s) ({Count} off entirely) from {FilePath()}"
                + (_unmatched > 0 ? $"; {_unmatched} line(s) matched no station there (destroyed since) and are dropped." : "."));
            if (_unmatched > 0 || _legacyLines > 0)
            {
                _dirty = true; // rewrite the file without the lines that no longer mean anything
            }
            _pending.Clear();
            _resolveIndex = 0;
            _unmatched = 0;
            _legacyLines = 0;
        }

        public static void Save()
        {
            _saveTimer = 0f;
            if (_pending.Count > 0)
            {
                return; // lines not matched yet: writing now would drop them
            }
            try
            {
                var gone = new List<ZDOID>();
                foreach (ZDOID id in _flags.Keys)
                {
                    if (ZDOMan.instance != null && ZDOMan.instance.GetZDO(id) == null)
                    {
                        gone.Add(id);
                    }
                }
                foreach (ZDOID id in gone)
                {
                    _flags.Remove(id);
                    _keys.Remove(id);
                }

                string path = FilePath();
                string temp = path + ".tmp";
                var lines = new List<string>(_flags.Count);
                int unkeyed = 0;
                foreach (KeyValuePair<ZDOID, StationFlags> entry in _flags)
                {
                    if (!_keys.TryGetValue(entry.Key, out string? key))
                    {
                        unkeyed++; // the station could not be found when it was switched: nothing stable to write
                        continue;
                    }
                    string id = "@" + key;
                    if ((entry.Value & StationFlags.Enabled) == 0)
                    {
                        lines.Add(id);
                    }
                    if ((entry.Value & StationFlags.FuelOn) == 0)
                    {
                        lines.Add("F " + id);
                    }
                    if ((entry.Value & StationFlags.OreOn) == 0)
                    {
                        lines.Add("O " + id);
                    }
                }
                File.WriteAllLines(temp, lines);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
                File.Move(temp, path);
                _dirty = false;
                WonderlandDebug.LogInfo($"[SupplySwitch] saved {_flags.Count - unkeyed} switched station(s) ({Count} off entirely) to {path}.");
            }
            catch (Exception ex)
            {
                WonderlandDebug.LogWarning($"[SupplySwitch] save failed: {ex.Message}");
            }
        }

        private static void Load()
        {
            _flags.Clear();
            _keys.Clear();
            _pending.Clear();
            _resolveIndex = 0;
            _unmatched = 0;
            _legacyLines = 0;
            _dirty = false;
            try
            {
                string path = FilePath();
                if (!File.Exists(path))
                {
                    return;
                }
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim();
                    if (line.Length == 0)
                    {
                        continue;
                    }
                    StationFlags clear = StationFlags.Enabled;
                    if (line.StartsWith("F ", StringComparison.Ordinal))
                    {
                        clear = StationFlags.FuelOn;
                        line = line.Substring(2).Trim();
                    }
                    else if (line.StartsWith("O ", StringComparison.Ordinal))
                    {
                        clear = StationFlags.OreOn;
                        line = line.Substring(2).Trim();
                    }
                    if (line.Length > 1 && line[0] == '@' && ZdoPersistKey.TryParse(line.Substring(1), out int prefab, out Vector3 position))
                    {
                        _pending.Add(new PendingStation { Clear = clear, Prefab = prefab, Position = position });
                    }
                    else
                    {
                        _legacyLines++;
                    }
                }
                if (_legacyLines > 0)
                {
                    WonderlandDebug.LogAlways($"[SupplySwitch] {_legacyLines} line(s) in {path} are in the old \"user:id\" form and are ignored: a ZDOID is renumbered every time the world is loaded, "
                        + "so those lines no longer name the stations they were written for. Stations switched before this build must be switched again (the emote, or Alice).");
                    if (_pending.Count == 0)
                    {
                        _dirty = true; // nothing usable in the file: the next save replaces it
                    }
                }
            }
            catch (Exception ex)
            {
                WonderlandDebug.LogWarning($"[SupplySwitch] load failed: {ex.Message}");
            }
        }
    }
}
