"""Package only redistributable patch files. No game resources needed."""
import hashlib
import json
from pathlib import Path
import zipfile

ROOT = Path(__file__).resolve().parent
VERSION = json.loads((ROOT / 'patch-data.json').read_text(encoding='utf-8'))['version']
NAME = 'Hulk2008-LeftHeelFix-' + VERSION
FILES = ('PortablePatch.cs', 'patch-data.json', 'portable-patch.ps1', '使用.txt', '补丁工具.cmd')
OUT = ROOT / 'dist'
OUT.mkdir(exist_ok=True)
archive = OUT / (NAME + '.zip')
with zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    for name in FILES:
        # Stable timestamps make release/source rebuilds byte-reproducible.
        info = zipfile.ZipInfo(NAME + '/' + name, (2026, 12, 2, 0, 0, 0))
        info.compress_type = zipfile.ZIP_DEFLATED
        info.external_attr = 0o100644 << 16
        z.writestr(info, (ROOT / name).read_bytes(), compresslevel=9)
print(archive)
print('SHA256 ' + hashlib.sha256(archive.read_bytes()).hexdigest())
