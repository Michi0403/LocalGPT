[CmdletBinding()]
param([Parameter(Mandatory = $true)][string]$PythonExecutable)

$ErrorActionPreference = 'Stop'
$bridge = Join-Path $PSScriptRoot '../src/LocalGPT/Runtime/Python/localgpt_runtime_bridge.py'

# Exercise transfer policy on all platforms without allocating video weights.
@'
import importlib.util
import sys
from types import SimpleNamespace
spec = importlib.util.spec_from_file_location('bridge', sys.argv[1])
bridge = importlib.util.module_from_spec(spec)
spec.loader.exec_module(bridge)
torch = SimpleNamespace(float64=object())
converted = object()
for kind in ['CogVideoXPipeline', 'CogVideoXImageToVideoPipeline', 'StableVideoDiffusionPipeline']:
    for learned in [None, True, False]:
        for device in ['cuda', 'cpu', 'mps']:
            for dtype in [torch.float64, object()]:
                source = SimpleNamespace(dtype=dtype, float=lambda: converted)
                patch = SimpleNamespace(pos_embedding=source)
                if learned is not None:
                    patch.use_learned_positional_embeddings = learned
                pipe = type(kind, (), {})()
                pipe.transformer = SimpleNamespace(patch_embed=patch)
                bridge._prepare_video_device(pipe, torch, device)
                expected = (kind.startswith('CogVideoX') and learned is False and device == 'mps'
                            and dtype == torch.float64)
                if patch.pos_embedding is not (converted if expected else source):
                    raise AssertionError((kind, learned, device, dtype))
print('PASS 54 positional buffer checks across Metal, CUDA and CPU.')
'@ | & $PythonExecutable -B - $bridge
if ($LASTEXITCODE -ne 0) { throw 'Metal positional buffer handling regressed.' }
