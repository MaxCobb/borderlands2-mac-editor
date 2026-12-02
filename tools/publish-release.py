#!/usr/bin/env python3
"""Build a standalone, self-contained Apple Silicon (.app + .zip) package for GitHub Releases."""
from pathlib import Path
import plistlib
import shutil
import subprocess
import sys

VERSION = "1.0.0"
APP_NAME = "无主之地2存档编辑器.app"
ZIP_NAME = f"Borderlands2-Mac-Editor-v{VERSION}-osx-arm64.zip"

CATALOG_FILES = [
    "Asset Library Manager.json",
    "Weapon Parts.json",
    "Item Parts.json",
    "Weapon Name Parts.json",
    "Item Name Parts.json",
    "Items.json",
]

root = Path(__file__).resolve().parents[1]
dumps_dir = root / ".local/upstream/Gibbed.Borderlands2/projects/Gibbed.Borderlands2.GameInfo/Resources/Dumps"
release_dir = root / "artifacts/release"
publish_dir = release_dir / "publish-osx-arm64"
app_dir = release_dir / APP_NAME
zip_path = root / "artifacts" / ZIP_NAME

for name in CATALOG_FILES:
    if not (dumps_dir / name).exists():
        sys.exit(f"Missing catalog file: {dumps_dir / name}\nRun `python3 tools/bootstrap.py` first.")

if release_dir.exists():
    shutil.rmtree(release_dir)
release_dir.mkdir(parents=True, exist_ok=True)

cmd = [
    "sh", "tools/dev.sh", "publish", "src/Borderlands2.Mac/Borderlands2.Mac.csproj",
    "-c", "Release",
    "-r", "osx-arm64",
    "--self-contained", "true",
    "-p:RestoreLockedMode=false",
    "-p:PublishSingleFile=false",
    "-p:DebugSymbols=false",
    "-p:DebugType=None",
    "-m:1", "--disable-build-servers",
    "-o", str(publish_dir),
]
if "--no-restore" in sys.argv:
    cmd.append("--no-restore")
subprocess.run(cmd, cwd=root, check=True)

mac_dir = app_dir / "Contents/MacOS"
res_catalog = app_dir / "Contents/Resources/catalog"
mac_dir.mkdir(parents=True, exist_ok=True)
res_catalog.mkdir(parents=True, exist_ok=True)

shutil.copytree(publish_dir, mac_dir, dirs_exist_ok=True)

for name in CATALOG_FILES:
    shutil.copy2(dumps_dir / name, res_catalog / name)

zh_names = root / ".local/zh-CN-names.json"
if zh_names.exists():
    shutil.copy2(zh_names, res_catalog / "zh-CN-names.json")

# Remove debug/xml documentation noise if any
for pattern in ("*.pdb", "*.xml"):
    for f in mac_dir.glob(pattern):
        f.unlink()

info = {
    "CFBundleIdentifier": "io.github.borderlands2-mac-editor",
    "CFBundleName": "无主之地2存档编辑器",
    "CFBundleDisplayName": "无主之地2存档编辑器",
    "CFBundleExecutable": "Borderlands2.Mac",
    "CFBundlePackageType": "APPL",
    "CFBundleVersion": VERSION,
    "CFBundleShortVersionString": VERSION,
    "LSMinimumSystemVersion": "13.0",
    "NSHighResolutionCapable": True,
    "NSPrincipalClass": "NSApplication",
}
(app_dir / "Contents/Info.plist").write_bytes(plistlib.dumps(info))
(mac_dir / "Borderlands2.Mac").chmod(0o755)

# Ad-hoc code sign for Apple Silicon macOS
subprocess.run(["codesign", "--force", "--deep", "--sign", "-", str(app_dir)], check=True)

if zip_path.exists():
    zip_path.unlink()
subprocess.run(["ditto", "-c", "-k", "--sequesterRsrc", "--keepParent", str(app_dir), str(zip_path)], check=True)

shutil.rmtree(publish_dir)
print(f"Release app : {app_dir}")
print(f"Release zip : {zip_path}")
