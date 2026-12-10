"""Installs QuestLog into Kenshi\\mods\\QuestLog, and optionally writes the shareable zip.

Copies dist/QuestLog/ (what the Release build puts there: QuestLog.dll, meitou.json, QuestLog.mod, QuestsTab.layout, QuestLogTownMap.png and
README.txt; the town plan turns itself off without its picture), and removes what earlier versions shipped or read that this one does not (RETIRED:
the Classic and Modern builds, the shim Meitou.Modding.dll, the ModSettings schema, and QuestLog.settings.json: the settings are on the game's
Settings > Mod settings page, kept in meitou.user.json). Refuses while the game runs (it holds the DLL open).

    python3 tools/install.py                   # into the Kenshi folder the Meitou launcher uses (launcher.json), from WSL or Windows
    python3 tools/install.py --kenshi PATH     # another Kenshi folder
    python3 tools/install.py --zip PATH.zip    # also write the shareable zip (a QuestLog folder with the same files)
Build first: dotnet build -c Release with the .NET 11 SDK (QuestLog.csproj; it fills dist/QuestLog/).
"""
import argparse, json, os, pathlib, shutil, subprocess, sys, zipfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
DIST = ROOT / "dist" / "QuestLog"                       # the Release build's mod folder
SHIPPED = ["QuestLog.dll", "meitou.json", "QuestLog.mod", "QuestsTab.layout", "QuestLogTownMap.png", "README.txt"]
RETIRED = ["QuestLog.Classic.dll", "QuestLog.Modern.dll", "Meitou.Modding.dll", "settings.schema.json", "QuestLog.settings.json"]


def windows_path(path: str) -> pathlib.Path:
    """A Windows path as this Python sees it (E:\\x -> /mnt/e/x under WSL)."""
    if os.name == "nt" or len(path) < 2 or path[1] != ":":
        return pathlib.Path(path)
    return pathlib.Path("/mnt") / path[0].lower() / path[3:].replace("\\", "/")


def launcher_folder() -> pathlib.Path | None:
    candidates = []
    if os.environ.get("LOCALAPPDATA"):
        candidates.append(pathlib.Path(os.environ["LOCALAPPDATA"]) / "Meitou")
    candidates += sorted(pathlib.Path("/mnt/c/Users").glob("*/AppData/Local/Meitou")) if pathlib.Path("/mnt/c/Users").exists() else []
    return next((c for c in candidates if (c / "launcher.json").exists()), None)


def kenshi_folder() -> pathlib.Path:
    folder = launcher_folder()
    if folder is None:
        sys.exit("Meitou's launcher.json not found: pass --kenshi")
    path = json.loads((folder / "launcher.json").read_text(encoding="utf-8-sig")).get("KenshiPath")
    if not path:
        sys.exit("launcher.json has no KenshiPath: pass --kenshi")
    return windows_path(path)


def game_running() -> bool:
    tasklist = "tasklist" if os.name == "nt" else "/mnt/c/Windows/System32/tasklist.exe"
    try:
        out = subprocess.run([tasklist], capture_output=True, text=True, check=True).stdout.lower()
    except (OSError, subprocess.CalledProcessError):
        return False
    return "meitouclient.exe" in out


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--kenshi", help="the Kenshi folder (default: the launcher's)")
    parser.add_argument("--zip", help="also write the shareable zip here")
    args = parser.parse_args()
    unbuilt = [f for f in SHIPPED if not (DIST / f).exists()]
    if unbuilt:
        sys.exit(f"{', '.join(unbuilt)} not in {DIST}: build first (dotnet build -c Release)")
    if game_running():
        sys.exit("the game is running: close it first (it holds QuestLog.dll open)")

    target = (windows_path(args.kenshi) if args.kenshi else kenshi_folder()) / "mods" / "QuestLog"
    target.mkdir(parents=True, exist_ok=True)
    removed = [f for f in RETIRED if (target / f).exists()]
    for f in removed:
        (target / f).unlink()
    for f in SHIPPED:
        shutil.copy2(DIST / f, target / f)
    print(f"installed into {target} ({len(SHIPPED)} files{'; removed ' + ', '.join(removed) if removed else ''})")

    if args.zip:
        zip_path = windows_path(args.zip)
        with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as z:
            for f in SHIPPED:
                z.write(DIST / f, f"QuestLog/{f}")
        print(f"wrote {zip_path}")


if __name__ == "__main__":
    main()
