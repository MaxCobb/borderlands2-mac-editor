#!/usr/bin/env python3
"""Extract verified Chinese weapon/item name mappings from a local Borderlands 2 Chinese patch (.int files)."""
from pathlib import Path
import json
import re
import sys

root = Path(__file__).resolve().parents[1]
dumps = root / ".local/upstream/Gibbed.Borderlands2/projects/Gibbed.Borderlands2.GameInfo/Resources/Dumps"
patch_root = Path(sys.argv[1]) if len(sys.argv) > 1 else root.parent / "无主之地2 Mac 汉化补丁 整合版/borderlands 2"
output = root / ".local/zh-CN-names.json"

if not patch_root.exists():
    sys.exit(f"Patch directory not found: {patch_root}")

# Load canonical resource keys from upstream dumps (case-insensitive lookup -> canonical key)
canonical = {}
stats_total = {}
for fname in ("Weapon Name Parts.json", "Item Name Parts.json", "Items.json"):
    data = json.loads((dumps / fname).read_text(encoding="utf-8-sig"))
    stats_total[fname] = len(data)
    for k in data.keys():
        canonical[k.lower()] = (k, fname)

section_re = re.compile(r"^\[([^\s\]]+)(?:\s+[^\]]+)?\]\s*$")
translated = {}
stats_hit = {k: 0 for k in stats_total}

int_files = list(patch_root.rglob("*.int"))
for int_file in int_files:
    pkg = int_file.stem.lower()
    raw = int_file.read_bytes()
    text = None
    for enc in ("utf-16", "utf-8-sig", "gb18030"):
        try:
            text = raw.decode(enc)
            break
        except UnicodeDecodeError:
            continue
    if not text:
        continue

    current_key = None
    for line in text.splitlines():
        s = line.strip()
        if not s:
            continue
        m = section_re.match(s)
        if m:
            sec = m.group(1).lower()
            full = f"{pkg}.{sec}"
            current_key = canonical.get(full)
            continue
        if current_key and ("=" in s):
            k, v = s.split("=", 1)
            k = k.strip()
            v = v.strip()
            if k in ("PartName", "ItemName") and v and not any(ord(c) < 32 for c in v):
                canon_name, source_file = current_key
                if canon_name not in translated:
                    stats_hit[source_file] += 1
                translated[canon_name] = v

output.write_text(json.dumps(translated, ensure_ascii=False, indent=2, sort_keys=True), encoding="utf-8")
print(f"Scanned {len(int_files)} .int files -> {output}")
for fname, total in stats_total.items():
    print(f"  {fname}: {stats_hit[fname]} / {total} matched")
print(f"Total Chinese entries: {len(translated)} ({output.stat().st_size // 1024} KB)")
