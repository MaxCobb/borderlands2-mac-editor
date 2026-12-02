#!/usr/bin/env python3
"""Create a local development .app wrapper for macOS. Requires this checkout's .local SDK."""
from pathlib import Path
import plistlib, shutil, shlex

root = Path(__file__).resolve().parents[1]
build = root / 'src/Borderlands2.Mac/bin/Release/net10.0'
assert (build / 'Borderlands2.Mac').exists(), 'Build src/Borderlands2.Mac first'

app = root / 'artifacts/P4Preview.app'
if app.exists():
    shutil.rmtree(app)

mac = app / 'Contents/MacOS'
mac.mkdir(parents=True, exist_ok=True)

KEEP_RUNTIMES = {'osx', 'osx-arm64', 'osx-x64', 'unix'}

def ignore_non_mac(directory, names):
    if Path(directory).name == 'runtimes':
        return [n for n in names if n not in KEEP_RUNTIMES]
    return []

shutil.copytree(build, mac, dirs_exist_ok=True, ignore=ignore_non_mac)

info = {
    'CFBundleIdentifier': 'local.borderlands2.editor.preview',
    'CFBundleName': '无主之地2存档编辑器',
    'CFBundleDisplayName': '无主之地2存档编辑器',
    'CFBundleExecutable': 'launch',
    'CFBundlePackageType': 'APPL',
    'CFBundleVersion': '0.4.0',
    'CFBundleShortVersionString': '0.4.0',
    'NSHighResolutionCapable': True,
    'NSPrincipalClass': 'NSApplication',
}
(app / 'Contents/Info.plist').write_bytes(plistlib.dumps(info))

script = (
    '#!/bin/sh\nset -eu\n'
    'export DOTNET_ROOT=' + shlex.quote(str(root / '.local/dotnet')) + '\n'
    'export BL2_ASSET_CATALOG=' + shlex.quote(str(root / '.local/upstream/Gibbed.Borderlands2/projects/Gibbed.Borderlands2.GameInfo/Resources/Dumps/Asset Library Manager.json')) + '\n'
    'export BL2_ZH_NAMES=' + shlex.quote(str(root / '.local/zh-CN-names.json')) + '\n'
    'export DOTNET_CLI_TELEMETRY_OPTOUT=1\n'
    'export AVALONIA_TELEMETRY_OPTOUT=1\n'
    'cd "$(dirname "$0")"\n'
    'exec ./Borderlands2.Mac "$@"\n'
)
(mac / 'launch').write_text(script)
(mac / 'launch').chmod(0o755)
print(app)
