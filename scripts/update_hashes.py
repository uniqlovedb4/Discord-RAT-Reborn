#!/usr/bin/env python3
"""Print the C# hash table for the vendored plugin assemblies.

Run this after replacing any DLL under "Discord rat/Resources/". It prints a
ready-to-paste dictionary body for dll_hash_holder in Discord rat/Program.cs.
It never edits Program.cs: the paste is deliberate, so a wrong file cannot
silently rewrite the guard.

Usage:
    python scripts/update_hashes.py [--resources DIR]

Exit codes:
    0  every plugin present and hashed
    1  at least one expected plugin is missing
"""

import argparse
import hashlib
import os
import sys

# Key in dll_hash_holder -> (file name on disk, embedded resource name).
PLUGINS = [
    ("password", "PasswordStealer.dll", "Plugin.PasswordStealer"),
    ("rootkit", "rootkit.dll", "Plugin.rootkit"),
    ("unrootkit", "unrootkit.dll", "Plugin.unrootkit"),
    ("webcam", "Webcam.dll", "Plugin.Webcam"),
    ("token", "Token grabber.dll", "Plugin.TokenGrabber"),
]


def sha256_of(path):
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest().upper()


def main():
    default_dir = os.path.join(
        os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
        "Discord rat",
        "Resources",
    )
    parser = argparse.ArgumentParser(description="Regenerate dll_hash_holder values.")
    parser.add_argument("--resources", default=default_dir, help="directory holding the plugin DLLs")
    args = parser.parse_args()

    if not os.path.isdir(args.resources):
        print("resources directory not found: %s" % args.resources, file=sys.stderr)
        return 1

    missing = []
    print("public static Dictionary<string, string> dll_hash_holder = new Dictionary<string, string> {")
    for key, filename, resource in PLUGINS:
        path = os.path.join(args.resources, filename)
        if not os.path.isfile(path):
            missing.append(filename)
            print("    // MISSING: %s (%s)" % (filename, resource))
            continue
        print('    { "%s", "%s" },' % (key, sha256_of(path)))
    print("};")

    print()
    print("// sizes and resources, for AUDIT.md")
    for key, filename, resource in PLUGINS:
        path = os.path.join(args.resources, filename)
        if os.path.isfile(path):
            print("%-10s %-22s %-24s %d" % (key, filename, resource, os.path.getsize(path)))

    if missing:
        print()
        print("missing plugins: %s" % ", ".join(missing), file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
