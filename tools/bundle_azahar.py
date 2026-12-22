"""Bundle the official stable Windows build. Run from the repository root."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import tempfile
import urllib.request
import zipfile

ROOT = Path(__file__).resolve().parents[1]
REPO = "https://github.com/azahar-emu/azahar"
API = "https://api.github.com/repos/azahar-emu/azahar/releases/latest"


def select(release):
    tag = release["tag_name"]
    if release["draft"] or release["prerelease"] or not re.fullmatch(r"\d+(?:\.\d+)+", tag):
        raise ValueError("Expected an official stable Azahar release")
    name = f"azahar-windows-msvc-{tag}.zip"
    asset, = [a for a in release["assets"] if a["name"] == name]
    if asset["browser_download_url"] != f"{REPO}/releases/download/{tag}/{name}":
        raise ValueError("Unexpected Azahar download location")
    if not re.fullmatch(r"sha256:[a-f0-9]{64}", asset.get("digest") or ""):
        raise ValueError("Missing GitHub SHA-256")
    return tag, asset


def bundle(archive, release, dest):
    tag, asset = select(release)
    digest = hashlib.sha256(archive.read_bytes()).hexdigest()
    if archive.stat().st_size != asset["size"] or "sha256:" + digest != asset["digest"]:
        raise ValueError("Azahar download does not match the release")
    dest.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=dest.parent) as temp:
        folder = Path(temp)
        with zipfile.ZipFile(archive) as z:
            for member in z.infolist():
                parts = member.filename.replace(chr(92), "/").rstrip("/").split("/")
                if parts[0] != asset["name"][:-4] or any(
                        not p or p.endswith((" ", ".")) or ":" in p for p in parts):
                    raise ValueError(f"Unexpected archive path: {member.filename}")
                if member.is_dir():
                    continue
                if len(parts) < 2 or parts[1].lower() in ("user", "config", "sdmc", "nand"):
                    raise ValueError("Azahar package must not include user data")
                target = folder.joinpath(*parts[1:])
                target.parent.mkdir(parents=True, exist_ok=True)
                with z.open(member) as src, target.open("xb") as out:
                    shutil.copyfileobj(src, out)
        for name in ("azahar.exe", "Qt6Core.dll", "plugins/platforms/qwindows.dll"):
            with (folder / name).open("rb") as f:
                if f.read(2) != b"MZ":
                    raise ValueError(f"Invalid binary: {name}")
        rpc, = folder.rglob("AzaharRPC.py")
        source = rpc.read_text(encoding="utf-8")
        for field, value in (("CURRENT_REQUEST_VERSION", 2), ("CITRA_PORT", 45987), ("ReadMemory", 1)):
            if not re.search(rf"(?m)^\s*{field}\s*=\s*{value}\b", source):
                raise ValueError(f"Check RPC compatibility for Azahar {tag}: {field}")
        shutil.copyfile(ROOT / "licenses/melonDS-GPL-3.0.txt", folder / "GPL-3.0.txt")
        manifest = f"Azahar {tag}\n{REPO}/releases/tag/{tag}\n{REPO}/tree/{tag}\nSHA-256 {digest}\n"
        (folder / "release.txt").write_text(manifest, encoding="utf-8")
        shutil.copytree(folder, dest, dirs_exist_ok=True)
        for file in folder.rglob("*"):
            if file.is_file() and file.read_bytes() != (dest / file.relative_to(folder)).read_bytes():
                raise IOError(f"Azahar copy failed: {file.name}")
    print(manifest)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--archive", type=Path, help="Use a previously downloaded official ZIP")
    parser.add_argument("--metadata", type=Path, help="Saved GitHub release JSON for offline bundling")
    args = parser.parse_args()
    headers = {"User-Agent": "PokeRNGPilot-build"}
    if os.getenv("GITHUB_TOKEN"):
        headers["Authorization"] = "Bearer " + os.environ["GITHUB_TOKEN"]
    if args.metadata:
        if not args.archive:
            parser.error("--metadata requires --archive")
        release = json.loads(args.metadata.read_text(encoding="utf-8-sig"))
    else:
        with urllib.request.urlopen(urllib.request.Request(API, headers=headers), timeout=30) as response:
            release = json.load(response)
    tag, asset = select(release)
    with tempfile.TemporaryDirectory() as temp:
        archive = args.archive or Path(temp) / asset["name"]
        if not args.archive:
            with urllib.request.urlopen(asset["browser_download_url"], timeout=120) as response:
                with archive.open("wb") as out:
                    shutil.copyfileobj(response, out)
        bundle(archive, release, ROOT / "dist/azahar")
