"""Verify the explicit source inventory, version, release contracts and archive layout.
The Windows PowerShell build and PE/signature verification still require Windows."""
from pathlib import Path
import re
import tempfile
import zipfile

root = Path(__file__).resolve().parents[1]
items = [p for p in (root/'RELEASE_SOURCE_FILES.txt').read_text().splitlines() if p and not p.startswith('#')]
assert len(items) == len(set(items)) and len(items) > 100
safe = re.compile(r'^[A-Za-z0-9_-]+(?:[.][A-Za-z0-9_-]+)*(?:/[A-Za-z0-9_-]+(?:[.][A-Za-z0-9_-]+)*)*$')
for name in items:
    assert safe.fullmatch(name), name
    assert Path(name).suffix.lower() not in {'.exe','.dll','.wav','.zip','.pfx','.p12','.cer','.key','.pem','.obj','.pdb'}, name
    assert (root/name).is_file(), name
    assert not (root/name).is_symlink(), name
required = {str(p.relative_to(root)).replace('\\','/') for p in root.glob('Source/*') if p.is_file() and p.suffix.lower() in {'.cs','.ico','.txt','.html','.manifest','.cmd'}}
required |= {str(p.relative_to(root)).replace('\\','/') for p in root.glob('Effects_Addon/*/*') if p.is_file() and p.suffix.lower() in {'.cpp','.h'}}
required |= {str(p.relative_to(root)).replace('\\','/') for p in root.glob('Limiter_Addon/Source/*') if p.is_file()}
required |= {'LICENSE','LICENSE_NOTICE.txt','PRIVACY.txt','DISCLAIMER.txt','THIRD_PARTY_NOTICES.txt','GPL-2.0-COPYING.txt',
             'README.md','README_PORTABLE.txt','RELEASE_NOTES.md','RELEASE_SOURCE_FILES.txt','RELEASE_CHECKLIST.md',
             'Build_Release.ps1','Build_Release.cmd','Build_Native_MSVC.cmd','Effects_Addon/COPYING','Effects_Addon/README.md',
             'Limiter_Addon/COPYING','Limiter_Addon/README.md','Tests/verify_standalone_package.py'}
assert required <= set(items), required-set(items)
assert 'AssemblyVersion("1.0.0.0")' in (root/'Source/AssemblyInfo.cs').read_text()
assert 'AssemblyFileVersion("1.0.0.0")' in (root/'Source/AssemblyInfo.cs').read_text()
assert 'version="1.0.0.0"' in (root/'Source/SBAB.manifest').read_text()
assert 'SB Audio Buff | 1.0.0' in (root/'Source/Program.cs').read_text()
assert 'SBAB.SoundbarPreview' in (root/'Source/Program.cs').read_text()
assert 'asInvoker' in (root/'Source/SBAB.manifest').read_text()
assert 'SBAB 1.0.0' in (root/'README_PORTABLE.txt').read_text() or 'SB AUDIO BUFF 1.0.0' in (root/'README_PORTABLE.txt').read_text()
url = 'https://sb-ssd-temps.proboards.com/thread/12/sb-audio-buff-privacy-policy'
for file in ('PRIVACY.txt','LICENSE_NOTICE.txt','README.md','README_PORTABLE.txt','RELEASE_NOTES.md','Source/AboutWindow.cs','Source/UserGuide.txt'):
    assert url in (root/file).read_text(), file
build = (root/'Build_Release.ps1').read_text()
for marker in ("$Version = '1.0.0'", 'RELEASE_SOURCE_FILES.txt', 'Make-Zip $snapshot $sourceZip', 'Get-FileHash', 'Compare-Object $expected $actual',
    'Effects_Addon/Legacy_Source/Plugin.cpp', 'Effects_Addon/Source/Plugin.cpp', 'Limiter_Addon/Source/Plugin.cpp', 'Source\\Build.cmd',
    'SBABSpace.dll', 'SBABSpace19.dll', 'SBABLimiter08.dll', 'Assert-FreshBinary', 'Get-AuthenticodeSignature',
    'CertificateThumbprint', 'TimeStamperCertificate', 'Portable_Unsigned_Test.zip', 'SHA256SUMS.txt', 'BUILD_INFO.txt'):
    assert marker in build, marker
assert build.index('Make-Zip $snapshot $sourceZip') < build.index('Run-Tool $Zig') < build.index('Assert-FreshBinary (Join-Path')
# Both build paths must use the same snapshot and emit all three x64 DLLs.
assert "[string]$NativeCompiler = 'Auto'" in build
assert "Get-Command 'zig.exe' -CommandType Application -ErrorAction SilentlyContinue" in build
assert "Run-Tool (Join-Path $env:SystemRoot 'System32\\cmd.exe') @('/d','/c','Build_Native_MSVC.cmd')" in build
assert '0x8664' in build and '0x2000' in build
msvc = (root/'Build_Native_MSVC.cmd').read_text()
assert 'Microsoft.VisualStudio.Component.VC.Tools.x86.x64' in msvc
assert 'VsDevCmd.bat" -arch=x64 -host_arch=x64' in msvc
assert msvc.count('/MACHINE:X64') == 3 and msvc.count('/MT') == 3
for source, dll in [('Effects_Addon\\Legacy_Source\\Plugin.cpp','SBABSpace.dll'),
                    ('Effects_Addon\\Source\\Plugin.cpp','SBABSpace19.dll'),
                    ('Limiter_Addon\\Source\\Plugin.cpp','SBABLimiter08.dll')]:
    assert any(source in line and dll in line and line.startswith('cl.exe ') for line in msvc.splitlines())
assert 'advapi32.lib' in msvc and 'Native_Build_Info.txt' in msvc
assert build.index('Run-Tool $signTool @(\'sign\'') < build.index('Make-Zip $portable $portableZip') < build.index('SHA256SUMS.txt')
# Cross-platform validation of the intended source archive from the exact allowlist.
with tempfile.TemporaryDirectory() as tmp:
    path = Path(tmp)/'source.zip'
    with zipfile.ZipFile(path,'w',zipfile.ZIP_DEFLATED) as z:
        for name in items:
            z.write(root/name, 'SBAB_1.0.0_Source/'+name)
    with zipfile.ZipFile(path) as z:
        assert z.testzip() is None
        assert set(z.namelist()) == {'SBAB_1.0.0_Source/'+p for p in items}
        for name in items:
            assert z.read('SBAB_1.0.0_Source/'+name) == (root/name).read_bytes()
print(f'PASS: {len(items)} explicit source files, no compiled binaries or private key paths, version/privacy consistency, static portable build/signing contracts, source ZIP round trip.')
