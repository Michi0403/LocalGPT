[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Archive,
    [Parameter(Mandatory)][string]$PublisherRoot,
    [string]$Python = 'python3'
)
$ErrorActionPreference = 'Stop'
@'
"""Read one archived Whisper fixture Story through two cold, signed status exchanges."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import uuid


def check(ok, reason):
    if not ok:
        raise ValueError(reason)


def start(repo, suite, profile, mode, directory, output):
    dll = repo / 'tests' / suite / 'bin' / 'Release' / 'net10.0' / (suite + '.dll')
    check(dll.is_file(), 'Build the Release fixture first')
    env = os.environ.copy()
    for name in ('HOME', 'CFFIXED_USER_HOME', 'USERPROFILE', 'APPDATA', 'LOCALAPPDATA', 'XDG_DATA_HOME'):
        env[name] = str(profile)
    env.update(DOTNET_USE_POLLING_FILE_WATCHER='1', DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE='false',
               LocalGptDatabase__Path=str(profile / 'qa.db'))
    return subprocess.Popen(['dotnet', str(dll), mode, str(directory)], cwd=repo, env=env,
                            stdin=subprocess.DEVNULL, stdout=output, stderr=subprocess.STDOUT)


def run(phase, paired=False):
    mode = '--story-status-' + phase if paired else '--trained-transcript-' + phase
    if paired:
        (receiver / ('create' if phase == 'read' else 'replay')).mkdir()
    with tempfile.TemporaryFile() as a, tempfile.TemporaryFile() as b:
        processes = []
        try:
            processes.append(start(publisher, 'NativeDelivery', receiver / 'profile', mode, receiver, a))
            if paired:
                processes.append(start(local, 'OneWireInteraction', root, mode, root, b))
            for process, log, label in zip(processes, (a, b), ('receiver', 'sender')):
                code = process.wait(timeout=90)
                log.seek(0)
                prefix = ('PASS GRAFT Story ' + label) if paired else 'PASS transcript '
                matches = [line for line in log if line.startswith(prefix.encode())]
                check(code == 0 and len(matches) == 1, 'Failed ' + mode + ' ' + label + ', exit ' + str(code))
                print(matches[0].decode().strip())
        finally:
            for process in processes:
                if process.poll() is None:
                    process.terminate()
                    process.wait(timeout=10)


archive, local, publisher = (Path(arg).resolve(strict=True) for arg in sys.argv[1:])
fixture = archive / 'managed-transcript.json'
check(fixture.is_file() and not fixture.is_symlink() and fixture.stat().st_size < 16384, 'Missing test transcript')
payload = fixture.read_bytes()
check(hashlib.sha256(payload).hexdigest() == '34bef1acc0c02c14455ff763616646224eb098e0acb03aa3ee660f159939e39a',
      'Only the archived Whisper workbench fixture is supported')
expected = json.loads(payload)
check(hashlib.sha256(expected['content'].encode('utf-8')).hexdigest().upper() ==
      expected['transcript']['transcriptSha256'], 'Changed transcript')
work = local / 'artifacts' / 'validation'
check(work.resolve().is_relative_to(local), 'Expected a private repository scratch root')
work.mkdir(parents=True, exist_ok=True)
with tempfile.TemporaryDirectory(prefix='graft-story-', dir=work) as scratch:
    root = Path(scratch).resolve()
    receiver = root / 'receiver'
    (receiver / 'profile').mkdir(parents=True)
    (root / 'fixture.json').write_bytes(payload)
    (receiver / 'trained-transcript-input.json').write_bytes(payload)
    # This existing isolated receiver test exercises its own explicit pending/approval path.
    run('create')
    path = receiver / 'transcript-restart.json'
    saved = path.read_bytes()
    receipt = json.loads(saved)
    check({key.lower(): value for key, value in receipt['Source'].items()} ==
          {key.lower(): value for key, value in expected['transcript'].items()}, 'Changed receipt provenance')
    ids = {key: receipt[key] for key in ('MessageId', 'SessionId', 'PublicationId', 'PageId', 'ObjectId')}
    check(all(uuid.UUID(value).int for value in ids.values()), 'Invalid Story identifiers')
    (root / 'ids.json').write_text(json.dumps(ids), encoding='utf-8')
    run('read', paired=True)
    run('replay', paired=True)
    check(path.read_bytes() == saved, 'Signed status rewrote the receipt')
    run('replay')
    check(path.read_bytes() == saved, 'Reopening rewrote the receipt')
    print('PASS original native Story reopened after two protected reads, with no new LocalGPT dispatch')
'@ | & $Python -I -B - $Archive (Split-Path -Parent $PSScriptRoot) $PublisherRoot
if ($LASTEXITCODE -ne 0) { throw 'Signed Story status check failed.' }
