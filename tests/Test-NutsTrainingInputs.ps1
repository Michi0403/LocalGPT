param([string]$Python = 'python')
$ErrorActionPreference = 'Stop'
$trainer = Join-Path (Split-Path -Parent $PSScriptRoot) 'src/LocalGPT/Runtime/Python/localgpt_lora_trainer.py'
@'
import importlib.util
from pathlib import Path
import sys
import tempfile

spec = importlib.util.spec_from_file_location("localgpt_lora_trainer", sys.argv[1])
trainer = importlib.util.module_from_spec(spec)
spec.loader.exec_module(trainer)
rows = [
    ('{"prompt":"a","completion":"b"}', True),
    ('{"prompt":"a","completion":"b","completion":"c"}', False),
    ('{"prompt":"a","completion":"b","meta":{"x":1,"x":2}}', False),
    ('{"prompt":" ","completion":"b"}', False),
    ('{"prompt":"a","completion":42}', False),
    ('{"prompt":"a","completion":""}', False),
    ('{"prompt":"a"', False),
]
with tempfile.TemporaryDirectory() as folder:
    data = Path(folder) / "train.jsonl"
    for index, (text, expected) in enumerate(rows):
        data.write_text(text, encoding="utf-8")
        try:
            accepted = trainer._sniff_jsonl(data, "train_dataset") == 1
        except trainer.TrainerError:
            accepted = False
        if accepted != expected:
            raise RuntimeError(f"Dataset admission control {index} failed")
    recipe = Path(folder) / "recipe.json"
    recipe.write_text('{"backend":"cpu","backend":"cuda"}', encoding="utf-8")
    try:
        trainer.load_config(str(recipe))
    except trainer.TrainerError as error:
        if "duplicate field" not in str(error):
            raise
    else:
        raise RuntimeError("The trainer accepted a duplicate recipe field")
print("Passed seven dataset admission controls and one recipe control.")
'@ | & $Python -B - $trainer
if ($LASTEXITCODE -ne 0) { throw 'LoRA input admission tests failed.' }
