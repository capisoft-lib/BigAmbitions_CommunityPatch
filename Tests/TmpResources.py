"""Prepare only the standard Unity TMP fixtures before starting the batch editor."""
import sys
import tarfile
from pathlib import Path

root = Path(sys.argv[2]).resolve()
if root.name != "UnityProbe" or not (root / ".community-patch-probe").is_file():
    raise RuntimeError("Not the isolated editor fixture")
with tarfile.open(sys.argv[1]) as archive:
    files = {f.name: f for f in archive if f.isfile()}
    for path, entry in files.items():
        if not path.endswith("/pathname"):
            continue
        rel = archive.extractfile(entry).read().decode("utf-8")
        dest = (root / rel).resolve()
        if not dest.is_relative_to(root / "Assets" / "TextMesh Pro"):
            continue
        for suffix in ("", ".meta"):
            asset = files.get(path[:-8] + "asset" + suffix)
            if asset:
                target = Path(str(dest) + suffix)
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(archive.extractfile(asset).read())
