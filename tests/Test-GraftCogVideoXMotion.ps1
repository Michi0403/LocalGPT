[CmdletBinding(DefaultParameterSetName='Archive')]
param(
    [Parameter(Mandatory, ParameterSetName='Archive')][string]$Archive,
    [Parameter(Mandatory, ParameterSetName='Archive')][string]$Ffmpeg,
    [Parameter(Mandatory, ParameterSetName='Controls')][switch]$ControlsOnly,
    [Parameter(Mandatory, ParameterSetName='Fixture')][string]$FixtureDirectory,
    [Parameter(Mandatory, ParameterSetName='Fixture')][string]$VerificationLog,
    [string]$Python = 'python3'
)
$ErrorActionPreference = 'Stop'
$inputsForCheck = switch ($PSCmdlet.ParameterSetName) {
    'Fixture' { $FixtureDirectory; $VerificationLog }
    'Archive' { $Archive; $Ffmpeg }
}
@'
"""Read-only motion diagnostic for the pinned archive or a fresh local CPU fixture."""
from pathlib import Path
from collections import Counter
import hashlib, json, re, subprocess, sys

def require(value, message):
    if not value:
        raise ValueError(message)

def sha(raw):
    return hashlib.sha256(raw).hexdigest()

def verified(path, expected):
    require(path.is_file() and not path.is_symlink() and path.stat().st_size <= 64 * 1024 * 1024,
            "Missing or unexpected fixture file: " + path.name)
    raw = path.read_bytes()
    require(sha(raw) == expected.lower(), "Changed fixture file: " + path.name)
    return raw

def measure(masks, reference):
    require(len(masks) == len(reference) == 9, "Missing or extra frame")
    hits = 0
    centers = []
    overlap = []
    for (sky, dark), (target, _) in zip(masks, reference):
        require(bool(target), "Missing reference object")
        iou = len(sky & target) / len(sky | target)
        overlap.append(iou)
        if iou >= .70 and len(dark - target) >= .9 * (256 - len(target)):
            hits += 1
        centers.append(sum(i % 16 for i in sky) / len(sky) if sky else None)
    left = sum(a is not None and b is not None and a - b >= .25 for a, b in zip(centers, centers[1:]))
    travel = centers[0] - centers[-1] if centers[0] is not None and centers[-1] is not None else None
    return dict(matched=hits, mean_iou=round(sum(overlap) / 9, 5), left_steps=left,
                passed=hits == 9 and left == 8 and travel is not None and travel >= 7)

def controls():
    # Pixel sets only. No encoded candidate or model is involved in these verifier controls.
    all_pixels = set(range(256))
    foreground = [{16 * y + x - t for x in range(10, 14) for y in range(6, 10)} for t in range(9)]
    expected = [(s, all_pixels - s) for s in foreground]
    require(measure(expected, expected)["passed"], "Correct trajectory was rejected")
    for negative in (expected[::-1], expected[:1] * 9, [(set(), all_pixels)] * 9,
                     [(s, set()) for s in foreground], [(all_pixels, set())] * 9,
                     expected[:4] + [expected[3]] + expected[5:]):
        require(not measure(negative, expected)["passed"], "A motion or appearance control passed")
    for bad in (expected[:8], expected + expected[-1:]):
        try:
            measure(bad, expected)
        except ValueError:
            continue
        raise AssertionError("A changed frame count passed")
    print("PASS one positive and eight negative motion controls")

controls()
if sys.argv[1] == "Controls":
    sys.exit(0)

def decode(raw, expected_rgb=None):
    # No external file references, resampling or padding.
    # Windows FFmpeg 7.1 allocates a 64-pixel stride for the 16-pixel H.264 frame.
    # Keep the encoded dimensions, frame count and RGB byte checks exact below.
    limit = "1024" if sys.platform == "win32" and sys.argv[1] == "Fixture" else "256"
    proc = subprocess.run([str(ffmpeg), "-nostdin", "-hide_banner", "-protocol_whitelist", "pipe",
                           "-threads", "1", "-max_pixels", limit, "-f", "mp4", "-i", "pipe:0",
                           "-map", "0:v:0", "-fps_mode", "passthrough", "-frames:v", "10",
                           "-threads", "1", "-pix_fmt", "rgb24", "-f", "rawvideo", "pipe:1"],
                          input=raw, capture_output=True, timeout=15)
    require(proc.returncode == 0 and len(proc.stdout) == 9 * 16 * 16 * 3 and
            re.search(rb"Video: [^\n]*\b16x16\b[^\n]*\b4 fps\b", proc.stderr.split(b"Output #")[0]),
            "Expected nine 16 by 16 RGB frames at 4 fps")
    if expected_rgb:
        require(sha(proc.stdout) == expected_rgb.lower(), "Independent RGB digest changed")
    result = []
    for i in range(9):
        frame = proc.stdout[i * 768:(i + 1) * 768]
        pixels = list(zip(frame[::3], frame[1::3], frame[2::3]))
        sky = {k for k, (r,g,b) in enumerate(pixels) if 80 <= r <= 190 and g >= 146 and b >= 166
               and b - r >= 45 and g - r >= 25 and b >= g - 12}
        dark = {k for k, (r,g,b) in enumerate(pixels) if max(abs(r-20), abs(g-30), abs(b-55)) <= 48}
        result.append((sky, dark))
    return result

if sys.argv[1] == "Fixture":
    import imageio_ffmpeg
    ffmpeg = Path(imageio_ffmpeg.get_ffmpeg_exe()).resolve(strict=True)
    root = Path(sys.argv[2]).resolve(strict=True)
    def read_local(path):
        require(path.resolve(strict=True).is_relative_to(root) and path.is_file() and
                not path.is_symlink() and path.stat().st_size <= 1024 * 1024, "Invalid local fixture")
        return path.read_bytes()
    log = Path(sys.argv[3])
    require(log.is_file() and log.stat().st_size <= 8 * 1024 * 1024, "Invalid verification log")
    receipts = [json.loads(line) for line in log.read_text(encoding="utf-8-sig").splitlines()
                if line.startswith("{") and "media_adapter_render_verified" in line]
    require(len(receipts) == 2, "Expected two independent verification receipts")
    reference = decode(read_local(root / "clip-2.mp4"))
    require(measure(reference, reference)["passed"], "Motion reference failed")
    for mode in ("text-to-video", "image-to-video"):
        receipt, = [r for r in receipts if r["mode"] == mode]
        comparison, = receipt["comparisons"]
        output = root / (mode + "-output")
        require(receipt["status"] == "media_adapter_render_verified" and receipt["runtime"]["device"] == "cpu"
                and comparison["seed"] == 1234 and sha(read_local(output / "pytorch_lora_weights.safetensors"))
                == receipt["adapter_sha256"], "Unexpected fixture adapter, device or seed")
        for arm in ("base", "adapted"):
            item = comparison[arm]
            require(item["video"] == arm + "-1.mp4" and item["frame_count"] == 9, "Unexpected render")
            masks = decode(read_local(output / item["video"]), item["decoded_sha256"])
            print(mode, arm, json.dumps(measure(masks, reference), sort_keys=True))
    print("PASS fresh fixture measurement only. Read passed for the task outcome.")
    sys.exit(0)

require(sys.argv[1] == "Archive", "Unknown input")
archive = Path(sys.argv[2])
ffmpeg = Path(sys.argv[3]).resolve(strict=True)
verified(ffmpeg, "6d175a4743ca50256e89a8cdd731100f9cee33bd79aeea46894d209410dc6617")
workspace = archive / "graft.UwxAlyLY" / "work"
home = archive / "video-run.EMevX7cc" / "db3c5e1dbfb242f7aa20131f7c4edcdc"
reference = decode(verified(workspace / "clip-2.mp4", "910021937dc73555e342e2628101122b7f37ae583d83924270ddb709dbdc8f19"))
require(measure(reference, reference)["passed"], "The archived reference failed the motion contract")
print("PASS reference color, background, direction and distance")

def audit(mode, attempt, provenance, deployment, status, base, adapted):
    folder = home / "ModelTraining" / ("video-lora-" + mode + "-" + attempt) / "attempts" / attempt
    p = json.loads(verified(folder / "provenance.json", provenance))
    d = json.loads(verified(folder / "graft-deployment.json", deployment))
    a = json.loads(verified(folder / "attempt.json", status))
    require(a["status"] == "completed" and a["attemptId"] == p["AttemptId"] == d["AttemptId"]
            and d["AttemptId"].replace("-", "") == attempt and d["Active"] is False
            and d["InstallationId"] == p["InstallationId"] == p["Mode"] == d["Mode"] == mode
            and d["BaseRevision"] == p["Revision"] and p["Recipe"] == "cogvideox-v1-video-lora"
            and p["Training"]["observed_steps"] == 4 and d["AdapterSha256"] == p["AdapterSha256"]
            and p["IndependentVerification"]["adapter_sha256"].lower() == d["AdapterSha256"].lower(),
            "Training, verification or revoked deployment identity differs")
    output = folder / "output"
    verified(output / "pytorch_lora_weights.safetensors", p["AdapterSha256"])
    for item in p["BaseFiles"]:
        verified(home / "models" / mode / item["FileName"], item["Sha256"])
    image = mode == "image-to-video"
    require([x["Evaluation"] for x in p["Inputs"]] == [False, False, True], "Wrong evaluation split")
    for i, sample in enumerate(p["Inputs"]):
        verified(workspace / f"clip-{i}.mp4", sample["ClipSha256"])
        if image:
            verified(workspace / f"source-{i}.png", sample["ConditionSha256"])
    render, = p["Renders"]
    comparison, = p["IndependentVerification"]["comparisons"]
    require(render["Seed"] == comparison["seed"] == 1234, "Unequal verification seeds")
    for arm in ("Base", "Adapted"):
        recorded = render[arm]
        raw = verified(output / recorded["FileName"], recorded["Sha256"])
        metrics = measure(decode(raw, comparison[arm.lower()]["decoded_sha256"]), reference)
        print(mode, "reloaded", arm, json.dumps(metrics, sort_keys=True))
    name = "localgpt-image-video.mp4" if image else "localgpt-video.mp4"
    served = sorted((home / "published").glob("*/" + name))
    require(len(served) == 3 and all(not f.is_symlink() and f.stat().st_size < 65536 for f in served),
            "Expected three bounded served MP4s")
    clips = [f.read_bytes() for f in served]
    require(Counter(map(sha, clips)) == Counter([base, adapted, base]), "Served or restored bytes changed")
    for arm, expected in (("Base", base), ("Adapted", adapted)):
        results = [measure(decode(raw), reference) for raw in clips if sha(raw) == expected]
        require(all(x == results[0] for x in results), "Inconsistent baseline readback")
        print(mode, "served", arm, json.dumps(results[0], sort_keys=True))

audit("text-to-video", "bd3140e7adbd406baa8727349ecfccb5",
      "e0da70853755fa87d138add990bc1a0cd8644e3d2d5cb522d5ad728dbde62013",
      "f37961f4d1e3a399bbcfee54063725bb7ae59e4c018d3fad8e53aa7fd5e0bc8c",
      "9d2a18437a2f72075d44d10826902f7a97decfc02d30cc924677ba0d5d532f10",
      "90f73fd69129ea4bd4d2f5398b0813f7c3f5aaf7ccf7adc541381749a23645f8",
      "7d94f0a12a61f97e8a41fbc450f1b431668d755194029ce70a8bb4ff76d8bf93")
audit("image-to-video", "ea302174d6ed4216ac07896fdce4c91f",
      "d1cc6a4fe4da3839c5ce255d4189fe40e35f52ada5737a0e28c9516545ea6a86",
      "c2ac45bada67416aeac229caa28e475df86dd94737def60a25504463972d17e9",
      "08556dcf3222795932f8c84525a3f20d86ce8d746a6f802028fc11b90bc6fd05",
      "add1668efd3653c8119bd7065640c4b302d3520587b7053606c3ae20a91d5927",
      "a881352041dca01b52002868a15bda908145f0d81833f5262b485533a050a225")
print("PASS archive integrity and motion measurement. Read each passed field for the actual task outcome.")
'@ | & $Python -I -B - $PSCmdlet.ParameterSetName @inputsForCheck
if ($LASTEXITCODE -ne 0) { throw 'CogVideoX measurement failed.' }
