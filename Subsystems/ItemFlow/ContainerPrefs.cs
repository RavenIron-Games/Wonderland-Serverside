using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using Wonderland.Core;
using Wonderland.Core.Data;

namespace Wonderland.Subsystems.ItemFlow
{
    /// <summary>How a chest decides what the vacuum may put in it.</summary>
    public enum ChestVacuumMode : byte
    {
        /// <summary>Today's rule and the default: only an item type the chest already holds at least one of.</summary>
        MatchOnly = 0,

        /// <summary>Only the listed item types, whether or not the chest holds any yet.</summary>
        Filter = 1,

        /// <summary>A sink: anything not on the admin's exclusion list that no matching chest in reach wants.</summary>
        CatchAll = 2,
    }

    /// <summary>
    /// One chest's vacuum settings, immutable once created. The only way in is <see cref="TryCreate"/>, which
    /// normalises (clamps the radius, trims, de-duplicates and sorts the filter) so what is stored is what the
    /// engine reads and what a client is told back.
    /// </summary>
    public sealed class ContainerPrefsData
    {
        public static readonly string[] NoFilter = new string[0];

        /// <summary>False = the vacuum never puts anything in this chest (every other engine still visits it).</summary>
        public readonly bool Vacuum;

        public readonly ChestVacuumMode Mode;

        /// <summary>Metres. 0 = the admin's VacuumRadius. Otherwise 2..100; the engine also caps it at the admin's radius.</summary>
        public readonly float Radius;

        /// <summary>Shared-name tokens ("$item_wood"), sorted, distinct, at most <see cref="ContainerPrefs.MaxFilter"/>. Kept while the
        /// mode is not Filter so a player can flip modes without retyping the list; only read in Filter mode.</summary>
        public readonly string[] Filter;

        private ContainerPrefsData(bool vacuum, ChestVacuumMode mode, float radius, string[] filter)
        {
            Vacuum = vacuum;
            Mode = mode;
            Radius = radius;
            Filter = filter;
        }

        public static readonly ContainerPrefsData Default = new ContainerPrefsData(true, ChestVacuumMode.MatchOnly, 0f, NoFilter);

        /// <summary>Everything at its default: the chest behaves exactly as one nobody ever configured.</summary>
        public bool IsDefault => Vacuum && Mode == ChestVacuumMode.MatchOnly && Radius <= 0f && Filter.Length == 0;

        /// <summary>False when the request is malformed (too many or malformed filter tokens, a NaN radius); the caller answers BadRequest.</summary>
        public static bool TryCreate(bool vacuum, byte mode, float radius, IEnumerable<string>? filter, out ContainerPrefsData data)
        {
            data = Default;
            if (float.IsNaN(radius) || float.IsInfinity(radius))
            {
                return false;
            }
            ChestVacuumMode m = mode == (byte)ChestVacuumMode.Filter ? ChestVacuumMode.Filter : mode == (byte)ChestVacuumMode.CatchAll ? ChestVacuumMode.CatchAll : ChestVacuumMode.MatchOnly;
            float r = radius <= 0f ? 0f : Mathf.Clamp((float)Math.Round(radius, 1), 2f, 100f);

            string[] tokens = NoFilter;
            if (filter != null)
            {
                var set = new SortedSet<string>(StringComparer.Ordinal);
                foreach (string raw in filter)
                {
                    string t = raw == null ? "" : raw.Trim();
                    if (t.Length == 0)
                    {
                        continue;
                    }
                    if (!ContainerPrefs.IsValidToken(t))
                    {
                        return false;
                    }
                    set.Add(t);
                    if (set.Count > ContainerPrefs.MaxFilter)
                    {
                        return false;
                    }
                }
                if (set.Count > 0)
                {
                    tokens = new string[set.Count];
                    set.CopyTo(tokens);
                }
            }
            data = new ContainerPrefsData(vacuum, m, r, tokens);
            return true;
        }

        public bool FilterContains(string sharedName)
        {
            for (int i = 0; i < Filter.Length; i++)
            {
                if (string.Equals(Filter[i], sharedName, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// Per-chest vacuum settings chosen by Alice players (Subsystems/Companion): switch a chest's vacuum off, let it
    /// take only a listed set of item types, make it a sink for whatever nothing else wants, or shrink its reach.
    ///
    /// GROUND RULE: this is Alice-only state and it defaults to today's behaviour. A chest nobody configured has no
    /// entry and behaves exactly as before; while the Alice link (or AliceLinkContainerPrefs) is off,
    /// <see cref="Enabled"/> is false and <see cref="TryGet"/> answers "no entry" for every chest, so the server is
    /// byte-for-byte today's server even if settings were stored earlier. The file is kept, so switching the link
    /// back on restores them.
    ///
    /// Nothing here moves an item; it only changes which chests the vacuum puts ground stacks into. State lives in a
    /// mod-side file rather than on the chest's own ZDO: a chest an owning client has open rewrites that ZDO, and a
    /// server write there can lose (ITEMDROP-OWNERSHIP-AND-PICKUP-SYNC-FACTS section 6), while a file only the
    /// server writes cannot. The file keys a chest by its prefab and exact position (ZdoPersistKey), never by its
    /// ZDOID: a ZDOID is renumbered every time the world is read off disk (ZDO.Load), so a file keyed by it would
    /// hand one chest's settings to another after the next restart. The table in memory is keyed by ZDOID, valid
    /// for the session; the file is read back once the world is up and every line is matched to its chest by
    /// position. Entries whose chest no longer exists are pruned on every save, and nothing is written while lines
    /// are still unmatched.
    ///
    /// File (Wonderland.ContainerPrefs.&lt;world&gt;.dat), line oriented and forward compatible (unknown lines are
    /// skipped, so a downgrade loses nothing but the settings it cannot read):
    ///   C @prefab;x;y;z V=0|1 M=0|1|2 R=metres      one chest (omitted fields = defaults)
    ///   T @prefab;x;y;z token                       one filter token of that chest (rest of the line, spaces allowed)
    /// </summary>
    public static class ContainerPrefs
    {
        public const int MaxFilter = 16;
        public const int MaxTokenLength = 64;
        private const int MaxEntries = 20000;
        private const float SaveInterval = 15f;

        private static readonly Dictionary<ZDOID, ContainerPrefsData> _prefs = new Dictionary<ZDOID, ContainerPrefsData>();

        // The file key of each stored chest (ZdoPersistKey), worked out while the ZDO is at hand, so a save never needs the ZDO table.
        private static readonly Dictionary<ZDOID, string> _keys = new Dictionary<ZDOID, string>();

        // Lines read from the file that are not yet matched to a chest: the world's ZDOs are looked up by position once it is ready.
        private struct PendingChest
        {
            public int Prefab;
            public Vector3 Position;
            public ContainerPrefsData Data;
        }

        private static readonly List<PendingChest> _pending = new List<PendingChest>();
        private const int ResolvePerFrame = 64;
        private static int _resolveIndex;
        private static int _unmatched;
        private static int _legacyLines;
        private static bool _dirty;
        private static float _saveTimer;
        private static int _sinks;

        /// <summary>Set every frame by the Companion subsystem: the Alice link is active and AliceLinkContainerPrefs is on.</summary>
        public static bool Enabled { get; set; }

        /// <summary>Raised after a chest's settings change (null = back to defaults); the Companion subsystem pushes it to nearby Alice players.</summary>
        public static event Action<ZDOID, ContainerPrefsData?>? Changed;

        /// <summary>Chests with stored settings (whether or not they are currently in force).</summary>
        public static int Count => _prefs.Count;

        /// <summary>Stored chests that are sinks.</summary>
        public static int SinkCount => _sinks;

        /// <summary>At least one sink is in force, so the vacuum must keep sinks behind matching chests.</summary>
        public static bool HasSinks => Enabled && _sinks > 0;

        public static bool IsValidToken(string token)
        {
            if (token.Length == 0 || token.Length > MaxTokenLength)
            {
                return false;
            }
            for (int i = 0; i < token.Length; i++)
            {
                if (token[i] < ' ' || token[i] == '\u007f')
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>What the engines must obey: the stored settings while <see cref="Enabled"/>, else null. Null also means
        /// "no entry", so the engines' fast path is one comparison.</summary>
        public static ContainerPrefsData? TryGet(ZDOID chest)
        {
            if (!Enabled || _prefs.Count == 0)
            {
                return null;
            }
            return _prefs.TryGetValue(chest, out ContainerPrefsData? d) ? d : null;
        }

        /// <summary>What is stored, in force or not (the Query op shows this, so an admin switching the link off and on again
        /// loses nothing a player can see).</summary>
        public static ContainerPrefsData Stored(ZDOID chest)
        {
            return _prefs.TryGetValue(chest, out ContainerPrefsData? d) ? d : ContainerPrefsData.Default;
        }

        public static bool IsSink(ZDOID chest)
        {
            return TryGet(chest)?.Mode == ChestVacuumMode.CatchAll;
        }

        /// <summary>The vacuum's decision for one ground item type and one chest.</summary>
        public static bool Accepts(ContainerPrefsData? prefs, string sharedName, bool chestHoldsIt)
        {
            if (prefs == null)
            {
                return chestHoldsIt; // today's match-required rule
            }
            if (!prefs.Vacuum)
            {
                return false;
            }
            switch (prefs.Mode)
            {
                case ChestVacuumMode.Filter:
                    return prefs.FilterContains(sharedName);
                case ChestVacuumMode.CatchAll:
                    return true;
                default:
                    return chestHoldsIt;
            }
        }

        /// <summary>An empty chest may still receive: a filter with entries, or a sink. (Match-required needs one item inside.)</summary>
        public static bool CanReceiveWhenEmpty(ZDOID chest)
        {
            ContainerPrefsData? p = TryGet(chest);
            return p != null && p.Vacuum && ((p.Mode == ChestVacuumMode.Filter && p.Filter.Length > 0) || p.Mode == ChestVacuumMode.CatchAll);
        }

        public static float EffectiveRadius(ContainerPrefsData? prefs, float adminRadius)
        {
            if (prefs == null || prefs.Radius <= 0f)
            {
                return adminRadius;
            }
            return Mathf.Min(prefs.Radius, adminRadius);
        }

        /// <summary>Stores (or, for all-default settings, forgets) one chest's settings. Returns true when anything changed.</summary>
        public static bool Set(ZDOID chest, ContainerPrefsData data)
        {
            ContainerPrefsData before = Stored(chest);
            if (Same(before, data))
            {
                return false;
            }
            if (data.IsDefault)
            {
                if (_prefs.Remove(chest) && before.Mode == ChestVacuumMode.CatchAll)
                {
                    _sinks--;
                }
                _keys.Remove(chest);
            }
            else
            {
                if (_prefs.Count >= MaxEntries && !_prefs.ContainsKey(chest))
                {
                    WonderlandDebug.LogWarning($"[ContainerPrefs] {MaxEntries} chests already carry settings - not storing another.");
                    return false;
                }
                _prefs[chest] = data;
                if (!_keys.ContainsKey(chest))
                {
                    ZDO? zdo = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(chest) : null;
                    if (zdo != null && zdo.IsValid())
                    {
                        _keys[chest] = ZdoPersistKey.Make(zdo);
                    }
                }
                if (before.Mode == ChestVacuumMode.CatchAll && data.Mode != ChestVacuumMode.CatchAll)
                {
                    _sinks--;
                }
                else if (before.Mode != ChestVacuumMode.CatchAll && data.Mode == ChestVacuumMode.CatchAll)
                {
                    _sinks++;
                }
            }
            _dirty = true;
            try
            {
                Changed?.Invoke(chest, data.IsDefault ? null : data);
            }
            catch (Exception ex)
            {
                WonderlandDebug.LogWarning($"[ContainerPrefs] a Changed subscriber threw: {ex.Message}");
            }
            return true;
        }

        public static bool Same(ContainerPrefsData a, ContainerPrefsData b)
        {
            if (a.Vacuum != b.Vacuum || a.Mode != b.Mode || Math.Abs(a.Radius - b.Radius) > 0.001f || a.Filter.Length != b.Filter.Length)
            {
                return false;
            }
            for (int i = 0; i < a.Filter.Length; i++)
            {
                if (!string.Equals(a.Filter[i], b.Filter[i], StringComparison.Ordinal))
                {
                    return false;
                }
            }
            return true;
        }

        // ------------------------------------------------------------------------------------------------ lifecycle

        public static void Initialize()
        {
            Load();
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

        private static string FilePath()
        {
            string world = ZNet.instance != null ? ZNet.instance.GetWorldName() : "default";
            return Path.Combine(BepInEx.Paths.ConfigPath, $"Wonderland.ContainerPrefs.{world}.dat");
        }

        /// <summary>Matches the lines read from the file to their chests, a few per frame, as soon as the world's ZDOs can be queried.</summary>
        private static void ResolvePending()
        {
            if (!ZdoPersistKey.WorldReady)
            {
                return;
            }
            int end = Math.Min(_pending.Count, _resolveIndex + ResolvePerFrame);
            for (; _resolveIndex < end; _resolveIndex++)
            {
                PendingChest p = _pending[_resolveIndex];
                ZDO? chest = ZdoPersistKey.Find(p.Prefab, p.Position);
                if (chest == null)
                {
                    _unmatched++;
                    continue;
                }
                if (_prefs.ContainsKey(chest.m_uid))
                {
                    continue; // already set again this session, before the file was matched: the newer word stands
                }
                _prefs[chest.m_uid] = p.Data;
                _keys[chest.m_uid] = ZdoPersistKey.Make(chest);
                if (p.Data.Mode == ChestVacuumMode.CatchAll)
                {
                    _sinks++;
                }
            }
            if (_resolveIndex < _pending.Count)
            {
                return;
            }
            WonderlandDebug.LogAlways($"[ContainerPrefs] loaded {_prefs.Count} chest setting(s) ({_sinks} sink(s)) from {FilePath()}"
                + (_unmatched > 0 ? $"; {_unmatched} line(s) matched no chest there (destroyed since) and are dropped." : "."));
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
                if (ZDOMan.instance != null)
                {
                    var gone = new List<ZDOID>();
                    foreach (ZDOID id in _prefs.Keys)
                    {
                        if (ZDOMan.instance.GetZDO(id) == null)
                        {
                            gone.Add(id);
                        }
                    }
                    foreach (ZDOID id in gone)
                    {
                        if (_prefs.TryGetValue(id, out ContainerPrefsData? d) && d.Mode == ChestVacuumMode.CatchAll)
                        {
                            _sinks--;
                        }
                        _prefs.Remove(id);
                        _keys.Remove(id);
                    }
                }

                var sb = new StringBuilder();
                int unkeyed = 0;
                foreach (KeyValuePair<ZDOID, ContainerPrefsData> entry in _prefs)
                {
                    if (!_keys.TryGetValue(entry.Key, out string? key))
                    {
                        unkeyed++; // the chest could not be found when its settings were stored: nothing stable to write
                        continue;
                    }
                    string id = "@" + key;
                    ContainerPrefsData d = entry.Value;
                    sb.Append("C ").Append(id)
                      .Append(" V=").Append(d.Vacuum ? '1' : '0')
                      .Append(" M=").Append((int)d.Mode)
                      .Append(" R=").Append(d.Radius.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture))
                      .Append('\n');
                    foreach (string token in d.Filter)
                    {
                        sb.Append("T ").Append(id).Append(' ').Append(token).Append('\n');
                    }
                }

                string path = FilePath();
                string temp = path + ".tmp";
                File.WriteAllText(temp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    File.Replace(temp, path, null); // atomic: no instant with neither file
                }
                else
                {
                    File.Move(temp, path);
                }
                _dirty = false;
                WonderlandDebug.LogInfo($"[ContainerPrefs] saved {_prefs.Count - unkeyed} chest setting(s) ({_sinks} sink(s)) to {path}.");
            }
            catch (Exception ex)
            {
                WonderlandDebug.LogWarning($"[ContainerPrefs] save failed: {ex.Message}");
            }
        }

        private static void Load()
        {
            _prefs.Clear();
            _keys.Clear();
            _pending.Clear();
            _resolveIndex = 0;
            _unmatched = 0;
            _legacyLines = 0;
            _sinks = 0;
            _dirty = false;
            try
            {
                string path = FilePath();
                if (!File.Exists(path) && File.Exists(path + ".tmp"))
                {
                    path += ".tmp"; // a crash between Replace's two steps leaves only the temp file
                }
                if (!File.Exists(path))
                {
                    return;
                }

                var vacuum = new Dictionary<string, bool>();
                var mode = new Dictionary<string, byte>();
                var radius = new Dictionary<string, float>();
                var filters = new Dictionary<string, List<string>>();
                var order = new List<string>();
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    if (raw.Length < 3 || raw[1] != ' ' || (raw[0] != 'C' && raw[0] != 'T'))
                    {
                        continue;
                    }
                    string rest = raw.Substring(2);
                    int space = rest.IndexOf(' ');
                    string idText = space < 0 ? rest : rest.Substring(0, space);
                    string tail = space < 0 ? "" : rest.Substring(space + 1);
                    if (idText.Length < 2 || idText[0] != '@' || !ZdoPersistKey.TryParse(idText.Substring(1), out _, out _))
                    {
                        _legacyLines++; // an old "user:id" key (or a damaged line): it names nothing any more
                        continue;
                    }
                    string id = idText;
                    if (!order.Contains(id))
                    {
                        order.Add(id);
                    }
                    if (raw[0] == 'T')
                    {
                        if (tail.Length > 0)
                        {
                            if (!filters.TryGetValue(id, out List<string>? list))
                            {
                                filters[id] = list = new List<string>();
                            }
                            list.Add(tail);
                        }
                        continue;
                    }
                    foreach (string field in tail.Split(' '))
                    {
                        if (field.Length < 3 || field[1] != '=')
                        {
                            continue;
                        }
                        string value = field.Substring(2);
                        switch (field[0])
                        {
                            case 'V':
                                vacuum[id] = value != "0";
                                break;
                            case 'M':
                                if (byte.TryParse(value, out byte m))
                                {
                                    mode[id] = m;
                                }
                                break;
                            case 'R':
                                if (float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float r))
                                {
                                    radius[id] = r;
                                }
                                break;
                        }
                    }
                }

                foreach (string id in order)
                {
                    vacuum.TryGetValue(id, out bool v);
                    if (!vacuum.ContainsKey(id))
                    {
                        v = true;
                    }
                    mode.TryGetValue(id, out byte m);
                    radius.TryGetValue(id, out float r);
                    filters.TryGetValue(id, out List<string>? f);
                    if (ContainerPrefsData.TryCreate(v, m, r, f, out ContainerPrefsData data) && !data.IsDefault && _pending.Count < MaxEntries
                        && ZdoPersistKey.TryParse(id.Substring(1), out int prefab, out Vector3 position))
                    {
                        _pending.Add(new PendingChest { Prefab = prefab, Position = position, Data = data });
                    }
                }
                if (_legacyLines > 0)
                {
                    WonderlandDebug.LogAlways($"[ContainerPrefs] {_legacyLines} line(s) in {path} are in the old \"user:id\" form and are ignored: a ZDOID is renumbered every time the world is loaded, so those lines no longer name their chests.");
                    if (_pending.Count == 0)
                    {
                        _dirty = true; // nothing usable in the file: the next save replaces it
                    }
                }
            }
            catch (Exception ex)
            {
                WonderlandDebug.LogWarning($"[ContainerPrefs] load failed: {ex.Message}");
            }
        }
    }
}
