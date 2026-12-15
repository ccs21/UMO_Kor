"""Build verified PC-only texture bundles without modifying original game data.

Android ETC/EAC/ASTC textures are re-encoded to formats Windows GPUs read directly:
DXT1 (BC1) for opaque textures and BC7 for textures with alpha. Both are block
compressed like the originals, so the cache stays close to the original data size.
The original texture data stream (.resS) is dropped from the rebuilt bundle once
nothing references it any more.
"""
import argparse
from concurrent.futures import ProcessPoolExecutor
import hashlib
import json
import multiprocessing
import os
import re
import sys
from pathlib import Path

import UnityPy
from inspect_bundle import decrypt_bundle

# Bumping this reconverts every cached bundle (old RGBA32 caches were ~4x larger).
CACHE_FORMAT = "unitypy-bc1-bc7-lz4-v2"
TEXTURE_RGBA32 = 4
TEXTURE_DXT1 = 10
TEXTURE_BC7 = 25


def long_path(path):
    """Windows paths over 260 characters need the extended-length prefix."""
    text = os.path.abspath(str(path))
    if os.name != "nt" or text.startswith("\\\\?\\"):
        return Path(text)
    if text.startswith("\\\\"):
        return Path("\\\\?\\UNC\\" + text[2:])
    return Path("\\\\?\\" + text)


def plain_path(path):
    text = str(path)
    if text.startswith("\\\\?\\UNC\\"):
        return Path("\\\\" + text[8:])
    if text.startswith("\\\\?\\"):
        return Path(text[4:])
    return Path(text)


def pc_texture_format(image):
    width, height = image.size
    if width % 4 or height % 4:
        return TEXTURE_RGBA32
    return TEXTURE_DXT1 if image.getextrema()[3][0] == 255 else TEXTURE_BC7


def file_sha256(path):
    digest = hashlib.sha256()
    with path.open("rb") as source:
        for block in iter(lambda: source.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def write_cache(path, payload):
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_suffix(path.suffix + ".tmp")
    temporary.write_text(json.dumps(payload, ensure_ascii=False, sort_keys=True) + "\n", encoding="utf-8")
    temporary.replace(path)


def current_cache(cache_path, output, source, master_sha):
    if not cache_path.exists():
        return None
    try:
        cache = json.loads(cache_path.read_text(encoding="utf-8"))
        if (cache.get("format") != CACHE_FORMAT or
                cache.get("master_sha256") != master_sha):
            return None
        source_stat = source.stat()
        if source_stat.st_size != cache.get("source_bytes"):
            return None
        refresh = False
        if source_stat.st_mtime_ns != cache.get("source_mtime_ns"):
            if file_sha256(source) != cache.get("source_sha256"):
                return None
            cache["source_mtime_ns"] = source_stat.st_mtime_ns
            refresh = True
        status = cache.get("result")
        if status == "not-needed":
            if output.exists():
                return None
            if refresh:
                write_cache(cache_path, cache)
            return "not-needed"
        if status != "converted" or not output.is_file():
            return None
        output_stat = output.stat()
        if output_stat.st_size != cache.get("output_bytes"):
            return None
        if output_stat.st_mtime_ns != cache.get("output_mtime_ns"):
            if file_sha256(output) != cache.get("output_sha256"):
                return None
            cache["output_mtime_ns"] = output_stat.st_mtime_ns
            refresh = True
        if refresh:
            write_cache(cache_path, cache)
        return "converted"
    except (OSError, ValueError, TypeError):
        return None


def prepare(path, data_root, master, master_sha=None, previous_status=None, previous_report_mtime_ns=0):
    relative = path.resolve().relative_to(data_root.resolve())
    if relative.parts[0] not in {"android", "dlc"}:
        raise ValueError("Only android and DLC bundle content is supported")
    # Some ly/sb/*.xab files are raw CRI AFS2 sound banks, not Unity bundles.
    # Never run image conversion or decryption on those audio containers.
    with path.open("rb") as source:
        if source.read(4) == b"AFS2":
            return {"file": relative.as_posix(), "status": "audio-not-needed"}
    cache_relative = relative
    if relative.parts[0] == "dlc" and relative.parts[1].startswith("_"):
        cache_relative = Path("dlc", relative.parts[1][1:], *relative.parts[2:])
    output = data_root / "WindowsCache" / cache_relative
    cache_path = output.with_suffix(output.suffix + ".cache.json")
    legacy_stamp = output.with_suffix(output.suffix + ".sha256")
    if master_sha is None:
        master_sha = file_sha256(master)
    cached_result = current_cache(cache_path, output, path, master_sha)
    if cached_result == "converted":
        # The game validates this decrypted-source stamp before using the cache.
        # Incremental metadata supplements it; it must never replace/delete it.
        if not legacy_stamp.exists():
            legacy_stamp.write_text(hashlib.sha256(decrypt_bundle(path, master)).hexdigest(), encoding="ascii")
        return {"file": relative.as_posix(), "status": "cached"}
    if cached_result is not None and relative.parts[0] != "dlc":
        return {"file": relative.as_posix(), "status": "cached"}
    source_stat = path.stat()
    source_sha = file_sha256(path)
    master_mtime_ns = master.stat().st_mtime_ns
    if (relative.parts[0] != "dlc" and previous_status == "not-needed" and not output.exists() and
            previous_report_mtime_ns >= max(source_stat.st_mtime_ns, master_mtime_ns)):
        write_cache(cache_path, {
            "format": CACHE_FORMAT,
            "source_sha256": source_sha,
            "source_bytes": source_stat.st_size,
            "source_mtime_ns": source_stat.st_mtime_ns,
            "master_sha256": master_sha,
            "result": "not-needed",
        })
        return {"file": relative.as_posix(), "status": "cached"}
    original = decrypt_bundle(path, master)
    legacy_digest = hashlib.sha256(original).hexdigest()
    env = UnityPy.load(original)
    changed = {}
    inlined = {}
    untouched = {}
    converted_streams = set()
    kept_streams = set()
    textures = []
    for asset in env.assets:
        for obj in asset.objects.values():
            key = (asset.name, obj.path_id)
            if obj.type.name == "Texture2D":
                texture = obj.read()
                stream = texture.m_StreamData.path.rsplit("/", 1)[-1] if texture.m_StreamData and texture.m_StreamData.path else ""
                textures.append((key, obj, texture, stream))
                # Android ETC/EAC/PVRTC/ASTC formats. Common desktop formats stay intact.
                if texture.m_TextureFormat >= 30:
                    decoded = texture.image.convert("RGBA")
                    target = pc_texture_format(decoded)
                    changed[key] = (texture.m_Name, decoded.size, target)
                    texture.set_image(decoded, target_format=target, mipmap_count=max(1, texture.m_MipCount or 1))
                    texture.save()
                    if stream:
                        converted_streams.add(stream)
                    continue
                if stream:
                    kept_streams.add(stream)
            untouched[key] = hashlib.sha256(obj.get_raw_data()).hexdigest()
    # The converted textures now carry their pixels inline. Desktop-format textures that
    # share the old .resS stream are inlined unchanged, so the stream (the original
    # mobile pixels) can be dropped instead of being shipped a second time.
    for key, obj, texture, stream in textures:
        if key in changed or not stream or stream not in converted_streams:
            continue
        data = texture.get_image_data()
        texture.image_data = data
        texture.m_CompleteImageSize = len(data)
        texture.m_StreamData.path = ""
        texture.m_StreamData.offset = 0
        texture.m_StreamData.size = 0
        texture.save()
        inlined[key] = hashlib.sha256(data).hexdigest()
        untouched.pop(key, None)
    if changed:
        others = [obj.get_raw_data() for asset in env.assets for obj in asset.objects.values()
                  if (asset.name, obj.path_id) not in changed and (asset.name, obj.path_id) not in inlined]
        for name in list(env.file.files):
            if name in converted_streams and not any(name.encode("utf-8") in raw for raw in others):
                del env.file.files[name]
    # DLC bone/animation bundles can use LZMA even without mobile textures.
    # Repack these too: the PC runtime converter accepts uncompressed/LZ4 blocks.
    if not changed and relative.parts[0] != "dlc":
        if output.exists():
            output.unlink()
        if legacy_stamp.exists():
            legacy_stamp.unlink()
        write_cache(cache_path, {
            "format": CACHE_FORMAT,
            "source_sha256": source_sha,
            "source_bytes": source_stat.st_size,
            "source_mtime_ns": source_stat.st_mtime_ns,
            "master_sha256": master_sha,
            "result": "not-needed",
        })
        return {"file": relative.as_posix(), "status": "not-needed"}
    rebuilt = env.file.save(packer="lz4")
    verified = UnityPy.load(rebuilt)
    seen = set()
    for asset in verified.assets:
        for obj in asset.objects.values():
            key = (asset.name, obj.path_id)
            seen.add(key)
            if key in changed:
                name, size, target = changed[key]
                texture = obj.read()
                assert texture.m_TextureFormat == target, name
                assert (texture.m_Width, texture.m_Height) == size, name
                assert texture.image.size == size, name
            elif key in inlined:
                texture = obj.read()
                assert hashlib.sha256(texture.get_image_data()).hexdigest() == inlined[key], key
            else:
                assert hashlib.sha256(obj.get_raw_data()).hexdigest() == untouched[key], key
    assert seen == set(changed) | set(inlined) | set(untouched)
    output.parent.mkdir(parents=True, exist_ok=True)
    temporary = output.with_suffix(output.suffix + ".tmp")
    temporary.write_bytes(rebuilt)
    temporary.replace(output)
    output_stat = output.stat()
    write_cache(cache_path, {
        "format": CACHE_FORMAT,
        "source_sha256": source_sha,
        "source_bytes": source_stat.st_size,
        "source_mtime_ns": source_stat.st_mtime_ns,
        "master_sha256": master_sha,
        "result": "converted",
        "output_bytes": len(rebuilt),
        "output_mtime_ns": output_stat.st_mtime_ns,
        "output_sha256": hashlib.sha256(rebuilt).hexdigest(),
    })
    legacy_stamp.write_text(legacy_digest, encoding="ascii")
    return {"file": relative.as_posix(), "status": "converted", "textures": [x[0] for x in changed.values()], "bytes": len(rebuilt)}


def prepare_job(job):
    path, data_root, master, master_sha, previous_status, previous_report_mtime_ns = job
    try:
        return prepare(path, data_root, master, master_sha, previous_status, previous_report_mtime_ns)
    except Exception as error:
        return {"file": str(path), "status": "error", "error": str(error)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    root = Path(__file__).resolve().parents[2]
    parser.add_argument("--data-root", type=Path, default=root / "Unity/Build/Windows/UMO_Kor/Data")
    parser.add_argument("--master", type=Path, default=root / "Data/RequestMaster.json")
    parser.add_argument("--runtime-log", type=Path, action="append", default=[])
    parser.add_argument("--all", action="store_true")
    parser.add_argument("--workers", type=int, choices=range(1, 9), default=1,
                        help="Parallel conversion processes (1-8); each writes a distinct cache path")
    parser.add_argument("--directory", type=Path, action="append", default=[],
                        help="Recursively include all .xab bundles in this directory")
    parser.add_argument("files", type=Path, nargs="*")
    args = parser.parse_args()
    args.data_root = long_path(args.data_root)
    args.master = long_path(args.master)
    paths = set(long_path(p).resolve() for p in args.files)
    for directory in args.directory:
        resolved = long_path(directory).resolve()
        resolved.relative_to((args.data_root / "android").resolve())
        if not resolved.is_dir():
            parser.error(f"Not a bundle directory: {directory}")
        paths.update(p.resolve() for p in resolved.rglob("*.xab"))
    if args.all:
        paths.update(p.resolve() for p in (args.data_root / "android").rglob("*.xab"))
        dlc_root = args.data_root / "dlc"
        if dlc_root.is_dir():
            paths.update(p.resolve() for p in dlc_root.rglob("*.xab"))
    for log in args.runtime_log:
        for match in re.finditer(r"\[UMO PC bundle\] (.+?\.xab) CABs=", log.read_text(encoding="utf-8-sig", errors="replace")):
            paths.add(long_path(match.group(1)).resolve())
    report = []
    failures = 0
    output = args.data_root / "WindowsCache"
    previous_statuses = {}
    previous_report_mtime_ns = 0
    previous_report = output / "last-report.json"
    if previous_report.is_file():
        try:
            previous_rows = json.loads(previous_report.read_text(encoding="utf-8"))
            if (isinstance(previous_rows, list) and
                    all(isinstance(row, dict) and row.get("status") != "error" for row in previous_rows)):
                previous_statuses = {row["file"]: row["status"] for row in previous_rows
                                     if isinstance(row, dict) and "file" in row and "status" in row}
                previous_report_mtime_ns = previous_report.stat().st_mtime_ns
        except (OSError, ValueError, TypeError):
            pass
    master_sha = file_sha256(args.master)
    jobs = []
    for path in sorted(paths):
        relative = path.resolve().relative_to(args.data_root.resolve()).as_posix()
        jobs.append((path, args.data_root, args.master, master_sha,
                     previous_statuses.get(relative), previous_report_mtime_ns))
    executor = ProcessPoolExecutor(max_workers=args.workers) if args.workers > 1 else None
    try:
        results = executor.map(prepare_job, jobs, chunksize=1) if executor else map(prepare_job, jobs)
        for index, result in enumerate(results, 1):
            failures += result["status"] == "error"
            report.append(result)
            print(f"{index}/{len(paths)} " + json.dumps(result, ensure_ascii=False), flush=True)
    finally:
        if executor:
            executor.shutdown(wait=True)
    output.mkdir(parents=True, exist_ok=True)
    (output / "last-report.json").write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Done: bundles={len(paths)} failures={failures}", flush=True)
    raise SystemExit(1 if failures else 0)


if __name__ == "__main__":
    # Needed when this runs as a frozen executable (launcher's texture converter).
    multiprocessing.freeze_support()
    for stream in (sys.stdout, sys.stderr):
        try:
            stream.reconfigure(encoding="utf-8", errors="replace")
        except (AttributeError, ValueError):
            pass
    main()
