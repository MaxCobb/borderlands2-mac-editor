#!/usr/bin/env python3
"""Download pinned upstream sources and the official arm64 SDK into .local.
Requires Python 3.12+, git and curl. Never resets an existing checkout.
"""
from pathlib import Path
import hashlib, json, subprocess, tarfile
ROOT = Path(__file__).resolve().parents[1]
LOCAL = ROOT / ".local"
LOCK = json.loads((ROOT / "upstream.lock.json").read_text())
def run(*args):
    subprocess.run(args, check=True, cwd=ROOT)
def checkout(spec, path):
    if not path.exists():
        run("git", "clone", spec["url"], str(path))
        run("git", "-C", str(path), "checkout", "--detach", spec["commit"])
    actual = subprocess.check_output(["git", "-C", str(path), "rev-parse", "HEAD"], text=True).strip()
    if actual != spec["commit"]:
        raise SystemExit(f"Checkout differs from lock; refusing to reset: {path}")
    dirty = subprocess.check_output(["git", "-C", str(path), "status", "--porcelain"], text=True)
    if dirty:
        raise SystemExit(f"Checkout is modified; refusing to continue: {path}")
LOCAL.mkdir(exist_ok=True)
upstream = LOCAL / "upstream" / "Gibbed.Borderlands2"
upstream.parent.mkdir(exist_ok=True)
checkout(LOCK["gibbed"], upstream)
run("git", "-C", str(upstream), "submodule", "update", "--init", "--recursive")
for path, expected in LOCK["gibbed"]["submodules"].items():
    actual = subprocess.check_output(["git", "-C", str(upstream / path), "rev-parse", "HEAD"], text=True).strip()
    if actual != expected:
        raise SystemExit(f"Submodule differs from lock: {path}")
assembly = upstream / "other" / "MiniLZO.dll"
if hashlib.sha256(assembly.read_bytes()).hexdigest() != LOCK["minilzoAssemblySha256"]:
    raise SystemExit("MiniLZO assembly hash mismatch")
checkout(LOCK["minilzoSource"], LOCAL / "upstream" / "MiniLZO")
sdk = LOCK["dotnetSdk"]
install = LOCAL / "dotnet"
if not (install / "dotnet").exists():
    archive = LOCAL / "dotnet-sdk.tar.gz"
    if not archive.exists() or hashlib.sha512(archive.read_bytes()).hexdigest() != sdk["hash"]:
        run("curl", "-fL", "--retry", "2", sdk["url"], "-o", str(archive))
    if hashlib.sha512(archive.read_bytes()).hexdigest() != sdk["hash"]:
        raise SystemExit("SDK SHA512 mismatch")
    install.mkdir(exist_ok=True)
    with tarfile.open(archive) as tar:
        tar.extractall(install, filter="data")
run("sh", "tools/dev.sh", "--version")
print("Pinned sources and SDK ready. Build with: sh tools/dev.sh build Borderlands2.sln -c Release")
