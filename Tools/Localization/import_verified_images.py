"""Import an offline-reviewed image ledger without replacing existing user overrides."""
import argparse
import hashlib
import json
import shutil
from collections import defaultdict
from pathlib import Path
from PIL import Image

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--review-root', type=Path, required=True)
    parser.add_argument('--extraction', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    repo = Path(__file__).resolve().parents[2]
    reviewed = args.review_root / 'repaired-v2'
    records = json.loads((reviewed / 'verified-manifest.json').read_text(encoding='utf8'))
    jobs = json.loads((args.review_root / 'audit/전체작업대장.json').read_text(encoding='utf8'))
    accepted = json.loads((reviewed / 'accepted-assets.json').read_text(encoding='utf8'))
    bybase = {p: j for j in jobs for p in j['base_paths']}
    owners = {}
    for item in accepted:
        job = bybase[item['base']]
        for kind in ['base', 'mask']:
            if item.get(kind):
                owners[item.get('candidate_'+kind, item[kind])] = (job, kind)
    sources = defaultdict(list)
    for line in (args.extraction / 'Manifests/images.jsonl').open(encoding='utf8'):
        row = json.loads(line)
        sources[row['decoded_rgba_sha256']].append(row)
    aliases = defaultdict(list)
    for job in jobs:
        for alias in job.get('project_source_aliases', []):
            aliases[alias['hash']].append((alias['name'], alias['source']))
            if alias.get('mask_source'):
                aliases[alias['mask_hash']].append((Path(alias['mask_source']).stem, alias['mask_source']))
    payload = json.loads((repo / 'Localization/ImageOverrides/manifest.json').read_text(encoding='utf8'))
    entries = payload['images']
    planned = {}
    runtime = {}
    direct = []
    def register(entry, source):
        keys = [('builtin' if entry['builtIn'] else b.lower(), entry['textureName'], entry['width'], entry['height']) for b in ([''] if entry['builtIn'] else entry['bundles'])]
        for key in keys:
            old = runtime.get(key)
            if old and old != entry['translatedPngSha256']:
                raise ValueError('Conflicting runtime target: ' + str(key) + ' candidate=' + str(source) + ' existing=' + str([(e['file'], e['translatedPngSha256']) for e in entries if e['translatedPngSha256'] == old]))
            runtime[key] = entry['translatedPngSha256']
        planned[entry['file']] = source
    for e in entries:
        source = repo / 'Localization/ImageOverrides/PC' / e['file']
        assert sha(source) == e['translatedPngSha256'], e['file']
        register(e, source)
    existing_files = {e['file']: e for e in entries}
    for record in records:
        candidate = reviewed / record['path']
        assert record['visual_status'] == 'offline-verified'
        assert sha(candidate) == record['sha256'], str(candidate)
        with Image.open(candidate) as im:
            assert list(im.size) == record['dimensions']
            if hashlib.sha256(im.convert('RGBA').tobytes()).hexdigest() == record['source_pixel_sha256']:
                continue  # Unchanged external masks need no runtime replacement.
        job, kind = owners[record['path']]
        targets = defaultdict(set)
        rows = [row for row in sources.get(record['source_pixel_sha256'], []) if row['all_images_path'] in job[kind+'_paths']]
        for row in rows:
            targets[(row['texture_name'], False)].add(row['bundle'])
        project_targets = []
        for alias in job.get('project_source_aliases', []):
            path = alias['source'] if kind == 'base' else alias.get('mask_source')
            if path:
                project_targets.append((alias['name'] if kind == 'base' else Path(path).stem, path))
        for name, path in project_targets:
            if '/Plugins/Android/' in path:
                direct.append({'source': str(candidate), 'destination': str(repo.parent / path), 'sha256': record['sha256']})
            else:
                targets[(name, True)]
        assert targets or any(x['source'] == str(candidate) for x in direct), record['source_path']
        for (name, builtin), bundles in targets.items():
            w, h = record['dimensions']
            identity = job['job_id'] + kind + name + str(builtin)
            rid = 'reviewed_' + hashlib.sha256(identity.encode()).hexdigest()[:24]
            filename = rid + '.png'
            entry = dict(file=filename, resourceId=rid, textureName=name, width=w, height=h,
                         builtIn=builtin, bundles=sorted(bundles), translatedPngSha256=record['sha256'],
                         matchStrategy='reviewed-source-pixels-and-bundle', sourcePixelSha256=record['source_pixel_sha256'])
            if filename in existing_files:
                assert existing_files[filename] == entry, filename
                continue
            register(entry, candidate)
            entries.append(entry)
            existing_files[filename] = entry
    args.output.mkdir(parents=True, exist_ok=True)
    folder = args.output / 'PC'
    folder.mkdir(exist_ok=True)
    for name, source in planned.items():
        shutil.copy2(source, folder / name)
    (args.output / 'manifest.json').write_text(json.dumps(payload, ensure_ascii=False, indent=2)+'\n', encoding='utf8')
    (args.output / 'direct-project-images.json').write_text(json.dumps(direct, ensure_ascii=False, indent=2), encoding='utf8')
    print(json.dumps(dict(entries=len(entries), files=len(planned), reviewed_files=len(records), direct_project_images=len(direct))))

if __name__ == '__main__':
    main()
