[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Archive,
    [Parameter(Mandatory)][string]$PublisherRoot,
    [string]$Python = 'python3'
)
$ErrorActionPreference = 'Stop'
@'
"""Run both Release harnesses on the archived CogVideoX outputs in new disposable profiles."""
import base64, hashlib, json, os, subprocess, sys, tempfile
from pathlib import Path

def check(ok, reason):
    if not ok:
        raise ValueError(reason)

def pinned(path, digest):
    check(not path.is_symlink() and path.is_file() and 0 < path.stat().st_size < 65536, "Unexpected input file")
    raw = path.read_bytes()
    check(hashlib.sha256(raw).hexdigest() == digest, "Changed archived " + path.name)
    return raw

archive, local, publisher = (Path(arg).resolve(strict=True) for arg in sys.argv[1:])
home = archive / "video-run.EMevX7cc" / "db3c5e1dbfb242f7aa20131f7c4edcdc"
def prepare(root, mode, attempt, deployment, video, digest):
    folder = home / "ModelTraining" / ("video-lora-" + mode + "-" + attempt) / "attempts" / attempt
    metadata = json.loads(pinned(folder / "graft-deployment.json", deployment))
    check(metadata["AttemptId"].replace("-", "") == attempt and metadata["Active"] is False
          and metadata["Mode"] == mode, "Expected the original revoked test deployment")
    content = pinned(home / "published" / video, digest)
    (root / (mode + ".mp4")).write_bytes(content)
    return digest.upper(), (content, dict(deploymentId=metadata["AttemptId"],
            checkpointSha256=metadata["CheckpointSha256"], adapterSha256=metadata["AdapterSha256"]))

def start(repo, suite, profile, flag, directory, output):
    dll = repo / "tests" / suite / "bin" / "Release" / "net10.0" / (suite + ".dll")
    check(dll.is_file(), "Build the Release fixture first: " + suite)
    env = dict(os.environ, DOTNET_USE_POLLING_FILE_WATCHER="1", DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE="false",
               CFFIXED_USER_HOME=str(profile), LocalGptDatabase__Path=str(profile / "qa.db"))
    env["HOME"] = str(profile)
    if sys.platform != "darwin":
        for name in ("USERPROFILE", "APPDATA", "LOCALAPPDATA", "XDG_DATA_HOME"):
            env[name] = str(profile)
    return subprocess.Popen(["dotnet", str(dll), flag, str(directory)], cwd=repo, env=env,
                            stdin=subprocess.DEVNULL, stdout=output, stderr=subprocess.STDOUT)

def run(root, receiver, phase):
    (receiver / phase).mkdir()
    with tempfile.TemporaryFile() as a, tempfile.TemporaryFile() as b:
        processes = []
        try:
            processes.append(start(publisher, "NativeDelivery", receiver / "profile",
                                   "--trained-video-" + phase, receiver, a))
            processes.append(start(local, "OneWireInteraction", root, "--graft-video-" + phase, root, b))
            for process, log, label in zip(processes, (a, b), ("receiver", "sender")):
                code = process.wait(timeout=90)
                log.seek(0)
                passed = [line for line in log if line.startswith(("PASS GRAFT video " + label).encode())]
                check(code == 0 and len(passed) == 1, "Failed " + phase + " " + label + ", exit " + str(code))
                print(passed[0].decode().strip())
        finally:
            for process in processes:
                if process.poll() is None:
                    process.terminate()
                    process.wait(timeout=10)

def verify(document, expected):
    data = json.loads(document)
    receipts = data["generatedMediaInsertions"]
    page, = data["pages"]
    videos = [x for x in page["elements"] if x["$type"] == "video"]
    check(len(videos) == len(receipts) == len({r["deliveryId"] for r in receipts}) == 2 and
          {r["sha256"] for r in receipts} == set(expected), "Wrong video inventory")
    for receipt in receipts:
        raw, graft = expected[receipt["sha256"]]
        video, = [v for v in videos if v["id"] == receipt["elementId"]]
        check(receipt["publicationId"] == data["id"] and receipt["pageId"] == page["id"]
              and receipt["peerChecksumVerified"] is True and receipt["graft"] == graft
              and receipt["byteLength"] == len(raw) and video["durationSeconds"] == receipt["durationSeconds"] == 2.25
              and video["mimeType"] == receipt["contentType"] == "video/mp4"
              and video["dataUrl"] == "data:video/mp4;base64," + base64.b64encode(raw).decode("ascii"),
              "Saved object or deployment differs from pinned archive")

# Use the repository volume. Foundation may rewrite /private/tmp paths before the profile guard.
scratch_root = local / "artifacts" / "validation"
scratch_root.mkdir(parents=True, exist_ok=True)
with tempfile.TemporaryDirectory(prefix="graft-video-", dir=scratch_root) as scratch:
    root = Path(scratch).resolve()
    receiver = root / "receiver"
    (receiver / "profile").mkdir(parents=True)
    expected = dict([
        prepare(root, "text-to-video", "bd3140e7adbd406baa8727349ecfccb5",
                "f37961f4d1e3a399bbcfee54063725bb7ae59e4c018d3fad8e53aa7fd5e0bc8c",
                "7048e05e6aba447882201fb840e80103/localgpt-video.mp4",
                "7d94f0a12a61f97e8a41fbc450f1b431668d755194029ce70a8bb4ff76d8bf93"),
        prepare(root, "image-to-video", "ea302174d6ed4216ac07896fdce4c91f",
                "c2ac45bada67416aeac229caa28e475df86dd94737def60a25504463972d17e9",
                "01123871cc254b7c9332d7a532a833aa/localgpt-image-video.mp4",
                "a881352041dca01b52002868a15bda908145f0d81833f5262b485533a050a225")
    ])
    run(root, receiver, "create")
    path = receiver / "videos.pubstudio.json"
    original = path.read_bytes()
    verify(original, expected)
    run(root, receiver, "replay")
    check(path.read_bytes() == original, "Replay rewrote the publication")
    print("PASS independent native MP4 and deployment readback, unchanged publication after restart")
'@ | & $Python -I -B - $Archive (Split-Path -Parent $PSScriptRoot) $PublisherRoot
if ($LASTEXITCODE -ne 0) { throw 'Signed video delivery fixture failed.' }
