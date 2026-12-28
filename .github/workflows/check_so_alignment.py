#!/usr/bin/env python3
"""Fail when a 64-bit libplayscope_crash.so cannot load on 16 KB memory pages."""
import struct
import sys

LIBS = [
    "Plugins/Android/libs/arm64-v8a/libplayscope_crash.so",
    "Plugins/Android/libs/x86_64/libplayscope_crash.so",
]
PAGE_SIZE = 16 * 1024
PT_LOAD = 1


def load_alignments(path: str) -> list:
    with open(path, "rb") as f:
        data = f.read()
    if data[:5] != b"\x7fELF\x02":
        raise ValueError(f"{path} is not a 64-bit ELF file")
    table, = struct.unpack_from("<Q", data, 32)
    entry_size, count = struct.unpack_from("<HH", data, 54)
    alignments = []
    for i in range(count):
        header = table + i * entry_size
        if struct.unpack_from("<I", data, header)[0] == PT_LOAD:
            alignments.append(struct.unpack_from("<Q", data, header + 48)[0])
    if not alignments:
        raise ValueError(f"{path} has no load segments")
    return alignments


def main() -> int:
    failed = False
    for path in LIBS:
        smallest = min(load_alignments(path))
        if smallest < PAGE_SIZE:
            print(f"::error::{path}: load segment aligned to {smallest:#x}, needs {PAGE_SIZE:#x}")
            failed = True
        else:
            print("ok", path, hex(smallest))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
