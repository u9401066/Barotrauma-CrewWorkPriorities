"""Identify the reviewed Neurotrauma CS package using local files only.

The Windows server assembly is read as bytes and never loaded. These hashes
detect changes to the reviewed inputs. They do not authenticate a download.
"""
from hashlib import sha256
from pathlib import Path
from typing import List
import xml.etree.ElementTree as ET

PACKAGE = "3744761298"
VERSION = "2.1.2"
INCISIONS = "XML/Afflictions/Surgical.xml"
TOOLS = "XML/Items/SurgicalEquipment.xml"
EQUIPMENT = "XML/Items/OtherEquipment.xml"
SERVER = "bin/Server/Windows/Neurotrauma.dll"
REVIEWED = {
    INCISIONS: "0805b63062bd02d6f037d7cc01bc8e63b0bff2603d66f5a3bfba0906c1ee51f6",
    TOOLS: "acc4be6537a52bf1684b5eaf277e38ea1388ea0865aa59d913753eacdf9e6e18",
    EQUIPMENT: "ad5a53e0cc1a090cfe9fbeb68bd5fafaaacb1c820f0665fa365b671f8dc7b01f",
    SERVER: "00417f86942866da262bc4e454b31df94cfccb63d67c4d388da65416184c647a",
}


def _data(root: Path, relative: str) -> bytes:
    path = (root / relative).resolve(strict=True)
    if root not in path.parents or not path.is_file():
        raise ValueError("expected a local package file: " + relative)
    limit = (64 if relative == SERVER else 4) * 1024 * 1024
    with path.open("rb") as f:
        data = f.read(limit + 1)
    if not data or len(data) > limit:
        raise ValueError("empty or oversized input: " + relative)
    return data


def _xml(data: bytes):
    text = data.decode("utf-8-sig")
    if "<!DOCTYPE" in text.upper():
        raise ValueError("DTD not supported")
    return ET.fromstring(text)


def verify_install(root: Path) -> List[str]:
    """Return all known mismatches. Never rewrite a package or refresh pins."""
    errors = []
    try:
        root = Path(root).resolve(strict=True)
        manifest = _xml(_data(root, "filelist.xml"))
    except (OSError, RuntimeError, ValueError, ET.ParseError) as e:
        return ["filelist.xml: " + str(e)]
    if manifest.tag != "contentpackage" or manifest.get("steamworkshopid") != PACKAGE:
        errors.append("filelist.xml: expected the installed Neurotrauma CS package " + PACKAGE)
    if manifest.get("modversion") != VERSION:
        errors.append("filelist.xml: reviewed version is " + VERSION)
    for name, digest in REVIEWED.items():
        if name != SERVER:
            tag = "Afflictions" if name == INCISIONS else "Item"
            matches = [e for e in manifest if e.get("file", "").replace("\\", "/") == "%ModDir%/" + name]
            if len(matches) != 1 or matches[0].tag != tag:
                errors.append("filelist.xml: expected one active " + tag + " entry for " + name)
        try:
            data = _data(root, name)
        except (OSError, RuntimeError, ValueError) as e:
            errors.append(name + ": " + str(e))
            continue
        if sha256(data).hexdigest() != digest:
            errors.append(name + ": differs from the reviewed NT CS " + VERSION + " file, recheck this source")
    return errors
