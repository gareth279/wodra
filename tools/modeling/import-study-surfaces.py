"""Fetch and downsample the CC0 Poly Haven surface set. Python 3 and Pillow."""
import hashlib
import io
import json
from pathlib import Path
from urllib.request import Request, urlopen
from PIL import Image

target = Path(__file__).resolve().parents[2] / "src/IndoorCycling.Game/Assets/World/VisualStudy"
target.mkdir(parents=True, exist_ok=True)

def fetch(url):
    with urlopen(Request(url, headers={"User-Agent": "Wodra art prototype (gareth279/wodra)"}), timeout=45) as response:
        return response.read()

for asset in ("asphalt_04", "forest_ground_04", "aerial_grass_rock"):
    manifest = json.loads(fetch("https://api.polyhaven.com/files/" + asset))
    for role, key in (("color", "Diffuse"), ("normal", "nor_gl"), ("arm", "arm")):
        entry = manifest[key]["1k"]["jpg"]
        data = fetch(entry["url"])
        if hashlib.md5(data).hexdigest() != entry["md5"]:
            raise ValueError("Upstream checksum mismatch: " + entry["url"])
        tile = Image.open(io.BytesIO(data)).convert("RGB").resize((512, 512), Image.Resampling.LANCZOS)
        tile.save(target / f"{asset}-{role}.jpg", quality=89, subsampling=0)


sky = fetch("https://dl.polyhaven.org/file/ph-assets/HDRIs/hdr/1k/kloppenheim_06_puresky_1k.hdr")
if hashlib.md5(sky).hexdigest() != "995d68b1656f26452572645c0ffe898b":
    raise ValueError("Kloppenheim source checksum mismatch")
(target / "kloppenheim_06.hdr").write_bytes(sky)
