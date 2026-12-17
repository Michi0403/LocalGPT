[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PythonExecutable
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$bridge = Join-Path $root 'src/LocalGPT/Runtime/Python/localgpt_runtime_bridge.py'
$scratch = Join-Path $root 'artifacts'
[void][IO.Directory]::CreateDirectory($scratch)

# Python is the runtime under test. Feed its fixtures through stdin without leaving source or bytecode in tests.
$fixture = @'
import hashlib
import importlib.util
import struct
import sys
import tempfile
import unittest
import wave
from contextlib import ExitStack
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock, patch

import numpy as np


BRIDGE = Path(sys.argv[1])
SCRATCH = Path(sys.argv[2])
SPEC = importlib.util.spec_from_file_location("localgpt_runtime_bridge", BRIDGE)
bridge = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(bridge)


WHISPER = importlib.util.spec_from_file_location("localgpt_whisper_lora", BRIDGE.with_name("localgpt_whisper_lora.py"))
whisper = importlib.util.module_from_spec(WHISPER)
WHISPER.loader.exec_module(whisper)


class DeviceCleanupTests(unittest.TestCase):
    def test_cpu_and_empty_eviction_never_touch_metal(self):
        torch = Mock()
        path = str(SCRATCH.resolve())
        with patch.dict(sys.modules, torch=torch), patch.object(bridge, "_MODEL_CACHE", {"cpu": (object(), "cpu", path)}):
            bridge._release_device_cache(torch, "cpu")
            self.assertEqual(bridge._model_evict({"model_path": path}, "")["metadata"]["evicted"], "1")
            bridge._cache_clear({}, "")
        self.assertEqual(torch.mock_calls, [])

    def test_only_the_evicted_backend_is_released(self):
        torch = Mock()
        path = str(SCRATCH.resolve())
        cache = {"one": (object(), "cuda:0", path), "two": (object(), "cuda:0", path),
                 "three": (object(), "mps", str(BRIDGE.resolve()))}
        with patch.dict(sys.modules, torch=torch), patch.object(bridge, "_MODEL_CACHE", cache):
            bridge._model_evict({"model_path": path}, "")
            torch.cuda.empty_cache.assert_called_once()
            torch.mps.empty_cache.assert_not_called()
            self.assertEqual(list(cache), ["three"])
            bridge._cache_clear({}, "")
            torch.mps.empty_cache.assert_called_once()
            torch.xpu.empty_cache.assert_not_called()
        torch.backends.mps.is_available.return_value = False
        bridge._release_device_cache(torch, "mps")
        torch.mps.empty_cache.assert_called_once()


class WhisperSplitTests(unittest.TestCase):
    def test_scored_transcript_overlap_rejected_before_training(self):
        # Windows PowerShell 5.1 pipes ASCII by default. Let Python decode fullwidth Hello.
        for other in ("Hello, world!", "HELLO  WORLD", "\uff28\uff45\uff4c\uff4c\uff4f World", "hello-world"):
            with self.subTest(other=other), self.assertRaisesRegex(whisper.WhisperLoraError, "normalization"):
                whisper._validate_transcript_split([{"transcript": "Hello world"}], [{"transcript": other}])

    def test_each_clip_needs_words_and_distinct_sentences_are_allowed(self):
        words, punctuation = {"transcript": "one"}, {"transcript": "..."}
        for train, held in (([punctuation], [words]), ([words], [{"transcript": "two"}, punctuation])):
            with self.assertRaisesRegex(whisper.WhisperLoraError, "scorable word"):
                whisper._validate_transcript_split(train, held)
        whisper._validate_transcript_split([words], [{"transcript": "one more"}])


class SpeechRecognitionTests(unittest.TestCase):
    def setUp(self):
        self.stack = ExitStack()
        self.addCleanup(self.stack.close)
        workdir = self.stack.enter_context(tempfile.TemporaryDirectory(dir=SCRATCH))
        self.model = Path(workdir) / "model"
        self.model.mkdir()
        self.audio = Path(workdir) / "recording.wav"
        self.torch = SimpleNamespace()
        self.stack.enter_context(patch.dict(sys.modules, {"torch": self.torch, "soundfile": None, "librosa": None}))
        self.write_wave((-32768, 0, 16384, 32767))

    def write_wave(self, samples, rate=16000):
        with wave.open(str(self.audio), "wb") as writer:
            writer.setparams((1, 2, rate, 0, "NONE", "not compressed"))
            writer.writeframes(struct.pack(f"<{len(samples)}h", *samples))

    def call_bridge(self, **overrides):
        parameters = {"input_path": str(self.audio), "model_path": str(self.model), "device": "cpu"}
        return bridge._speech_recognize(parameters | overrides, "")

    def use_pipeline(self, model_type="whisper", multilingual=False, rate=16000):
        pipe = Mock(return_value={"text": "synthetic transcript"})
        pipe.model.config.model_type = model_type
        pipe.model.generation_config = SimpleNamespace(is_multilingual=multilingual)
        pipe.feature_extractor.sampling_rate = rate
        pipe.device = "cpu"
        self.stack.enter_context(patch.object(bridge, "_get_or_load_pipeline", return_value=(pipe, self.torch)))
        return pipe

    def test_loader_configures_all_pretrained_components_for_offline_use(self):
        config = SimpleNamespace(model_type="wav2vec2")
        unused = type("SpeechSeq2Seq", (), {"_model_mapping": {}, "from_pretrained": Mock()})
        ctc = type("CtcModel", (), {"_model_mapping": {type(config): object()}, "from_pretrained": Mock()})
        transformers = SimpleNamespace(
            AutoConfig=SimpleNamespace(from_pretrained=Mock(return_value=config)),
            AutoTokenizer=SimpleNamespace(from_pretrained=Mock()),
            AutoFeatureExtractor=SimpleNamespace(from_pretrained=Mock()),
            AutomaticSpeechRecognitionPipeline=Mock(),
        )
        pipelines = SimpleNamespace(check_task=Mock(return_value=("asr", {"pt": (unused, ctc)}, None)))
        torch = SimpleNamespace(float32="fp32", device=str)
        with patch.dict(sys.modules, {"transformers": transformers, "transformers.pipelines": pipelines}):
            result = bridge._load_asr_pipeline(str(self.model), False, "cpu", torch)
        options = {"local_files_only": True, "trust_remote_code": False}
        for loader in (transformers.AutoConfig, transformers.AutoTokenizer, transformers.AutoFeatureExtractor):
            loader.from_pretrained.assert_called_once_with(str(self.model), **options)
        ctc.from_pretrained.assert_called_once_with(str(self.model), config=config, torch_dtype="fp32", **options)
        unused.from_pretrained.assert_not_called()
        transformers.AutomaticSpeechRecognitionPipeline.assert_called_once_with(
            model=ctc.from_pretrained.return_value,
            tokenizer=transformers.AutoTokenizer.from_pretrained.return_value,
            feature_extractor=transformers.AutoFeatureExtractor.from_pretrained.return_value,
            device="cpu",
        )
        self.assertIs(result, transformers.AutomaticSpeechRecognitionPipeline.return_value)

    def test_english_whisper_uses_pcm_array_and_omits_multilingual_arguments(self):
        pipe = self.use_pipeline()
        result = self.call_bridge(language="English", task="transcribe")
        audio, = pipe.call_args.args
        self.assertEqual(audio["sampling_rate"], 16000)
        self.assertEqual(audio["array"].dtype, np.float32)
        np.testing.assert_array_equal(audio["array"], [-1, 0, 0.5, 32767 / 32768])
        self.assertEqual(pipe.call_args.kwargs, {})
        self.assertEqual(result["text"], "synthetic transcript")
        self.assertEqual(result["metadata"]["adapter"], "transformers-asr")
        self.assertEqual(float(result["metadata"]["duration_seconds"]), 4 / 16000)

    def test_multilingual_whisper_uses_tokenizer_prompt_ids_on_pipeline_device(self):
        pipe = self.use_pipeline(multilingual=True)
        prompt_ids = pipe.tokenizer.get_prompt_ids.return_value
        self.call_bridge(language="German", task="translate", initial_prompt="Test vocabulary")
        pipe.tokenizer.get_prompt_ids.assert_called_once_with("Test vocabulary", return_tensors="pt")
        prompt_ids.to.assert_called_once_with("cpu")
        self.assertEqual(pipe.call_args.kwargs, {"generate_kwargs": {
            "task": "translate", "language": "German", "prompt_ids": prompt_ids.to.return_value,
        }})

    def test_english_whisper_rejects_translation(self):
        pipe = self.use_pipeline()
        with self.assertRaisesRegex(ValueError, "English-only Whisper"):
            self.call_bridge(task="translate")
        pipe.assert_not_called()

    def make_whisper_test(self):
        authorization = self.model / "whisper-serving-test.json"
        authorization.write_text('{"active":true}')
        return {
            "approval_file": str(authorization),
            "approval_sha256": hashlib.sha256(authorization.read_bytes()).hexdigest().upper(),
            "held_out_audio_sha256": hashlib.sha256(self.audio.read_bytes()).hexdigest().upper(),
            "deployment_id": "test-attempt",
            "adapter_sha256": "A" * 64,
            "checkpoint_sha256": "B" * 64,
            "language": "en",
        }

    def test_explicit_whisper_test_returns_the_exact_approved_identity(self):
        pipe = self.use_pipeline(multilingual=True)
        graft = self.make_whisper_test()
        receipt = self.call_bridge(adapter="transformers-asr", language="en", graft_whisper_lora_test=graft)
        self.assertEqual(receipt["metadata"]["graft_whisper_test_deployment_id"], graft["deployment_id"])
        self.assertEqual(receipt["metadata"]["graft_whisper_test_approval_sha256"], graft["approval_sha256"])
        self.assertEqual(receipt["metadata"]["graft_whisper_test_adapter_sha256"], graft["adapter_sha256"])
        self.assertEqual(receipt["metadata"]["graft_whisper_test_checkpoint_sha256"], graft["checkpoint_sha256"])
        self.assertEqual(pipe.call_args.kwargs, {"generate_kwargs": {"task": "transcribe", "language": "en"}})
        self.write_wave((0, 0, 0, 0))
        with self.assertRaisesRegex(ValueError, "exact held-out recording"):
            self.call_bridge(adapter="transformers-asr", language="en", graft_whisper_lora_test=graft)
        pipe.assert_called_once()

    def test_revoke_whisper_test_while_inference_is_running(self):
        pipe = self.use_pipeline(multilingual=True)
        graft = self.make_whisper_test()

        def revoke(*args, **kwargs):
            Path(graft["approval_file"]).write_text('{"active":false}')
            return {"text": "must not be returned"}

        pipe.side_effect = revoke
        with self.assertRaisesRegex(ValueError, "revoked"):
            self.call_bridge(adapter="transformers-asr", language="en", graft_whisper_lora_test=graft)
        with self.assertRaisesRegex(ValueError, "revoked"):
            self.call_bridge(adapter="transformers-asr", language="en", graft_whisper_lora_test=graft)
        pipe.assert_called_once()

    def test_whisper_test_keeps_separate_cache_from_ordinary_asr(self):
        baseline, adapted = object(), object()
        graft = self.make_whisper_test()
        with patch.object(bridge, "_MODEL_CACHE", {}), patch.object(bridge, "_load_asr_pipeline", side_effect=[baseline, adapted]) as load:
            self.assertIs(bridge._get_or_load_pipeline("asr", str(self.model), False, "cpu", True)[0], baseline)
            self.assertIs(bridge._get_or_load_pipeline("asr", str(self.model), False, "cpu", True, graft_whisper_lora_test=graft)[0], adapted)
            self.assertIs(bridge._get_or_load_pipeline("asr", str(self.model), False, "cpu", True)[0], baseline)
            self.assertIs(bridge._get_or_load_pipeline("asr", str(self.model), False, "cpu", True, graft_whisper_lora_test=graft)[0], adapted)
            self.assertEqual(load.call_count, 2)
            Path(graft["approval_file"]).write_text('{"active":false}')
            with self.assertRaisesRegex(ValueError, "revoked"):
                bridge._get_or_load_pipeline("asr", str(self.model), False, "cpu", True, graft_whisper_lora_test=graft)
        self.assertEqual(load.call_count, 2)

    def test_ctc_transcribes_without_generation_options(self):
        pipe = self.use_pipeline(model_type="wav2vec2")
        self.call_bridge()
        self.assertEqual(pipe.call_args.args[0]["sampling_rate"], 16000)
        self.assertEqual(pipe.call_args.kwargs, {})
        pipe.reset_mock()
        with self.assertRaisesRegex(ValueError, "require a compatible Whisper model"):
            self.call_bridge(task="translate")
        pipe.assert_not_called()

    def test_other_sampling_rate_keeps_existing_decoder_path(self):
        pipe = self.use_pipeline(model_type="wav2vec2", rate=8000)
        self.call_bridge()
        pipe.assert_called_once_with(str(self.audio))

    def test_non_browser_pcm_uses_the_optional_audio_probe(self):
        pipe = self.use_pipeline(model_type="wav2vec2", rate=8000)
        self.write_wave((0,) * 8000, rate=8000)
        sample_info = SimpleNamespace(duration=1, format="WAV", subtype="PCM_16", channels=1, samplerate=8000)
        soundfile = SimpleNamespace(info=Mock(return_value=sample_info))
        with patch.dict(sys.modules, {"soundfile": soundfile}):
            self.call_bridge()
        soundfile.info.assert_called_once_with(str(self.audio))
        pipe.assert_called_once_with(str(self.audio))

    def test_openai_whisper_keeps_its_native_options(self):
        weights = self.model / "tiny.pt"
        weights.touch()
        model = SimpleNamespace(transcribe=Mock(return_value={"text": "upstream transcript"}))
        whisper = SimpleNamespace(load_model=Mock(return_value=model))
        with patch.dict(sys.modules, {"whisper": whisper}):
            result = self.call_bridge(adapter="openai-whisper", runtime_model_name="tiny", cache_models=False,
                                      initial_prompt="A name", language="de", task="translate")
        whisper.load_model.assert_called_once_with(str(weights), device="cpu")
        np.testing.assert_array_equal(model.transcribe.call_args.args[0], [-1, 0, 0.5, 32767 / 32768])
        self.assertEqual(model.transcribe.call_args.kwargs, {
            "fp16": False, "task": "translate", "language": "de", "initial_prompt": "A name",
        })
        self.assertEqual(result["text"], "upstream transcript")

    def test_rejects_truncated_pcm_and_configured_limits_before_loading_model(self):
        loader = self.stack.enter_context(patch.object(bridge, "_get_or_load_pipeline"))
        with self.assertRaisesRegex(ValueError, "configured size limit"):
            self.call_bridge(maximum_input_bytes=1)
        self.audio.write_bytes(self.audio.read_bytes()[:-2])
        with self.assertRaisesRegex(ValueError, "truncated PCM WAV"):
            self.call_bridge()
        self.write_wave((0,) * 16001)
        with self.assertRaisesRegex(ValueError, "configured duration limit"):
            self.call_bridge(maximum_audio_seconds=1)
        self.write_wave(())
        with self.assertRaisesRegex(ValueError, "no decodable duration"):
            self.call_bridge()
        loader.assert_not_called()


if __name__ == "__main__":
    unittest.main(argv=[sys.argv[0]], testRunner=unittest.TextTestRunner(stream=sys.stdout, verbosity=2))
'@
$fixture | & $PythonExecutable -B - $bridge $scratch
if ($LASTEXITCODE -ne 0) {
    throw "LocalGPT speech recognition regression failed with exit code $LASTEXITCODE."
}
