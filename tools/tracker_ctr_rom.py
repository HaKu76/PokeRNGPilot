"""Read-only RomFS/GARC access for the installed, unencrypted 3DS titles.

Only the eight supported games' content archives are enumerated. No save
files or keys are needed. Paths in a RomFS are logical names only.
"""
from pathlib import Path
from struct import unpack_from

SDMC = Path(__file__).resolve().parents[1] / "dist/saves/3DS/Azahar/user/sdmc"
TITLES = {"EKJ": "00055d00", "EK2": "00055e00", "ECR": "0011c400", "ECL": "0011c500",
          "BND": "00164800", "BNE": "00175e00", "A2A": "001b5000", "A2B": "001b5100"}


def games(root=SDMC, *, updates=False):
    """Return installed game code -> main content path, or updates only."""
    kind = "0004000e" if updates else "00040000"
    prefix = b"CTR-U-" if updates else b"CTR-P-"
    result = {}
    for code, title in TITLES.items():
        pattern = f"Nintendo 3DS/*/*/title/{kind}/{title}/content/*.app"
        for path in sorted(Path(root).glob(pattern)):
            with path.open("rb") as stream:
                header = stream.read(512)
            if header[0x150:0x159] != prefix + code.encode():
                continue
            if code in result:
                raise ValueError(f"Multiple installations for {code}")
            result[code] = path
    return result


def _bytes(stream, pos, size):
    stream.seek(pos)
    data = stream.read(size)
    if len(data) != size:
        raise ValueError(f"Truncated content at {pos:#x}")
    return data


def files(stream):
    """Index the plain RomFS in a supported NCCH. Return {name: (offset, size)}."""
    header = _bytes(stream, 0, 512)
    if header[0x100:0x104] != b"NCCH" or not header[0x18f] & 4:
        raise ValueError("Expected unencrypted NCCH")
    offset, size = unpack_from("<II", header, 0x1b0)
    offset *= 512
    end = offset + size * 512
    ivfc = _bytes(stream, offset, 96)
    if ivfc[:4] != b"IVFC" or unpack_from("<I", ivfc, 76)[0] != 12:
        raise ValueError("Unsupported RomFS layout")
    base = offset + 4096
    info = unpack_from("<10I", _bytes(stream, base, 40))
    _, _, _, di, ds, _, _, fi, fs, start = info
    if info[0] != 40 or not 40 <= di <= di + ds <= fi <= fi + fs <= start <= 0x1000000 or base + start > end:
        raise ValueError("Invalid RomFS index")
    directories = _bytes(stream, base + di, ds)
    entries = _bytes(stream, base + fi, fs)

    def directory(at):
        parts = []
        seen = set()
        while at:
            if at in seen or at + 24 > ds:
                raise ValueError("Invalid RomFS directory")
            seen.add(at)
            parent, _, _, _, _, n = unpack_from("<6I", directories, at)
            if at + 24 + n > ds:
                raise ValueError("Invalid directory name")
            parts.append(directories[at+24:at+24+n].decode("utf-16le") + "/")
            at = parent
        return "".join(reversed(parts))

    result = {}
    i = 0
    while i < fs:
        parent, _, relative, size, _, n = unpack_from("<IIQQII", entries, i)
        pos = base + start + relative
        if i + 32 + n > fs or pos + size > end:
            raise ValueError("Invalid RomFS file")
        name = directory(parent) + entries[i+32:i+32+n].decode("utf-16le")
        if name in result:
            raise ValueError(f"Duplicate RomFS entry {name}")
        result[name] = (pos, size)
        i += (32 + n + 3) & ~3
    return result


def read(stream, idx, path, length=0):
    """Read an indexed file, optionally only the first length bytes."""
    pos, size = idx[path]
    if length < 0:
        raise ValueError("Invalid length")
    return _bytes(stream, pos, min(length or size, size))


def garc_groups(data):
    """Yield one {subindex: bytes} per GARC entry, preserving empty folders."""
    def u32(at):
        return unpack_from("<I", data, at)[0]

    if data[:4] != b"CRAG" or u32(4) not in (28, 36):
        raise ValueError("Expected Gen VI/VII GARC")
    a = u32(4)
    b = a + u32(a + 4)
    base = u32(16)
    if data[a:a+4] != b"OTAF" or data[b:b+4] != b"BTAF" or data[base-12:base-8] != b"BMIF":
        raise ValueError("Invalid GARC index")
    count = unpack_from("<H", data, a + 8)[0]
    if a + 12 + 4 * count > b or base > len(data):
        raise ValueError("Truncated GARC")
    for i in range(count):
        at = b + 12 + u32(a + 12 + 4 * i)
        flags = u32(at)
        at += 4
        group = {}
        for bit in range(flags.bit_length()):
            if flags & (1 << bit):
                start, stop, length = unpack_from("<III", data, at)
                if at + 12 > base - 12 or start + length > stop or base + stop > len(data):
                    raise ValueError(f"Invalid GARC entry {i}")
                group[bit] = data[base+start:base+start+length]
                at += 12
        yield group


def garc(data):
    """Yield the first file in each GARC entry, or empty bytes if absent."""
    for group in garc_groups(data):
        yield next(iter(group.values()), b"")


def lz11(data):
    """Unpack an LZ11-compressed field or text member (one archive entry)."""
    if len(data) < 4 or data[0] != 0x11:
        raise ValueError("Expected an LZ11 member")
    size = int.from_bytes(data[1:4], "little")
    pos = 4
    if not size:
        size = int.from_bytes(data[4:8], "little")
        pos = 8
    if not 0 < size <= 0x1000000:
        raise ValueError("Unexpected field size")
    out = bytearray()
    while len(out) < size:
        if pos >= len(data):
            raise ValueError("Missing LZ11 flags")
        flags = data[pos]
        pos += 1
        for bit in range(7, -1, -1):
            if len(out) == size:
                break
            if pos >= len(data):
                raise ValueError("Truncated LZ11 member")
            if not flags & (1 << bit):
                out.append(data[pos])
                pos += 1
                continue
            mode = data[pos] >> 4
            width = (3, 4)[mode] if mode < 2 else 2
            if pos + width > len(data):
                raise ValueError("Truncated LZ11 reference")
            value = int.from_bytes(data[pos:pos+width], "big")
            pos += width
            distance = (value & 4095) + 1
            length = ((value >> 12) & 0xffff) + (0x111 if mode else 17) if mode < 2 else mode + 1
            if distance > len(out) or len(out) + length > size:
                raise ValueError("Invalid LZ11 reference")
            for _ in range(length):
                out.append(out[-distance])
    return bytes(out)
