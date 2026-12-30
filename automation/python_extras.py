"""SharedSetup optional Windows wheel layers. Only the embedded helper is executed."""
import base64
import hashlib
import importlib.metadata as md
import json
import os
import re
import site
import subprocess
import sys
import tempfile
from pathlib import Path

PROFILES = {"base": (14,), "comfy": (13, 14), "studio": (13, 14),
            "training": (14,), "voice": (12,), "musubi": (12,), "invoke": (12,)}
PROBES = {
    "orjson": "import orjson as m; assert m.loads(m.dumps([1])) == [1]",
    "msgspec": "import msgspec as m; assert m.json.decode(m.json.encode([1])) == [1]",
    "isal": "from isal import igzip as m; assert m.decompress(m.compress(b'x')) == b'x'",
    "zstandard": "import zstandard as m; assert m.ZstdDecompressor().decompress(m.ZstdCompressor().compress(b'x')) == b'x'",
    "rapidfuzz": "import rapidfuzz as m; assert m.fuzz.ratio('abc','abc') == 100",
}
HEX = r"[a-f0-9]{64}"
DIR = "SharedSetupPackages"
POINTER = "SharedSetup-Packages.pth"


def require(ok, message):
    if not ok:
        raise ValueError(message)


def validate(cat, floor=1):
    require(cat["format"] == 1 and type(cat["revision"]) is int and
            floor <= cat["revision"] <= 99999999, "Unsupported or stale catalog")
    require(cat["default"] == "3.14.11" and set(cat["profiles"]) == set(PROFILES),
            "Unexpected runtime or profiles")
    require(set(cat["packages"]) == set(PROBES), "Unreviewed package list")
    for role, choices in PROFILES.items():
        p = cat["profiles"][role]
        require(p["python"] == [f"3.{v}" for v in choices], "Unsupported Python")
        require(0 < len(set(p["extras"])) == len(p["extras"]) and
                set(p["extras"]) <= PROBES.keys(), "Invalid extras")
        for name in p["extras"]:
            pkg = cat["packages"][name]
            require(re.fullmatch(r"[0-9]{1,5}(\.[0-9]{1,5}){1,3}", pkg["pin"]), "Bad pin")
            for version in p["python"]:
                require(re.fullmatch(HEX, pkg["sha256"][version]), "Bad wheel hash")


def guard(path):
    for p in (path, *path.parents):
        require(not p.is_symlink() and not getattr(p, "is_junction", lambda: False)(), "Linked path refused")


def digest(folder):
    guard(folder)
    require(folder.is_dir(), "Missing layer")
    h = hashlib.sha256()
    for path in sorted(folder.rglob("*")):
        guard(path)
        if path.is_file() and "__pycache__" not in path.parts:
            h.update(path.relative_to(folder).as_posix().encode() + b"\0")
            with path.open("rb") as stream:
                h.update(hashlib.file_digest(stream, "sha256").digest())
    return h.hexdigest()


def installed(paths):
    result = {}
    for d in md.distributions(path=list(map(str, paths))):
        name = (d.name or "").lower().replace("_", "-")
        if name in PROBES:
            result.setdefault(name, d.version)
    return result


def snapshot(target, role):
    ptr = target / POINTER
    guard(ptr)
    guard(target / DIR)
    if not ptr.exists():
        return b"", "", "", 0
    data = ptr.read_bytes()
    lines = data.decode("ascii").splitlines()
    require(len(lines) in (1, 2), "Unknown pointer")
    match = re.fullmatch(r"# SharedSetup (\w+) ([0-9]{1,8}) (-|[a-f0-9]{64})", lines[0])
    require(match and match[1] == role, "Different profile or unknown pointer")
    active = ""
    if len(lines) == 2:
        require(re.fullmatch(DIR + "/" + HEX, lines[1]), "Invalid layer")
        active = lines[1].split("/")[1]
        require(digest(target / DIR / active) == active, "Active files changed")
    return data, active, match[3].replace("-", ""), int(match[2])


def switch(target, role, previous, new, revision):
    data, active, _, _ = snapshot(target, role)
    require(data == previous, "Selection changed. Check again.")
    if new:
        require(digest(target / DIR / new) == new, "Backup changed")
    body = f"# SharedSetup {role} {revision} {active or '-'}\n"
    if new:
        body += f"{DIR}/{new}\n"
    with tempfile.NamedTemporaryFile(dir=target, delete=False) as out:
        out.write(body.encode("ascii"))
    tmp = Path(out.name)
    try:
        os.replace(tmp, target / POINTER)
    finally:
        tmp.unlink(missing_ok=True)


def plan(target, role, cat, version, paths):
    data, active, backup, revision = snapshot(target, role)
    validate(cat, revision or 1)
    profile = cat["profiles"][role]
    require(version in profile["python"], "Runtime outside supported profile")
    owned = installed([p for p in paths if not Path(p).is_relative_to(target / DIR)])
    current = installed([target / DIR / active]) if active else {}
    wanted = {}
    rows = [f"Catalog r{cat['revision']} | {role} | Python {version}"]
    for name in profile["extras"]:
        pin = cat["packages"][name]["pin"]
        if name in owned:
            state = "HOST / protected" if owned[name] == pin else "HOST / different pin, preserved"
        else:
            wanted[name] = pin
            state = "OK" if current.get(name) == pin else ("UPDATE" if name in current else "ADD")
        rows.append(f"{name:12} {owned.get(name, current.get(name, '-')):12} pin {pin:10} {state}")
    for name in current.keys() - wanted.keys():
        rows.append(f"{name}: detach SharedSetup copy")
    rows.append("Rollback: " + ("ready" if data and (backup or active) else "none"))
    return data, current, wanted, rows


def provision(folder, wanted, cat, version):
    if not wanted:
        return
    requirements = folder.parent / "pins.txt"
    requirements.write_text("".join(
        f"{n}=={v} --hash=sha256:{cat['packages'][n]['sha256'][version]}\n"
        for n, v in wanted.items()), encoding="ascii")
    env = {k: v for k, v in os.environ.items() if not k.startswith(("PIP_", "PYTHON"))}
    env["PIP_CONFIG_FILE"] = os.devnull
    cmd = [sys.executable, "-I", "-B", "-m", "pip", "--isolated", "--disable-pip-version-check",
           "--no-input", "install", "--no-compile", "--no-deps", "--only-binary=:all:",
           "--require-hashes", "--index-url", "https://pypi.org/simple", "--target",
           str(folder), "-r", str(requirements)]
    proc = subprocess.run(cmd, env=env, capture_output=True, check=False, timeout=180)
    if proc.returncode:
        require(b"No module named pip" in proc.stderr, "Wheel verification or download failed")
        # Reuse an existing Windows pip without installing it into the host.
        provider = Path(os.environ["ProgramFiles"]) / "Python314" / "python.exe"
        guard(provider)
        require(provider.is_file() and provider != Path(sys.executable),
                "Missing host pip and no standard Windows Python 3.14 installer")
        fallback = [str(provider), "-I", "-B", "-m", "pip", "--isolated",
                    "--python", sys.executable] + cmd[6:]
        proc = subprocess.run(fallback, env=env, capture_output=True, check=False, timeout=180)
        require(proc.returncode == 0, "External pip could not prepare verified wheels")
    require(installed([folder]) == wanted, "Wheel metadata mismatch")
    require(not any(folder.glob("*.pth")), "Unexpected startup hook")
    smoke(folder, wanted)


def smoke(folder, names):
    code = "import sys,pathlib\nsys.path.insert(0,sys.argv[1])\n"
    for name in names:
        code += PROBES[name] + "\nassert pathlib.Path(m.__file__).is_relative_to(sys.argv[1])\n"
    subprocess.run([sys.executable, "-I", "-B", "-S", "-c", code, str(folder)],
                   check=True, timeout=45, capture_output=True)


def change(target, role, cat, version, paths, undo=False):
    guard(target)
    target.mkdir(parents=True, exist_ok=True)
    guard(target / DIR)
    root = target / DIR
    root.mkdir(exist_ok=True)
    # Exclusive Windows writer handle, released even after a crash.
    import msvcrt
    guard(root / ".lock")
    with (root / ".lock").open("a+b") as lock:
        msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
        if undo:
            data, active, backup, rev = snapshot(target, role)
            require(data and (backup or active), "No previous state")
            if backup:
                require(digest(root / backup) == backup, "Backup changed")
                smoke(root / backup, installed([root / backup]))
            switch(target, role, data, backup, rev)
            print("Previous layer restored. Restart the host.")
            return
        data, current, wanted, rows = plan(target, role, cat, version, paths)
        if current == wanted:
            print("No changes.")
            return
        with tempfile.TemporaryDirectory(dir=root) as work:
            folder = Path(work) / "stage"
            new = ""
            if wanted:
                provision(folder, wanted, cat, version)
                new = digest(folder)
                if not (root / new).exists():
                    folder.rename(root / new)
            require(plan(target, role, cat, version, paths) == (data, current, wanted, rows),
                    "Host changed. Check again.")
            switch(target, role, data, new, cat["revision"])
        print("Verified layer activated. Restart the host.")


def main():
    action, role, payload, expected = sys.argv[1:]
    require(sys.platform == "win32" and sys.maxsize > 2**32 and
            sys.implementation.name == "cpython" and "t" not in getattr(sys, "abiflags", ""),
            "Windows x64 CPython required")
    require(role in PROFILES and action in ("check", "apply", "undo"), "Unknown operation")
    ver = f"3.{sys.version_info.minor}"
    is_base = sys.prefix == sys.base_prefix
    require(is_base == (role == "base"), "Choose the app environment or Windows Python")
    if is_base:
        require(sys.version_info[:3] == (3, 14, 11) and site.ENABLE_USER_SITE, "Select Windows Python 3.14.11 with user site enabled")
    target = Path(site.getusersitepackages()) if is_base else Path(sys.prefix) / "Lib" / "site-packages"
    paths = [Path(p) for p in sys.path if p] + [target]
    if action == "undo":
        change(target, role, None, ver, paths, True)
        return
    if not is_base:
        markers = {"comfy": {"comfyui-frontend-package", "comfyui-workflow-templates"},
                   "studio": {"unsloth", "unsloth-zoo", "unsloth-studio"},
                   "training": {"unsloth", "unsloth-zoo"}, "voice": {"pipecat-ai"},
                   "musubi": {"musubi-tuner"}, "invoke": {"invokeai"}}
        names = {(d.name or "").lower().replace("_", "-") for d in md.distributions(path=[str(target)])}
        if role == "training":
            require("unsloth-studio-i8gemm" not in names and target.parents[1].name != "unsloth_studio",
                    "Choose the Studio profile")
        if role == "studio":
            require("unsloth-studio-i8gemm" in names or target.parents[1].name == "unsloth_studio",
                    "Choose the training profile")
        require(names & markers[role], "Install and initialize the selected host first")
    cat = json.loads(base64.b64decode(payload, validate=True))
    data, _, _, rows = plan(target, role, cat, ver, paths)
    token = hashlib.sha256(payload.encode() + data + str(target).encode() + str(rows).encode()).hexdigest()
    if action == "check":
        print("\n".join(rows))
        print("PLAN=" + token)
    else:
        require(token == expected, "Plan changed. Check again.")
        change(target, role, cat, ver, paths)


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, RuntimeError, TypeError, KeyError, subprocess.SubprocessError) as error:
        print("STOP:", str(error)[:400])
        sys.exit(1)
