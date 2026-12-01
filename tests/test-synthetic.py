"""Windows PowerShell integration tests against isolated synthetic archives."""
import base64
import sys
import shutil
import hashlib
import json
from pathlib import Path
import struct
import subprocess
import uuid
import zipfile

ROOT = Path(__file__).resolve().parents[1]
MOD = ROOT
subprocess.run([sys.executable, str(ROOT / 'build.py')], check=True)
TEST = MOD / 'temp' / ('heel-portable-test-' + uuid.uuid4().hex[:12])
TEST.mkdir(parents=True)
PACKAGE = ROOT / 'dist' / 'Hulk2008-LeftHeelFix-1.0.1'
with zipfile.ZipFile(PACKAGE.parent / (PACKAGE.name + '.zip')) as z:
    assert z.testzip() is None
    z.extractall(TEST / 'extracted')
SCRIPT = TEST / 'extracted' / PACKAGE.name / 'portable-patch.ps1'
# Completely generated model bytes. Only byte deltas/names come from the patch.
# The real model corpus is intentionally not distributed.
definition = json.loads((ROOT / 'patch-data.json').read_text(encoding='utf-8'))
models = []
for model in definition['models']:
    length = max(e['offset'] + len(base64.b64decode(e['before'])) for e in model['edits']) + 64
    raw = bytearray((i * 37 + 11) % 256 for i in range(length))
    for edit in model['edits']:
        before = base64.b64decode(edit['before'])
        raw[edit['offset']:edit['offset']+len(before)] = before
    fixed = bytearray(raw)
    for edit in model['edits']:
        after = base64.b64decode(edit['after'])
        fixed[edit['offset']:edit['offset']+len(after)] = after
    model['originalSha256'] = hashlib.sha256(raw).hexdigest()
    model['fixedSha256'] = hashlib.sha256(fixed).hexdigest()
    models.append((model['name'], int(model['id'], 16), bytes(raw)))
(SCRIPT.parent / 'patch-data.json').write_text(json.dumps(definition), encoding='utf-8')

def arc(rows):
    data = bytearray(b'\0' * 4)
    entries = []
    for name, rid, payload in rows:
        entries.append((name, rid, len(data), len(payload)))
        data.extend(payload)
    struct.pack_into('<I', data, 0, len(data))
    data.extend(struct.pack('<I', len(entries)))
    for name, rid, offset, length in entries:
        data.extend(struct.pack('<III', rid, offset, length) + name.encode() + b'\0' + b'\0' * 8)
    return bytes(data)

def create(name):
    game = TEST / name
    (game / 'data').mkdir(parents=True)
    (game / 'Hulk.exe').write_bytes(b'isolated-test-not-executable')
    (game / 'data/MODELS.ARC').write_bytes(arc(models))
    rows = [('fixture_' + n, rid, b'prefixModels\0' + struct.pack('<I', 1) + struct.pack('<IQ', rid, len(raw)) + raw + b'suffix') for n, rid, raw in models]
    rows.append(('unrelated_added_dataset', 123, b'Models\0' + struct.pack('<I', 0) + b'non-target-mod-data'))
    (game / 'data/DATASETS.ARC').write_bytes(arc(rows))
    return game

def win(path):
    if sys.platform == 'win32':
        return str(path)
    return subprocess.check_output(['wslpath', '-w', str(path.resolve())], text=True).strip()

results = []
def run(action, game, ok=True):
    proc = subprocess.run(['powershell.exe', '-NoLogo', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', win(SCRIPT), '-Action', action, '-GameDir', win(game)], capture_output=True, text=True, errors='replace')
    if (proc.returncode == 0) != ok:
        raise AssertionError(f'{action}: exit {proc.returncode}\n{proc.stdout}\n{proc.stderr}')
    results.append(dict(action=action, folder=game.name, exit=proc.returncode, output=proc.stdout.strip()))
    return proc.stdout

def contents(game):
    return {n: (game / 'data' / n).read_bytes() for n in ('MODELS.ARC', 'DATASETS.ARC')}

game = create('Game With Spaces 测试')
original = contents(game)
assert run('status', game).count('ORIGINAL') == 4
assert contents(game) == original
# Exercise the exact shipped source, including process enumeration. The host's
# zero-thread/zero-handle residue must no longer require a source bypass.
assert (SCRIPT.parent / 'PortablePatch.cs').read_bytes() == (ROOT / 'PortablePatch.cs').read_bytes()
assert 'SUCCESS: install' in run('install', game)
fixed = contents(game)
assert fixed != original
assert run('status', game).count('FIXED') == 4
assert 'Nothing to change' in run('install', game)
assert contents(game) == fixed
assert 'SUCCESS: restore' in run('restore', game)
assert contents(game) == original
assert 'Nothing to change' in run('restore', game)
backups = list((game / 'HulkLeftHeelPatch-Backups').iterdir())
assert len(backups) == 2
for name in original:
    assert sorted(hashlib.sha256((b / (name + '.bak')).read_bytes()).hexdigest() for b in backups) == sorted(hashlib.sha256(v[name]).hexdigest() for v in (original, fixed))
# Unknown standalone models fail before any archive write.
bad = create('unknown-model')
p = bad / 'data/MODELS.ARC'
b = bytearray(p.read_bytes()); b[100] ^= 1; p.write_bytes(b)
before = contents(bad)
run('install', bad, False)
assert contents(bad) == before and not (bad / 'HulkLeftHeelPatch-Backups').exists()
# An incompatible embedded model must not partially patch the validated standalone archive.
bad = create('unknown-embedded')
p = bad / 'data/DATASETS.ARC'
b = bytearray(p.read_bytes()); b[100] ^= 1; p.write_bytes(b)
before = contents(bad)
run('install', bad, False)
assert contents(bad) == before and not (bad / 'HulkLeftHeelPatch-Backups').exists()
# A missing archive is refused without writing the first archive.
bad = create('missing-archive')
# Keep the fixture file rather than delete it.
p = bad / 'data/DATASETS.ARC'; target = bad / 'data/DATASETS.ARC.saved'
assert target.parent == p.parent and target.name == 'DATASETS.ARC.saved'
p.rename(target)
before = (bad / 'data/MODELS.ARC').read_bytes()
run('install', bad, False)
assert (bad / 'data/MODELS.ARC').read_bytes() == before
subprocess.run(['powershell.exe', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', win(ROOT / 'tests/test-guards.ps1'), '-Fixture', win(TEST), '-Package', win(SCRIPT.parent)], check=True)
(TEST / 'test-results.json').write_text(json.dumps(dict(status='PASS', checks=results, assertions=['round-trip byte identity', 'idempotent install/restore', 'read-only status', 'complete pre-operation backups', 'unknown standalone refusal', 'unknown embedded refusal with no partial writes', 'missing archive refusal', 'extra non-target dataset preserved', 'spaces and Chinese path', 'extracted ZIP execution']), ensure_ascii=False, indent=2), encoding='utf-8')
print(json.dumps(dict(status='PASS', cases=len(results), report=str(TEST / 'test-results.json')), ensure_ascii=False))
