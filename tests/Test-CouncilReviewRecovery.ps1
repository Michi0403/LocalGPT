[CmdletBinding()]
param([string]$Python = 'python3')
$ErrorActionPreference = 'Stop'
@'
"""Run four isolated Council review interruptions and inspect the actual SQLite commits between processes."""
import hashlib
import os
from pathlib import Path
import sqlite3
import subprocess
import sys
import tempfile
from contextlib import closing

repo = Path(sys.argv[1]).resolve(strict=True)
suite = repo / 'tests/OneWireInteraction/bin/Release/net10.0'
app = repo / 'src/LocalGPT/bin/Release/net10.0'
operation = 'dxai.function.codegen.review.execute'


def check(ok, reason):
    if not ok:
        raise ValueError(reason)


def step(root, phase):
    env = os.environ.copy()
    for key in ('HOME', 'CFFIXED_USER_HOME', 'USERPROFILE', 'LOCALAPPDATA', 'APPDATA', 'XDG_DATA_HOME'):
        env[key] = str(root)
    env.update(LocalGptDatabase__Path=str(root / 'qa.db'), DOTNET_USE_POLLING_FILE_WATCHER='1',
               DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE='false')
    result = subprocess.run(['dotnet', str(suite / 'OneWireInteraction.dll'), '--handoff-' + phase, str(root)],
                            cwd=repo, env=env, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                            stderr=subprocess.DEVNULL, timeout=90)
    check(result.returncode == 0, 'Test host failed during ' + phase + ' with exit ' + str(result.returncode))
    db_file = root / 'qa.db'
    check(db_file.is_file() and not db_file.is_symlink(), 'Missing private database')
    with closing(sqlite3.connect(db_file.as_uri() + '?mode=ro', uri=True)) as db:
        db.execute('pragma query_only=ON')
        check(db.execute('pragma quick_check').fetchall() == [('ok',)], 'Invalid database')
        check(not db.execute("select 1 from sqlite_master where name = 'stop_handoff'").fetchall(),
              'Interruption trigger left behind')
        check(not db.execute('select 1 from NutsNeuralRecords limit 1').fetchall(), 'Unexpected learning')
        rows = db.execute('''select Id, ReviewHash, ProjectId, ProjectRevisionId from CodeGenerationChangeReviews
                            where CouncilRunId = Id and Status = 'AwaitingUserDecision' and ApprovalConsumed = 0''').fetchall()
        check(len(rows) == 1 and all(rows[0]), 'Review identity missing or already used')
        run = rows[0][0]
        cards = db.execute('''select Id, ParameterFingerprint, Status, DecisionVersion, ConsumedAtUtc is not null
                             from HumanCollaborationRequests where CouncilRunId = ? and OperationKey = ?''',
                           (run, operation)).fetchall()
        queue = db.execute('''select ApprovalRequestId, CouncilRunId, ConversationId, ConfirmationSummaryHash, ProjectId,
                             ProjectVersionId, Status, AttemptCount, LastAttemptAtUtc, CompletedAtUtc is not null
                             from DeferredDxAiInvocations where FunctionName = 'codegen.review.execute' ''').fetchall()
        if phase in ('resume', 'refuse'):
            count, = db.execute('''select count(*) from HumanCollaborationRequests where CouncilRunId <> ?
                                  and OperationKey = ? and Status = 'Pending' ''', (run, operation)).fetchone()
            check(count == 65, 'Unrelated pending cards changed')
        return rows[0], cards, queue


check(hashlib.sha256((suite / 'LocalGPT.dll').read_bytes()).digest() ==
      hashlib.sha256((app / 'LocalGPT.dll').read_bytes()).digest(), 'Rebuild the Release harness against the candidate')
work = repo / 'artifacts' / 'validation'
check(work.resolve().is_relative_to(repo), 'Expected a private repository scratch root')
work.mkdir(exist_ok=True, parents=True)
for phase in ('resume', 'refuse', 'used', 'conflict'):
    with tempfile.TemporaryDirectory(prefix='nuts-draft-test-', dir=work) as scratch:
        root = Path(scratch).resolve(strict=True)
        identity, cards, queue = step(root, 'review')
        check(not cards and not queue, 'First interrupted write left a card or queued action')
        review, cards, queue = step(root, 'card')
        check(identity == review and not queue and len(cards) == 1 and cards[0][2:] == ('Pending', 0, 0),
              'Second interrupted write lost the review or changed its decision')
        original = cards[0][:2]
        review, cards, queue = step(root, phase)
        check(identity == review and original in [row[:2] for row in cards], 'Original review or card replaced')
        if phase in ('resume', 'refuse'):
            refused = phase == 'refuse'
            check(cards == [original + (('Declined', 1, 0) if refused else ('Pending', 0, 0))], 'Decision mismatch')
            run, digest, project, revision = identity
            status = 'Declined' if refused else 'PendingApproval'
            check(queue == [(original[0], run, run, digest, project, revision, status, 0, None, int(refused))],
                  'Wrong operation identity, state or attempts')
        else:
            expected = [('Consumed', 1, 1)] if phase == 'used' else [('Pending', 0, 0)] * 2
            check(not queue and [row[2:] for row in cards] == expected, 'Historical decision replayed')
        print('PASS independent SQLite readback across three hosts for', phase)
'@ | & $Python -I -B - (Split-Path -Parent $PSScriptRoot)
if ($LASTEXITCODE -ne 0) { throw 'Council review recovery check failed.' }
