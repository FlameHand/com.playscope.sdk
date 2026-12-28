#!/usr/bin/env python3
"""Pack the R8 keep rules into Plugins/Android/playscope-keep-rules.aar.

Gradle applies the proguard.txt of an .aar to the app that includes it, so a
game gets the rules without any setup. --check fails when the committed .aar
does not match its source.
"""
import io
import sys
import zipfile

RULES = "Plugins/Android/native_src/keep_rules/proguard.txt"
AAR = "Plugins/Android/playscope-keep-rules.aar"

MANIFEST = """<?xml version="1.0" encoding="utf-8"?>
<manifest xmlns:android="http://schemas.android.com/apk/res/android"
    package="com.playscope.sdk.keeprules" />
"""


def pack(entries: list) -> bytes:
    # Stored entries with a fixed date and system: the bytes are the same on every machine.
    buffer = io.BytesIO()
    with zipfile.ZipFile(buffer, "w", zipfile.ZIP_STORED) as archive:
        for name, content in entries:
            info = zipfile.ZipInfo(name, date_time=(1980, 1, 1, 0, 0, 0))
            info.create_system = 3
            info.external_attr = 0o644 << 16
            archive.writestr(info, content)
    return buffer.getvalue()


def build() -> bytes:
    with open(RULES, encoding="utf-8") as f:
        rules = f.read()
    classes = pack([("META-INF/MANIFEST.MF", b"Manifest-Version: 1.0\r\n\r\n")])
    return pack([
        ("AndroidManifest.xml", MANIFEST.encode("utf-8")),
        ("classes.jar", classes),
        ("proguard.txt", rules.encode("utf-8")),
        ("R.txt", b""),
    ])


def main() -> int:
    expected = build()
    if "--check" in sys.argv[1:]:
        with open(AAR, "rb") as f:
            if f.read() == expected:
                print("ok", AAR)
                return 0
        print(f"::error::{AAR} does not match {RULES}: run gen_keep_rules_aar.py and commit the result")
        return 1
    with open(AAR, "wb") as f:
        f.write(expected)
    print("wrote", AAR)
    return 0


if __name__ == "__main__":
    sys.exit(main())
