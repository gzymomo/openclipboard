#!/usr/bin/env python3
"""Build the multi-resolution Windows icon from the generated PNG set.

Run `swift tools/render-icons.swift` first, then this script. Each ICO entry is
a PNG rendered natively at its own size; no image is scaled from another.
"""

from io import BytesIO
from pathlib import Path
import struct

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
ICON_DIR = ROOT / "src/OpenClipboard.App/Assets/Icons"
OUTPUT = ROOT / "src/OpenClipboard.App/Assets/app.ico"
SIZES = [16, 24, 32, 48, 64, 128, 256]


def main() -> None:
    entries = []
    for size in SIZES:
        buffer = BytesIO()
        with Image.open(ICON_DIR / f"logo-{size}.png") as image:
            image.convert("RGBA").save(buffer, format="PNG", optimize=True)
        entries.append((size, buffer.getvalue()))

    count = len(entries)
    offset = 6 + 16 * count
    directory = bytearray()
    payload = bytearray()
    for size, png in entries:
        encoded_size = 0 if size == 256 else size
        directory += struct.pack(
            "<BBBBHHII", encoded_size, encoded_size, 0, 0, 1, 32, len(png), offset
        )
        payload += png
        offset += len(png)

    OUTPUT.write_bytes(struct.pack("<HHH", 0, 1, count) + bytes(directory) + bytes(payload))
    print(f"Wrote {OUTPUT} with {count} sizes")


if __name__ == "__main__":
    main()
