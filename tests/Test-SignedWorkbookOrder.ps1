[CmdletBinding()]
param([Parameter(Mandatory)][string]$PublisherRoot, [string]$Python = 'python3')

$ErrorActionPreference = 'Stop'
@'
"""Exercise signed editor requests, a deferred review and cold recovery in disposable profiles."""
import hashlib
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time

local, publisher = (Path(arg).resolve(strict=True) for arg in sys.argv[1:])


def check_build(repo, suite, app):
    target = Path('bin', 'Release', 'net10.0', app + '.dll')
    used = repo / 'tests' / suite / target
    built = repo / 'src' / app / target
    if hashlib.sha256(used.read_bytes()).digest() != hashlib.sha256(built.read_bytes()).digest():
        raise ValueError(f'Rebuild {suite} against the current {app} Release assembly')


def start(repo, suite, profile, directory, mode, output):
    dll = repo / 'tests' / suite / 'bin' / 'Release' / 'net10.0' / (suite + '.dll')
    if not dll.is_file():
        raise FileNotFoundError('Build the Release fixture first: ' + suite)
    env = os.environ.copy()
    for key in ('HOME', 'CFFIXED_USER_HOME', 'USERPROFILE', 'APPDATA', 'LOCALAPPDATA', 'XDG_DATA_HOME'):
        env[key] = str(profile)
    env.update(DOTNET_USE_POLLING_FILE_WATCHER='1', DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE='false',
               LocalGptDatabase__Path=str(profile / 'qa.db'))
    return subprocess.Popen(['dotnet', str(dll), '--workbook-order-' + mode, str(directory)],
                            cwd=repo, env=env, stdin=subprocess.DEVNULL, stdout=output, stderr=subprocess.STDOUT)


def run(phase):
    with tempfile.TemporaryFile() as a, tempfile.TemporaryFile() as b:
        jobs = []
        try:
            if phase in ('request', 'interrupt'):
                jobs.append((start(publisher, 'NativeDelivery', editor / 'profile', editor, 'request', a),
                             a, b'PASS signed editor requests'))
            markers = {'request': b'PASS authenticated workbook context', 'interrupt': b'PASS interrupted workbook queue',
                       'reopen': b'PASS pending workbook', 'declined': b'PASS declined workbook'}
            jobs.append((start(local, 'OneWireInteraction', root, root, phase, b), b, markers[phase]))
            deadline = time.monotonic() + 90
            while any(process.poll() is None for process, _, _ in jobs):
                if time.monotonic() > deadline or any(p.poll() not in (0, None) for p, _, _ in jobs):
                    break
                time.sleep(0.1)
            for process, log, marker in sorted(jobs, key=lambda job: job[0].poll() is None):
                log.seek(0)
                matches = [line for line in log if line.startswith(marker)]
                if process.poll() != 0 or len(matches) != 1:
                    raise RuntimeError(f'{Path(process.args[1]).stem} failed {phase}, exit {process.poll()}')
                if phase == 'reopen':
                    log.seek(0)
                    late = [line for line in log if line.startswith(b'PASS first deferred write')]
                    if len(late) != int(initial == 'interrupt'):
                        raise RuntimeError('Unexpected recovery path for the first deferred write')
                    if late:
                        print(late[0].decode().strip())
                print(matches[0].decode().strip())
        finally:
            for process, _, _ in jobs:
                if process.poll() is None:
                    process.terminate()
                    process.wait(timeout=10)


check_build(local, 'OneWireInteraction', 'LocalGPT')
check_build(publisher, 'NativeDelivery', 'PublisherStudio.Web')
work = local / 'artifacts' / 'validation'
if not work.resolve().is_relative_to(local):
    raise ValueError('Expected the repository validation directory')
work.mkdir(parents=True, exist_ok=True)
for initial in ('request', 'interrupt'):
    with tempfile.TemporaryDirectory(prefix='signed-workbook-', dir=work) as scratch:
        root = Path(scratch).resolve()
        editor = root / 'receiver'
        (editor / 'profile').mkdir(parents=True)
        (editor / 'create').mkdir()
        run(initial)
        pins = {path: path.read_bytes() for path in (root / 'held-order.json', root / 'review-order.json')}
        for phase in ('reopen', 'declined'):
            run(phase)
            if phase == 'reopen':
                proof = root / 'declined-order.sha256'
                pins[proof] = proof.read_bytes()
            if any(path.read_bytes() != pin for path, pin in pins.items()):
                raise ValueError('Cold inspection changed a pinned Goal or review reference')
'@ | & $Python -I -B - (Split-Path -Parent $PSScriptRoot) $PublisherRoot
if ($LASTEXITCODE -ne 0) { throw 'Signed workbook order test failed.' }
