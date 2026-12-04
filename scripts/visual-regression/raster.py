"""Exact RGB comparison for the synthetic visual regression fixtures."""

from dataclasses import dataclass
from pathlib import Path
import re
import struct
import zlib

MAX_PIXELS = 16_000_000


@dataclass(frozen=True)
class Raster:
    width: int
    height: int
    rgb: bytes

    def __post_init__(self):
        if not (0 < self.width and 0 < self.height and self.width * self.height <= MAX_PIXELS):
            raise ValueError("Invalid or oversized raster dimensions.")
        if len(self.rgb) != self.width * self.height * 3:
            raise ValueError("Incorrect RGB raster length.")


def read_ppm(path: Path) -> Raster:
    # pdftoppm produces binary P6 with maxval 255. Consume only the header
    # delimiter after maxval: the first actual pixel may itself be whitespace.
    if path.stat().st_size > MAX_PIXELS * 3 + 1024:
        raise ValueError(f"Oversized PPM: {path}")
    data = path.read_bytes()
    header = re.match(rb"P6[ \t\r\n]+([0-9]+)[ \t\r\n]+([0-9]+)[ \t\r\n]+255(?:\r\n|[ \t\r\n])", data)
    if header is None:
        raise ValueError(f"Expected an 8-bit RGB P6 image: {path}")
    return Raster(int(header[1]), int(header[2]), data[header.end():])


def write_png(path: Path, image: Raster) -> None:
    def chunk(tag, payload):
        return struct.pack(">I", len(payload)) + tag + payload + struct.pack(">I", zlib.crc32(tag + payload))

    stride = image.width * 3
    rows = b"".join(b"\0" + image.rgb[offset:offset + stride]
                    for offset in range(0, len(image.rgb), stride))
    header = struct.pack(">IIBBBBB", image.width, image.height, 8, 2, 0, 0, 0)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header)
                     + chunk(b"IDAT", zlib.compress(rows)) + chunk(b"IEND", b""))


def compare(reference: Raster, candidate: Raster) -> tuple[dict, Raster | None]:
    result = {
        "referenceSize": [reference.width, reference.height],
        "candidateSize": [candidate.width, candidate.height],
    }
    if (reference.width, reference.height) != (candidate.width, candidate.height):
        # Never stretch or align pages to conceal a layout-size regression.
        return result | {"status": "dimensions-changed"}, None
    if reference.rgb == candidate.rgb:
        return result | {"status": "match", "changedPixels": 0, "boundingBox": None}, None

    width, height = reference.width, reference.height
    diff = bytearray(len(reference.rgb))
    count, min_x, min_y, max_x, max_y = 0, width, height, -1, -1
    for offset in range(0, len(diff), 3):
        original = reference.rgb[offset:offset + 3]
        if original != candidate.rgb[offset:offset + 3]:
            count += 1
            x, y = (offset // 3) % width, (offset // 3) // width
            min_x, min_y = min(min_x, x), min(min_y, y)
            max_x, max_y = max(max_x, x), max(max_y, y)
            diff[offset:offset + 3] = b"\xff\x00\xff"
        else:
            gray = (sum(original) // 3 + 255) // 2
            diff[offset:offset + 3] = bytes((gray, gray, gray))

    return result | {
        "status": "pixels-changed",
        "changedPixels": count,
        "totalPixels": width * height,
        # Inclusive pixel bounds, with origin at the top left.
        "boundingBox": [min_x, min_y, max_x, max_y],
    }, Raster(width, height, bytes(diff))
