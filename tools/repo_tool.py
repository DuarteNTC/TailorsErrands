#!/usr/bin/env python3
"""Maintain and check a Dalamud custom repository file (repo.json). Standard library only.

  repo_tool.py verify-zip latest.zip --tag v1.2.0.0
  repo_tool.py update latest.zip --tag v1.2.0.0 --repo owner/name --repo-json repo.json
  repo_tool.py check https://raw.githubusercontent.com/owner/name/main/repo.json

The checks mirror Dalamud's PluginRepository, PluginManager.IsManifestEligible and
InstallPluginInternalAsync (15.0.5.0), so a passing "check" means the installer accepts the feed.
"""
import argparse
import io
import json
import re
import sys
import time
import urllib.request
import zipfile
from concurrent.futures import ThreadPoolExecutor

OFFICIAL_FEED = "https://kamori.goats.dev/Plugin/PluginMaster"
VERSION_INFO = "https://kamori.goats.dev/Dalamud/Release/VersionInfo?track=release"
TESTING_KEYS = ("TestingAssemblyVersion", "TestingDalamudApiLevel", "DownloadLinkTesting", "TestingChangelog")


class Problem(Exception):
    pass


def version(text):
    """Parse like .NET System.Version, where missing parts sort below 0 (1.0.0 != 1.0.0.0)."""
    if not isinstance(text, str) or not re.fullmatch(r"\d+(\.\d+){1,3}", text):
        raise Problem(f"{text!r} is not a valid version, expected something like 1.2.0.0")
    parts = [int(p) for p in text.split(".")]
    return tuple(parts + [-1] * (4 - len(parts)))


def fetch(url):
    request = urllib.request.Request(url, headers={"User-Agent": "repo-tool", "Cache-Control": "no-cache"})
    with urllib.request.urlopen(request, timeout=30) as response:
        return response.read()


def read_manifest(data):
    """Return the manifest from a plugin zip, checking the layout the installer needs."""
    try:
        archive = zipfile.ZipFile(io.BytesIO(data))
    except zipfile.BadZipFile:
        raise Problem("download is not a zip file (a private repo or wrong link returns an HTML page)")
    names = set(archive.namelist())
    found = []
    for name in names:
        if name.endswith(".json") and "/" not in name and "\\" not in name and name[:-5] + ".dll" in names:
            try:
                manifest = json.loads(archive.read(name).decode("utf-8-sig"))
            except ValueError:
                continue
            if isinstance(manifest, dict) and manifest.get("InternalName") == name[:-5]:
                found.append(manifest)
    if len(found) != 1:
        raise Problem("zip must hold exactly one <InternalName>.dll and <InternalName>.json pair at its top level")
    bundled = sorted(n for n in names if n in ("Dalamud.dll", "FFXIVClientStructs.dll", "Lumina.dll", "Lumina.Excel.dll"))
    if bundled:
        raise Problem(f"zip bundles Dalamud's own files, which breaks loading: {', '.join(bundled)}")
    return found[0]


def split_tag(tag):
    match = re.fullmatch(r"(testing-)?v(\d+(?:\.\d+){1,3})", tag)
    if not match:
        raise Problem(f"tag {tag!r} must look like v1.2.0.0 or testing-v1.2.0.0")
    return bool(match.group(1)), match.group(2)


def verify_zip(path, tag):
    with open(path, "rb") as handle:
        manifest = read_manifest(handle.read())
    testing, tagged = split_tag(tag)
    built = manifest["AssemblyVersion"]
    if [max(p, 0) for p in version(tagged)] != [max(p, 0) for p in version(built)]:
        raise Problem(f"tag {tag} does not match <Version> in the .csproj, which built {built}")
    return manifest, testing


def update(args):
    manifest, testing = verify_zip(args.zip, args.tag)
    with open(args.repo_json, encoding="utf-8-sig") as handle:
        entries = json.load(handle)
    if not isinstance(entries, list):
        raise Problem("repo.json must be a JSON array")

    name, built = manifest["InternalName"], manifest["AssemblyVersion"]
    old = next((e for e in entries if e.get("InternalName") == name), None)
    # The tag is part of the link: "releases/latest" could serve a zip that does not match this entry.
    link = f"https://github.com/{args.repo}/releases/download/{args.tag}/latest.zip"
    now = int(time.time())

    if testing and old and not old.get("IsTestingExclusive"):
        entry = dict(old)
    else:
        entry = dict(manifest)
        entry.update(IsHide=False, IsTestingExclusive=testing, LastUpdate=now,
                     DownloadLinkInstall=link, DownloadLinkUpdate=link, DownloadLinkTesting=link)

    if testing:
        if version(built) <= version(entry["AssemblyVersion"]) and not entry["IsTestingExclusive"]:
            raise Problem(f"testing version {built} must be higher than stable {entry['AssemblyVersion']}")
        entry.update(TestingAssemblyVersion=built, TestingDalamudApiLevel=manifest["DalamudApiLevel"],
                     DownloadLinkTesting=link, LastUpdate=now)
        if manifest.get("Changelog"):
            entry["TestingChangelog"] = manifest["Changelog"]
        else:
            entry.pop("TestingChangelog", None)
    elif old:
        previous = old.get("TestingAssemblyVersion") if old.get("IsTestingExclusive") else old["AssemblyVersion"]
        if previous and version(built) < version(previous):
            raise Problem(f"{built} is lower than the published {previous}, so nobody would be offered it")
        if old.get("TestingAssemblyVersion") and version(old["TestingAssemblyVersion"]) > version(built):
            entry.update({k: old[k] for k in TESTING_KEYS if k in old})

    entries = [entry if e is old else e for e in entries] if old else entries + [entry]
    with open(args.repo_json, "w", encoding="utf-8", newline="\n") as handle:
        json.dump(entries, handle, indent=2, ensure_ascii=False)
        handle.write("\n")
    print(f"{args.repo_json}: {name} {built} ({'testing' if testing else 'stable'})")


def testing_is_newer(entry):
    """Dalamud ignores a testing build unless its version is above the stable one."""
    try:
        return version(entry.get("TestingAssemblyVersion")) > version(entry.get("AssemblyVersion"))
    except Problem:
        return False


def check_entry(entry, api_level, official, download):
    errors, warnings = [], []
    name = entry.get("InternalName")
    for key in ("InternalName", "Name", "AssemblyVersion"):
        if not str(entry.get(key) or "").strip():
            errors.append(f"{key} is missing, so Dalamud drops the entry")
    if errors:
        return errors, warnings
    for key in ("Author", "Punchline", "Description"):
        if not entry.get(key):
            warnings.append(f"{key} is empty")
    if official and name.lower() in official:
        errors.append("InternalName is used by a plugin in the official repository, so Dalamud ignores this one")
    if entry.get("IsHide"):
        warnings.append("IsHide is true, so it is not listed")
    if entry.get("ApplicableVersion", "any") != "any":
        warnings.append("ApplicableVersion is not 'any': the plugin disappears at the next game patch")

    tracks = []
    if not entry.get("IsTestingExclusive"):
        tracks.append(("stable", "AssemblyVersion", "DalamudApiLevel", "DownloadLinkInstall"))
    if entry.get("IsTestingExclusive") or testing_is_newer(entry):
        tracks.append(("testing", "TestingAssemblyVersion", "TestingDalamudApiLevel", "DownloadLinkTesting"))
    for track, version_key, api_key, link_key in tracks:
        try:
            wanted = version(entry.get(version_key))
        except Problem as problem:
            errors.append(f"{track}: {version_key} {problem}")
            continue
        level = entry.get(api_key)
        if api_level and level != api_level:
            errors.append(f"{track}: {api_key} is {level}, but Dalamud is on {api_level}. Rebuild with the current SDK")
        link = entry.get(link_key) or ""
        if not link.startswith("https://"):
            errors.append(f"{track}: {link_key} is not an https link")
            continue
        if not download:
            continue
        try:
            manifest = read_manifest(fetch(link))
        except (Problem, OSError) as problem:
            errors.append(f"{track}: {link_key} {link}: {problem}")
            continue
        if manifest["InternalName"] != name:
            errors.append(f"{track}: zip holds {manifest['InternalName']}, not {name}")
        if version(manifest["AssemblyVersion"]) != wanted:
            errors.append(f"{track}: zip is version {manifest['AssemblyVersion']}, but the entry says "
                          f"{entry[version_key]}. They must be written identically")
        if manifest.get("WorkingPluginId"):
            errors.append(f"{track}: zip manifest must not contain WorkingPluginId")
    return errors, warnings


def check(args):
    is_url = args.source.startswith(("http://", "https://"))
    if is_url and "github.com/" in args.source and "/blob/" in args.source:
        raise Problem("this is a GitHub web page. Use the raw link: "
                      "https://raw.githubusercontent.com/OWNER/REPO/main/repo.json")
    if is_url:
        raw = fetch(args.source)
    else:
        with open(args.source, "rb") as handle:
            raw = handle.read()
    try:
        entries = json.loads(raw.decode("utf-8-sig"))
    except ValueError as problem:
        raise Problem(f"not valid JSON: {problem}")
    if not isinstance(entries, list):
        raise Problem("the top level must be a JSON array, even for a single plugin")
    if not entries:
        print("The feed is empty: nothing has been published yet.")

    api_level, official = args.api, set()
    if not args.offline:
        try:
            if not api_level:
                api_level = int(json.loads(fetch(VERSION_INFO))["assemblyVersion"].split(".")[0])
            official = {e["InternalName"].lower() for e in json.loads(fetch(OFFICIAL_FEED))}
        except (OSError, ValueError, KeyError) as problem:
            print(f"warning: could not reach the Dalamud servers, some checks were skipped: {problem}")

    failed = False
    with ThreadPoolExecutor(max_workers=8) as pool:
        results = list(pool.map(lambda e: check_entry(e, api_level, official, not args.offline), entries))
    for entry, (errors, warnings) in zip(entries, results):
        print(f"{'FAIL' if errors else 'ok  '} {entry.get('InternalName')} {entry.get('AssemblyVersion')}")
        for text in errors:
            print(f"     error: {text}")
        for text in warnings:
            print(f"     warning: {text}")
        failed |= bool(errors)
    return 1 if failed else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    sub = commands.add_parser("verify-zip", help="check a built zip against a release tag")
    sub.add_argument("zip")
    sub.add_argument("--tag", required=True)
    sub = commands.add_parser("update", help="add or update a plugin in repo.json")
    sub.add_argument("zip")
    sub.add_argument("--tag", required=True)
    sub.add_argument("--repo", required=True, help="owner/name on GitHub")
    sub.add_argument("--repo-json", default="repo.json")
    sub = commands.add_parser("check", help="check a feed the way Dalamud reads it")
    sub.add_argument("source", help="URL or path of repo.json")
    sub.add_argument("--api", type=int, help="API level to expect (default: ask Dalamud's server)")
    sub.add_argument("--offline", action="store_true", help="skip downloads and server lookups")
    args = parser.parse_args()
    try:
        if args.command == "verify-zip":
            manifest, _ = verify_zip(args.zip, args.tag)
            print(f"ok: {manifest['InternalName']} {manifest['AssemblyVersion']}, API {manifest['DalamudApiLevel']}")
            return 0
        if args.command == "update":
            return update(args) or 0
        return check(args)
    except (Problem, OSError) as problem:
        print(f"error: {problem}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
