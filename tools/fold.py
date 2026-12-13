#!/usr/bin/env python3
"""Stamp the version through HexiumDist and pack the release zip.

Every zip entry name is written explicitly with forward slashes. This is not
decoration. Compress-Archive - and ZipFile.CreateFromDirectory on some runtimes -
writes backslash-separated entry names, which mod loaders treat as one flat filename:
plugins/Wonderland.dll arrives as a file literally called "plugins\\Wonderland.dll" sitting in
the archive root, and BepInEx never sees a plugins folder at all. The mod then looks
installed and does nothing.

Every entry is stamped with the BUILD TIME, taken once when the fold starts (owner,
2026-12-13: "The build time"). Until 1.13.0 every entry carried 1980-01-01: an update
extracted with its times kept (Explorer, Expand-Archive, unzip, a host's panel) then had
the same write time as the old DLL, and BepInEx's plugin cache, keyed on the DLL's path
and write time, loaded the new code under the old version's metadata. "Is what I deployed
what I built?" is answered by the zip's sha256, printed with its stamp: the zip that was
tested is the zip that ships, and it is never folded again after its test.
"""

import argparse
import datetime
import hashlib
import json
import pathlib
import shutil
import sys
import struct
import zipfile

# The build time, taken ONCE per fold and given to every entry (the zip format keeps local time to 2 s, so the seconds are made even).
_now = datetime.datetime.now().replace(microsecond=0)
BUILD_TIME = (_now.year, _now.month, _now.day, _now.hour, _now.minute, _now.second - _now.second % 2)
STAMP_TEXT = "%04d-%02d-%02d %02d:%02d:%02d" % BUILD_TIME

PACKAGE_FILES = ["manifest.json", "README.md", "CHANGELOG.md", "LICENSE.md", "icon.png"]


def stamp_manifest(manifest_path: pathlib.Path, version: str) -> None:
    """Write version_number into the manifest, leaving every other key untouched."""
    data = json.loads(manifest_path.read_text(encoding="utf-8"))
    if data.get("version_number") == version:
        return
    data["version_number"] = version
    manifest_path.write_text(
        json.dumps(data, indent=4, ensure_ascii=False) + "\n", encoding="utf-8"
    )
    print(f"fold: manifest version_number -> {version}")


def pdb_documents(path):
    """The source paths a portable PDB records. pdb_match.py searches for "/home/" as one string, but these are stored
    split into parts, so a full source path gets past it: they are read out here."""
    data = pathlib.Path(path).read_bytes()
    pos = 16 + struct.unpack_from("<I", data, 12)[0]
    count = struct.unpack_from("<H", data, pos + 2)[0]
    pos += 4
    streams = {}
    for _ in range(count):
        off, size = struct.unpack_from("<II", data, pos)
        pos += 8
        end = data.index(b"\0", pos)
        streams[data[pos:end].decode("ascii")] = data[off:off + size]
        pos = (end + 4) & ~3

    blob, table = streams["#Blob"], streams["#~"]

    def compressed(i):
        x = blob[i]
        if x & 0x80 == 0:
            return x, i + 1
        if x & 0xC0 == 0x80:
            return ((x & 0x3F) << 8) | blob[i + 1], i + 2
        return ((x & 0x1F) << 24) | (blob[i + 1] << 16) | (blob[i + 2] << 8) | blob[i + 3], i + 4

    heaps = table[6]
    valid = struct.unpack_from("<Q", table, 8)[0]
    at, rows = 24, {}
    for i in range(64):
        if valid >> i & 1:
            rows[i] = struct.unpack_from("<I", table, at)[0]
            at += 4
    if not rows or min(rows) != 0x30:   # Document is the first table of a stand-alone portable PDB
        raise ValueError("no Document table")
    blob_index = 4 if heaps & 4 else 2
    guid_index = 4 if heaps & 2 else 2
    row_size = 2 * blob_index + 2 * guid_index

    names = []
    for r in range(rows[0x30]):
        index = struct.unpack_from("<I" if blob_index == 4 else "<H", table, at + r * row_size)[0]
        length, i = compressed(index)
        end = i + length
        separator = chr(blob[i]) if blob[i] else ""
        i += 1
        parts = []
        while i < end:
            part, i = compressed(i)
            if part == 0:
                parts.append("")
            else:
                n, j = compressed(part)
                parts.append(blob[j:j + n].decode("utf-8", "replace"))
        names.append(separator.join(parts))
    return names


def check_pdb(built_dll: pathlib.Path) -> pathlib.Path:
    """Studio rule (2026-11-20): ship the PDB that matches the DLL, with no full source path in it."""
    import re
    pdb = built_dll.with_suffix(".pdb")
    root = pathlib.Path(__file__).resolve().parent.parent
    libs = next((p for p in (root.parent / "libs-Tools", root.parent.parent / "libs-Tools") if (p / "pdb_match.py").is_file()), None)
    if not pdb.is_file() or libs is None:
        raise SystemExit(f"fold: FAILED - no PDB at {pdb} or no libs-Tools/pdb_match.py")
    sys.path.insert(0, str(libs))
    from pdb_match import check as pdb_check
    ok, msg = pdb_check(str(built_dll), str(pdb))
    if not ok:
        raise SystemExit("fold: FAILED - PDB: " + msg)
    docs = pdb_documents(pdb)
    full = [d for d in docs if d.startswith(("/", "\\")) or re.match(r"[A-Za-z]:", d)]
    if not docs or full:
        raise SystemExit(f"fold: FAILED - PDB records {len(full)} of {len(docs)} source paths in full: {full[:3]}")
    print(f"fold: {msg}; PDB source paths: 0 full paths in {len(docs)}")
    return pdb


def libs_tools() -> pathlib.Path:
    root = pathlib.Path(__file__).resolve().parent.parent
    libs = next((p for p in (root.parent / "libs-Tools", root.parent.parent / "libs-Tools") if (p / "readme-forge").is_dir()), None)
    if libs is None:
        raise SystemExit("fold: FAILED - no libs-Tools/readme-forge beside the repo")
    return libs


def forge_readme(dist: pathlib.Path, check_badges: bool) -> None:
    """README schema v4.1.2: the store page is forged from README.src.md every fold, never edited by hand (added 1.12.12)."""
    import subprocess
    root = pathlib.Path(__file__).resolve().parent.parent
    cmd = [sys.executable, "-I", "-X", "utf8", str(libs_tools() / "readme-forge" / "forge_readme.py"), str(root / "README.src.md"),
           str(dist / "README.md"), "--manifest", str(dist / "manifest.json"), "--code-root", str(root), "--schema", "4"]
    if check_badges:
        cmd.append("--check-badges")
    if subprocess.run(cmd).returncode != 0:
        raise SystemExit("fold: FAILED - the forge did not write README.md (its reasons are above)")
    lines = (dist / "README.md").read_text(encoding="utf-8").splitlines()
    if len(lines) < 3 or lines[2] != "<!-- README schema v4 -->":
        raise SystemExit("fold: FAILED - the forged README.md does not carry the v4 marker on its third line")


def check_store_texts(zip_path: pathlib.Path) -> None:
    """README schema v4.1.1/v4.1.2 rules 3 and 4, on the zip itself: both stores get this one zip."""
    import subprocess
    cmd = [sys.executable, "-I", "-X", "utf8", str(libs_tools() / "readme-forge" / "check_store_texts.py"), str(zip_path)]
    if subprocess.run(cmd).returncode != 0:
        raise SystemExit("fold: FAILED - the zip's README.md or CHANGELOG.md breaks README schema v4.1.2 (see above)")


def stage_dll(built_dll: pathlib.Path, dist: pathlib.Path) -> pathlib.Path:
    staged = dist / "plugins" / built_dll.name
    staged.parent.mkdir(parents=True, exist_ok=True)
    if not staged.exists() or staged.read_bytes() != built_dll.read_bytes():
        shutil.copy2(built_dll, staged)
        print(f"fold: staged {staged.relative_to(dist.parent)}")
    return staged


def pack(dist: pathlib.Path, version: str, staged_dll: pathlib.Path) -> pathlib.Path:
    out = dist / f"Wonderland-v{version}.zip"
    entries = []
    for name in PACKAGE_FILES:
        src = dist / name
        if src.exists():
            entries.append((name, src))
    entries.append(("plugins/" + staged_dll.name, staged_dll))
    entries.append(("plugins/" + staged_dll.with_suffix(".pdb").name, staged_dll.with_suffix(".pdb")))

    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
        for arcname, src in entries:
            assert "\\" not in arcname, f"backslash in entry name: {arcname!r}"
            info = zipfile.ZipInfo(arcname, date_time=BUILD_TIME)
            info.compress_type = zipfile.ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            z.writestr(info, src.read_bytes())

    with zipfile.ZipFile(out) as z:
        stamps = sorted({info.date_time for info in z.infolist()})
        if stamps != [BUILD_TIME]:
            print(f"fold: zip entries are stamped {stamps}, expected only this fold's build time {BUILD_TIME}", file=sys.stderr)
            raise SystemExit(1)
    digest = hashlib.sha256(staged_dll.read_bytes()).hexdigest()
    print(f"fold: {out.name}  ({len(entries)} entries, dll sha256 {digest[:16]}...)")
    print(f"fold: zip sha256 {hashlib.sha256(out.read_bytes()).hexdigest()}, every entry stamped {STAMP_TEXT} (the build time)")
    return out


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--version", default=None, help="Version to pack (defaults to manifest.json version)")
    ap.add_argument("--dist", type=pathlib.Path, default=pathlib.Path(__file__).parent.parent / "HexiumDist")
    ap.add_argument("--dll", type=pathlib.Path, default=pathlib.Path(__file__).parent.parent / "bin" / "Release" / "net472" / "Wonderland.dll")
    ap.add_argument("--check-badges", action="store_true", help="have the forge fetch every badge (200 and SVG wanted)")
    args = ap.parse_args()

    dist = args.dist.resolve()
    dll = args.dll.resolve()

    if not dll.exists():
        print(f"fold: no built DLL at {dll}", file=sys.stderr)
        return 1
    if not dist.is_dir():
        print(f"fold: no dist folder at {dist}", file=sys.stderr)
        return 1

    manifest_file = dist / "manifest.json"
    version = args.version
    if not version and manifest_file.exists():
        try:
            version = json.loads(manifest_file.read_text(encoding="utf-8")).get("version_number")
        except Exception:
            pass
    if not version:
        version = "0.10.4"

    stamp_manifest(manifest_file, version)
    forge_readme(dist, args.check_badges)
    pdb = check_pdb(dll)
    staged = stage_dll(dll, dist)
    shutil.copy2(pdb, staged.with_suffix(".pdb"))
    check_store_texts(pack(dist, version, staged))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
