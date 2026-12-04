"""Verify every embedded Korean image and its manifest in a PC assets file or APK."""
import argparse
import hashlib
import json
import re
from pathlib import Path
from zipfile import ZipFile

import UnityPy


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('build', type=Path)
    args = parser.parse_args()
    root = Path(__file__).resolve().parents[2]
    manifest = (root / 'Localization/ImageOverrides/manifest.json').read_bytes()
    expected = {e['resourceId']: e['translatedPngSha256']
                for e in json.loads(manifest)['images']}
    found = set()
    manifest_found = False

    def inspect(env):
        nonlocal manifest_found
        for obj in env.objects:
            if obj.type.name != 'TextAsset':
                continue
            data = obj.read()
            if data.m_Name not in expected and data.m_Name != 'manifest':
                continue
            content = data.m_Script
            if isinstance(content, str):
                content = content.encode('utf8', 'surrogateescape')
            if data.m_Name == 'manifest':
                if content == manifest:
                    manifest_found = True
            else:
                if hashlib.sha256(content).hexdigest() != expected[data.m_Name]:
                    raise ValueError('Embedded PNG hash mismatch: ' + data.m_Name)
                found.add(data.m_Name)

    if args.build.suffix.lower() == '.apk':
        with ZipFile(args.build) as archive:
            for name in archive.namelist():
                leaf = name.rsplit('/', 1)[-1]
                if name.startswith('assets/bin/Data/') and (
                        name.endswith(('.assets', '.unity3d')) or
                        re.fullmatch(r'[0-9a-fA-F]{32}', leaf)):
                    inspect(UnityPy.load(archive.read(name)))
    else:
        inspect(UnityPy.load(str(args.build)))
    if not manifest_found or found != set(expected):
        raise ValueError(f'Incomplete resources: manifest={manifest_found}, '
                         f'images={len(found)}/{len(expected)}')
    print(f'PASS: embedded manifest and all {len(found)} Korean image hashes match source')


if __name__ == '__main__':
    main()
