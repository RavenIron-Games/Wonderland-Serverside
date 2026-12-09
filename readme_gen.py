"""Generated blocks for README.src.md (called by libs-Tools/readme-forge/forge_readme.py, README schema v4).

Every number the store page states that lives in Wonderland's code is read from the code here, so a changed default can never
leave a stale page: setting defaults from Core/WonderlandConfig.cs, the rest from the constants named below.
Copied in shape from RebootyMcRealmface's readme_gen.py (2026-12-09).
"""
import os
import re

HERE = os.path.dirname(os.path.abspath(__file__))

RUNE_SEALS = {
    "ᚹ": "the name: the server does the work, and the players are glad of it",
    "ᛞ": "what is new",
    "ᚾ": "what you need to know first",
    "ᛏ": "the progression ledger",
    "ᚱ": "items finding their way home",
    "ᚲ": "deeper chests and fed fires",
    "ᛒ": "a kinder world",
    "ᛊ": "rates and blessings",
    "ᚨ": "players steering it by emote",
    "ᛉ": "security and fair play",
    "ᛇ": "Discord, the heartbeat and BarrkBOT",
    "ᛜ": "Alice, the optional companion",
    "ᚠ": "the toolbox",
    "ᚷ": "multiplayer",
    "ᛗ": "compatibility",
    "ᛚ": "the settings",
    "ᛟ": "the credits",
}


def _read(rel):
    return open(os.path.join(HERE, rel), encoding="utf-8-sig").read()


def _default(key):
    """The default a setting is bound with in Core/WonderlandConfig.cs ("Key", default, ...)."""
    m = re.search(r'"' + re.escape(key) + r'",\s*([^,]+),', _read(os.path.join("Core", "WonderlandConfig.cs")))
    if not m:
        raise SystemExit(f"readme_gen: {key} is not bound in Core/WonderlandConfig.cs")
    return float(m.group(1).strip().rstrip("f"))


def _const(rel, pattern):
    m = re.search(pattern, _read(rel))
    if not m:
        raise SystemExit(f"readme_gen: {pattern!r} not found in {rel}")
    return float(m.group(1))


def _n(f):
    return f"{int(f):,}" if f == int(f) else f"{f:g}"


# Vanilla's own numbers the page multiplies (game data, not Wonderland's code): base carry weight and Megingjord's bonus.
VANILLA_CARRY, MEGINGJORD = 300, 150


def carry_x(forge=None):
    return "×" + _n(_default("CarryWeightMultiplier"))


def carry_line(forge=None):
    m = _default("CarryWeightMultiplier")
    return f"{_n(VANILLA_CARRY * m)} base, {_n((VANILLA_CARRY + MEGINGJORD) * m)} with Megingjord"


def stamina_x(forge=None):
    return "×" + _n(_default("StaminaRegenRateMultiplier"))


def rates_defaults(forge=None):
    return f"{_default('CarryWeightMultiplier'):.1f} · {_default('StaminaRegenRateMultiplier'):.1f}"


def rows_x(forge=None):
    return "×" + _n(_default("ContainerRowMultiplier"))


def rows_line(forge=None):
    m = _default("ContainerRowMultiplier")
    cap = _const(os.path.join("Subsystems", "Storage", "ContainerRows.cs"), r"MaxTotalRows\s*=\s*(\d+)")
    verb = "doubled" if m == 2 else f"multiplied by {_n(m)}"
    return f"{verb} by default — a wood chest from 2 rows to {_n(2 * m)}, a reinforced chest from 4 to {_n(4 * m)}, up to {_n(cap)}"


def poll_seconds(forge=None):
    return _n(_const("Plugin.cs", r"ConfigPollInterval\s*=\s*([\d.]+)f"))


def heartbeat_minutes(forge=None):
    return _n(_default("HeartbeatIntervalMinutes"))


def control_range(forge=None):
    return _n(_default("ControlRange"))


def claim_radius(forge=None):
    return _n(_const(os.path.join("Subsystems", "Storage", "ItemCache.cs"), r"ClaimAt\(Vector3 pos, float radius = ([\d.]+)f\)"))


def sweep_ms(forge=None):
    return _n(_default("SweepBudgetMs"))


def player_cap(forge=None):
    return _n(_default("MaxPlayerCount"))
