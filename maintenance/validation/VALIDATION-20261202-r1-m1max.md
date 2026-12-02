# M1 Max acceptance · 20261202-r1

## Environment

- MacBook Pro (MacBookPro18,4), Apple M1 Max, 10 CPU cores, 24 GPU cores, 32 GB unified memory.
- macOS 27.2.1 (26B131), arm64, native RID `osx-arm64`. Microsoft Edge 158.0.4370.45.
- Starting free space 141 GiB on the repository volume and 290 GiB on the isolated checkout volume.
- .NET 10.0.404, MSBuild 18.9.15.53019, PowerShell 7.6.5, Node 24.20.0, Python 3.14.7.
- Both apps were running at the start of the session. Installed version agrees between each app's Help page and its `/Applications` bundle metadata. Startup timing, launcher invocation history, and binary build commit remain unverified.
- Run ID selected on this machine. Source bases are the locally available `origin/main` tips and await coordinator comparison. QA branches were created in isolated local clones because the primary repositories' Git metadata was read-only.

## Source and installed app

- QA branch `codex/qa/20261202-r1/m1max`. Source base `77b08cd858fc317db9806411baead57d57063048`. The installed LocalGPT 8.1.6 uses loopback port 65290.
- Companion report on the same local QA branch in the [PublisherStudio checkout](/private/tmp/publisherstudio-qa-20261202-r1/maintenance/validation/VALIDATION-20261202-r1-m1max.md).

## Case evidence

| Case | Mode | Status | UI steps and observed result |
| --- | --- | --- | --- |
| B05 | installed | Pending | Already-running web app showed Help and working navigation. Bundle version agrees. Native install, update and timed startup remain open. |
| B06 | installed | Pending | Opened and closed the Help HTML and PDF viewers in Edge. The HTML home page showed 8.1.6, chapter links and diagram labels. Fresh builds and layout gates remain open. |
| L01 | installed | Pending | Install → AI providers reported 110 model tags on loopback Ollama. The 110 models under its OpenAI-compatible alias are the same instance. Separate LM Studio port 1234 refused the connection. The RTX 3060 address returned ‘No route to host’. No additional endpoint was saved. Other tests remain open. |
| W01 | installed | Fail | LocalGPT received `localgpt.text.translate` and recorded the one-use approval as consumed (short request ID `5b6c0747`). PublisherStudio received a German result from `translategemma:27b` (Ollama). Number 12 and the line break survived. `{name}` became `{Name}`. The result was inserted and a native publication saved. |
| W04 | installed | Pending | LocalGPT listed one historical encrypted PublisherStudio trust record dated through 14 November 2026 and zero active connections. PublisherStudio initially reported saved trust and disconnected transport. Its Connect control opened a linked session against the existing LocalGPT loopback origin. An existing frontend link approval and the actual W01 request established traffic. Restart and recovery cases remain open. |
| B01 | source | Pending | Awaiting execution. |
| B02 | source | Pending | Awaiting execution. |
| B03 | source | Pending | Awaiting execution. |
| B04 | source | Pending | Awaiting execution. |
| B07 | source | Pending | Awaiting execution. |
| L02 | installed | Pending | Awaiting execution. |
| L03 | installed | Pending | Awaiting execution. |
| L04 | installed | Pending | Awaiting execution. |
| L05 | installed | Pending | Awaiting execution. |
| L06 | installed | Pending | Awaiting execution. |
| L07 | installed | Pending | Awaiting execution. |
| L08 | installed | Pending | Awaiting execution. |
| L09 | installed | Pending | Awaiting execution. |
| L10 | installed | Pending | Awaiting execution. |
| L11 | installed | Pending | Awaiting execution. |
| L12 | installed | Pending | Awaiting execution. |
| LM01 | installed | Pending | Awaiting execution. |
| LM02 | installed | Pending | Awaiting execution. |
| LM03 | installed | Pending | Awaiting execution. |
| LM04 | installed | Pending | Awaiting execution. |
| W02 | installed | Pending | Awaiting execution. |
| W03 | installed | Pending | Awaiting execution. |
| W05 | installed | Pending | Awaiting execution. |

W01 input was the two-line synthetic fixture `The observatory opens at sunrise. Bring a warm jacket.` followed by `Bring 12 sample cards for {name}.` The returned lines were `Das Observatorium öffnet bei Sonnenaufgang. Bringen Sie eine warme Jacke mit.` and `Bringen Sie 12 Musterkarten für {Name} mit.`
