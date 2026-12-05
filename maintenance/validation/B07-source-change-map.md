# Round 3 source change review

These mappings identify acceptance cases for source changes. The validation report records the executed cases and the observed installed versions.

PublisherStudio uses the 5.0.8 documentation checkpoint as the local comparison baseline. The handoff did not name a PublisherStudio baseline.

## LocalGPT

Compared `v7.7.5` with `7c844c5d`.

| Commit | Source change | Acceptance cases |
| --- | --- | --- |
| `1006d72586` | Retry transient macOS disk image verification failures | A01, A02, A03, A04, B01, B02, B03, B04, B05 |
| `8ac2f3066c` | Handle normal macOS quit in LocalGPT 8.2.9 | A01, A02, A03, A04, B01, B02, B03, B04, B05 |
| `abe1b97d39` | Keep the macOS web host alive after launch | A01, A02, A03, A04, B01, B02, B03, B04, B05 |
| `e410207c72` | Add installed-app acceptance handoff for round two | B07 manual review |
| `671db4ffd5` | Refresh documentation for LocalGPT 8.2.7 | B06 |
| `e285f092b9` | Request a visible verdict from the setup reviewer | L01, L03, L05, L06, L07, L11, S01, S02, S02a |
| `4e2755b466` | Refresh documentation for LocalGPT 8.2.6 | B06 |
| `0f916612f1` | Respect confirmed setup scope during final review | L01, L03, L05, L06, L07, L11, S01, S02, S02a |
| `c99cf1bcc7` | Refresh the LocalGPT 8.2.5 documentation bundle | B06 |
| `2d61ebac55` | Bump LocalGPT to 8.2.5 | B07 manual review |
| `c761e0804c` | Carry the confirmed setup choice through verification | L01, L03, L05, L06, L07, L11, S01, S02, S02a |
| `3c5fe4a40d` | Refresh the LocalGPT 8.2.4 documentation bundle | B06 |
| `b0ced987d6` | Prepare LocalGPT 8.2.4 | B07 manual review |
| `288ebcf245` | Save the initial setup choice before the Council proceeds | L01, L03, L05, L06, L07, L11, S01, S02, S02a |
| `d29941f8ed` | Refresh LocalGPT 8.2.3 documentation | B06 |
| `7a90a93c93` | Prepare LocalGPT 8.2.3 | B07 manual review |
| `17c45cce82` | Refresh the original setup starter in upgraded databases | B07, L01, L03, L12, S01, S02, S02a |
| `9024c67f0c` | Refresh LocalGPT 8.2.2 documentation | B06 |
| `7c455f5267` | Prepare LocalGPT 8.2.2 | B07 manual review |
| `1381b3051f` | Run setup guidance through a tool-enabled Council workflow | L01, L03, L05, L06, L07, L11, S01, S02, S02a |
| `7781eefbd0` | Restore the guided setup council workflow | B01, B02, B03, B04, L01, L03, L05, L06, L07, L11, P06, P07, P09, S01, S02, S02a |
| `1e8b70d0e2` | Derive translation languages from complete localization catalogs | L10, P02, W01 |
| `56fb7ef89c` | Keep release runtime selection an array under strict mode | B07 manual review |
| `1f207880b7` | Report provider streams that end without an answer | B07 manual review |
| `d03bf06980` | Bump LocalGPT to 8.2.1 | B07 manual review |
| `52906ba34f` | Keep sandbox input current and continue independent QA checks | L05, L06, L07, L11, S03, S04 |
| `09bd5a8af4` | Store translation placeholder matching in Regex Service | L10, P02, W01 |
| `6d79861e62` | Restore completed Council transcripts from the spooler | B01, B02, B03, B04, L02, L04, L05, L06, L07, L08, L11, LM02, LM03, LM04, P05, P06, P07, P08, P09 |
| `9cfbc7ef7d` | Refresh LocalGPT 8.1.8 release documentation | B06 |
| `cafce79225` | Preserve explicitly selected Council teams in Chat | L05, L06, L07, L11 |
| `eae787b824` | Preserve placeholders in specialist translations | L10, P02, W01 |
| `16809d3b13` | Keep five-system compilation checks in the terminal | L11, S03, S04 |
| `71c4ec1778` | Require running installed apps for five-system acceptance | B07 manual review |
| `77b08cd858` | update docs v8.1.5 | B06 |
| `9a690a694e` | Confirm Steam Deck and MacBook Neo test addresses | B07 manual review |
| `6870b5bcad` | LocalGPT 8.1.6: show model role coverage and benchmark evidence | B06, L01, L03, L05, L06, L07, L08, L09, L11, P06, P07, P09, S01, S02, S02a |
| `d7c714acd9` | Scale LocalGPT PDF chunks by memory range | B06 |
| `4e25c7ff4d` | LocalGPT 8.1.5: serve Story Editor translations over 1-Wire | B06, L10, P02, W01, W02, W03, W04, W05 |
| `90fd995104` | LocalGPT 8.1.4: repair the Council approval form | B06, L05, L06, L07, L11, S06, W04 |
| `d865284f4e` | LocalGPT 8.1.3: fit Council readiness to smaller routes | B06, L05, L06, L07, L11 |
| `b02aa57ac1` | LocalGPT 8.1.2: recover visible Council answers | B06, L02, L04, L05, L06, L07, L08, L11 |
| `b2f7365a27` | LocalGPT 8.1.1: preserve Council discussion within route budgets | B01, B02, B03, B04, B06, L02, L04, L05, L06, L07, L08, L11, LM02, LM03, LM04, P05, P08, P09 |
| `bc70b90918` | LocalGPT 8.1.0: fit Council context and route specialist models | B06, L02, L04, L05, L06, L07, L08, L09, L11, P06, P07, P09 |
| `dda2af72f7` | LocalGPT 8.0.9: honor typed benchmark profile counts | B06, L05, L06, L07, L08, L09, L11, P06, P07, P09 |
| `476243004e` | LocalGPT 8.0.8: recover NUTS transcripts from Chat history | B06, L02, L04, L05, L06, L07, L08, L09, L11, LM02, LM03, LM04, P05, P08, P09 |
| `f80a03aabb` | LocalGPT 8.0.7: explain terminal Council provider failures | B06, L02, L04, L05, L06, L07, L08, L11, S03, S04 |
| `76f4ec473a` | LocalGPT 8.0.6: bound Council roster and planner context | B06, L05, L06, L07, L11, LM02, LM03, LM04, P05, P08, P09 |
| `cda4407e23` | LocalGPT 8.0.5: fix live Council rejoin and benchmark configuration | B06, L05, L06, L07, L08, L09, L11, P06, P07, P09 |
| `24f92d2fef` | Update Docs v8.0.4 | B06 |
| `15ca3e9909` | Prepare LocalGPT 8.0.4 macOS release signing | A01, A02, A03, A04, B01, B02, B03, B04, B05, B06, L11, S06, W04 |
| `ec4f4f0152` | LocalGPT 8.0.3 checkpoint for Council preset input | B06, L05, L06, L07, L11 |
| `d8ca8b8495` | LocalGPT 8.0.2 checkpoint for Council in Chat | B06, L05, L06, L07, L11, P06, P07, P09 |
| `b2219952c6` | LocalGPT 8.0.1 checkpoint for Stable Video Diffusion | B06, LM02, LM03, LM04, P05, P08, P09 |
| `f6b2321463` | LocalGPT 8.0.0 checkpoint for the Council workspace | B06, L05, L06, L07, L08, L09, L11, P06, P07, P09 |
| `0429e2d0f0` | LocalGPT 7.9.9 checkpoint for Ollama benchmark capabilities | B06, L02, L04, L05, L06, L07, L08, L09, L11, P06, P07, P09 |
| `5dc65d3710` | LocalGPT 7.9.8 checkpoint for durable media delivery | B06, L05, L06, L07, L11, LM02, LM03, LM04, P05, P08, P09, W01, W02, W03, W04, W05 |
| `66e6e67585` | Fix LocalGPT parallel Visual Studio solution builds | B01, B02, B03, B04, B06 |
| `0e530b2f79` | LocalGPT 7.9.6 checkpoint: verify generated media delivery | B06, L08, L09, LM02, LM03, LM04, P05, P08, P09, W01, W02, W03, W04, W05 |
| `f185af9760` | Fix source closure checks in nested checkouts | B07 manual review |
| `3f3c14bfe8` | Add a Windows terminal launcher for build cleanup | A01, A02, A03, A04, B01, B02, B03, B04, B05, L08, L09, L11, S03, S04 |
| `f5cc8105d6` | Freeze and identify versioned NUTS assessment scenarios | L05, L06, L07, L08, L09, L11, P06, P07, P09 |
| `4c643a0a53` | Complete PublisherStudio goals from exact receiver outcomes | L08, L09 |
| `bab0c2f161` | Apply provider host edits before testing or saving | L01, L03, L08, L09, S01, S02, S02a |
| `e400650ac1` | Reconcile exact PublisherStudio document creation receipts | L08, L09, W01, W02, W03, W04, W05 |
| `55d4247924` | Register approved WAV output for PublisherStudio delivery | LM02, LM03, LM04, P05, P08, P09, W01, W02, W03, W04, W05 |
| `19410fab21` | Keep cleanup previews running while build paths change | B01, B02, B03, B04 |
| `dcc887bad9` | Rejoin authenticated PublisherStudio StoryEditor receipts | L08, L09, W01, W02, W03, W04, W05 |
| `a2fd6e7e90` | Fix LocalGPT macOS browser paths and PDF batch sizing | B06 |
| `272260ac82` | Prepare LocalGPT 7.9.5 and repair macOS release staging | A01, A02, A03, A04, B01, B02, B03, B04, B05, B06, L11, S06, W04 |
| `1c61ae54a7` | Preserve NUTS task evidence and scope delivery receipts | L01, L03, L05, L06, L07, L08, L09, L11, P06, P07, P09, S01, S02, S02a, W01, W02, W03, W04, W05 |
| `36583fa8c5` | Load PowerShell hashing for full release fingerprints | B06 |
| `3f49d5f943` | Record live exact-pair Ollama serving failures | L02, L04, L05, L06, L07, L08, L09 |
| `c4b6808008` | Verify LocalGPT package notices without PowerShell module autoloading | B01, B02, B03, B04, B06 |
| `eb4281506e` | Record NUTS acceptance results and remaining gates | L08, L09 |
| `6f8d155d97` | Correct NUTS benchmark scoring and preserve task evidence in 7.9.4 | B06, L05, L06, L07, L08, L09, L11, P06, P07, P09 |
| `a23673845b` | Wait for the Mermaid layout probe on elapsed time | B06 |
| `6c4122912e` | Use Chat Configuration model selections in AI Council | L05, L06, L07, L11 |
| `d0389fca81` | Fix Windows wrapper publish and documentation cache paths | B01, B02, B03, B04, B06 |
| `fd846b0095` | Validate the installer assembly from its publish profile | A01, A02, A03, A04, B03, B05 |
| `f42a66e32a` | Isolate LocalGPT PowerShell builds from concurrent artifacts | B01, B02, B03, B04, B06 |
| `2bd977720b` | Show remote Ollama inventory and fix MMS speech generation | L02, L04, L05, L06, L07, L08, P06, P07, P09 |
| `2f626ce5dd` | Resume macOS notarization without blocking runtime packaging | A01, A02, A03, A04, B01, B02, B03, B04, B05, L11, S06, W04 |
| `6ba5ed1548` | LocalGPT 7.9.3 | B01, B02, B03, B04, B06, L01, L02, L03, L04, L05, L06, L07, L08, P06, P07, P09, S01, S02, S02a |
| `c1ced1d8c6` | build: load the checksum command for Hyperlight provisioning | L10, L11, LM01, P04, S03, S04, W02 |
| `b14944ebd1` | build: add opt-in cleanup for generated build files | B01, B02, B03, B04 |
| `a663428408` | docs: archive LocalGPT release notes and refresh macOS setup | A01, A02, A03, A04, B01, B02, B03, B04, B05, B06, L01, L02, L03, L04, L05, L06, L07, L08, L09, L11, LM02, LM03, LM04, P05, P08, P09, S01, S02, S02a |
| `c8f74cbe57` | docs: detail LocalGPT 7.9.2 Unruffled Uakari changes since 7.8.2 | B06 |
| `6a6e608d83` | build: restore pinned .NET tools before compilation | B01, B02, B03, B04 |
| `71fe1eddf0` | release: LocalGPT 7.9.2 - Unruffled Uakari | B06 |
| `b7fa6b2f04` | fix(build): preserve NuGet feeds and narrow build cleanup | B07 manual review |
| `a084a65dbc` | Preserve Ollama JSON answers after tool recovery | L02, L04, L05, L06, L07, L08 |
| `53c1387408` | Fix runtime plugin service scope during startup | B07 manual review |
| `6d9b184273` | docs: refresh the LocalGPT 7.9.1 Pages snapshot | B07 manual review |
| `274a8791b4` | release: LocalGPT 7.9.1 - Unruffled Uakari | B06, L01, L03, L05, L06, L07, L08, L09, L11, P06, P07, P09, S01, S02, S02a |
| `7b3b6a9c0a` | docs: refresh the LocalGPT 7.9.0 handbook and Pages snapshot | B06 |
| `5c1fc3bb68` | fix: keep seeded game Council workflows model neutral | B06, L05, L06, L07, L11 |
| `d432dfeaa6` | release: LocalGPT 7.9.0 - Unruffled Uakari | B06, B07, L01, L03, L05, L06, L07, L11, L12, LM02, LM03, LM04, P05, P08, P09, S01, S02, S02a, W01, W02, W03, W04, W05 |
| `cdb6908140` | release: LocalGPT 7.8.9 - Unruffled Uakari | A01, A02, A03, A04, B01, B02, B03, B04, B05, B06, L01, L03, S01, S02, S02a, W01, W02, W03, W04, W05 |
| `8747ee6b03` | release: LocalGPT 7.8.8 - Unruffled Uakari | B06, L01, L03, L05, L06, L07, L08, L09, L10, L11, LM01, P04, P06, P07, P09, S01, S02, S02a, W01, W02, W03, W04, W05 |
| `f8ad82f39b` | Report completed Publisher media requests without files | LM02, LM03, LM04, P05, P08, P09, W01, W02, W03, W04, W05 |
| `1d99f64134` | Fix Publisher media Council selection and artifact previews | L05, L06, L07, L11, LM02, LM03, LM04, P05, P08, P09 |
| `e02a8b3b37` | Show Hugging Face download progress during setup | L01, L03, S01, S02, S02a |
| `57d77f00e0` | Repair LocalGPT setup, benchmark evidence, and training workflows | L01, L03, L05, L06, L07, L08, L09, L10, L11, LM01, LM02, LM03, LM04, P04, P05, P06, P07, P08, P09, S01, S02, S02a, W02 |
| `edd4932562` | Route Chat media attachments through approved organic work | L05, L06, L07, L11, LM02, LM03, LM04, P05, P08, P09, W01, W02, W03, W04, W05 |
| `07455cc2ac` | Show measured NUTS benchmark profiles in role review | L05, L06, L07, L08, L09, L11, P06, P07, P09 |
| `78a8eddd78` | Keep hot-seat Council teams out of automatic routing | L05, L06, L07, L11 |
| `95838325e1` | Show request identifiers on LocalGPT approval cards | L11, S06, W04 |
| `b9c4a19fe6` | Ask approval before adding NUTS model assignments | B06, L05, L06, L07, L08, L09, L11, P06, P07, P09, S06, W04 |
| `60a3900527` | Resolve implicit roles when copying supplied Council presets | L05, L06, L07, L11 |
| `582dcf1b47` | Register and report SDK upgrades when saving toolchains | L01, L03, S01, S02, S02a |
| `b2677ec7d2` | Validate discovered peer payloads and retain generated artifacts | L05, L06, L07, L11, W01, W02, W03, W04, W05 |
| `e706f04a21` | Resolve first-run preset routes after provider discovery | L02, L04, L05, L06, L07, L08 |
| `3a442ababb` | Fix first-run Council benchmark preset selection | L05, L06, L07, L08, L09, L11 |
| `0464eafa7f` | Benchmark default Council teams and rank measured role defaults | L05, L06, L07, L08, L09, L11 |
| `e701d5135c` | Deliver approved PublisherStudio PDFs to the originating Chat | L02, L04, L05, L06, L07, L08, L11, W01, W02, W03, W04, W05 |
| `2217a6b6bc` | Upgrade LocalGPT to DevExpress 26.1.6 | A01, A02, A03, A04, B01, B02, B03, B04, B05, B06, L05, L06, L07, L11 |
| `54040131dc` | Release LocalGPT 7.8.7 Unruffled Uakari | B06, L08, L09 |
| `4c9d075027` | Review provider LoRA revisions against held-out Council roles | B07, L05, L06, L07, L08, L09, L10, L11, L12, LM01, P04, P06, P07, P09, W02 |
| `fad3d0aedc` | Guide Neural Training Council from measured gaps and approved sources | L02, L04, L05, L06, L07, L08, L09, L11 |
| `da9545122c` | Benchmark measured Council roles with NUTS scenarios | L05, L06, L07, L08, L09, L11, P06, P07, P09 |
| `13591c8438` | Generate Council SLNX files with the .NET toolchain | L01, L03, L05, L06, L07, L11, S01, S02, S02a |
| `0dbcb89e8d` | Fix LocalGPT Chat and Council session isolation | L05, L06, L07, L11 |
| `83019e8fd0` | test | B06, L02, L04, L05, L06, L07, L08, L11 |
| `f207989993` | release: LocalGPT 7.8.4 - Understated Uakari | B06, L05, L06, L07, L11 |
| `47a8e9d3c4` | Revert "release: LocalGPT 7.8.4 - Understated Uakari" | B06, B07, L05, L06, L07, L11, L12 |
| `80ae400ab6` | release: LocalGPT 7.8.4 - Understated Uakari | B06, B07, L05, L06, L07, L11, L12 |
| `07c7446a40` | release: LocalGPT 7.8.3 - Underwhelming Urchin | B06, L05, L06, L07, L11 |
| `81778156c7` | release: LocalGPT 7.8.2 - Inadequate Iguana | B06 |
| `3c53d4a1d7` | trying fix certain missing media types + adding previews in chat | B06, L01, L03, L05, L06, L07, L11, LM02, LM03, LM04, P05, P08, P09, S01, S02, S02a, W01, W02, W03, W04, W05 |
| `93a79b4034` | LocalGPT 7.8.1 - Adequate Armadillo: verified PublisherStudio media/export files | B06, L05, L06, L07, L11, LM02, LM03, LM04, P01, P05, P08, P09, W01, W02, W03, W04, W05 |
| `e1a3647f93` | gpt test | L05, L06, L07, L11 |
| `a3598a4083` | Finalize LocalGPT 7.8.0 - Passable Pangolin | B06, L05, L06, L07, L11 |
| `f2e6895fc3` | Use advertised PublisherStudio capabilities for Council exports | L05, L06, L07, L11, P01, P09, W01, W02, W03, W04, W05 |
| `f4b1c002f5` | Release LocalGPT 7.8.0 - Passable Pangolin | B06, L02, L04, L05, L06, L07, L08, L11 |
| `0643a497bc` | Release LocalGPT 7.7.9 with compatible PublisherStudio documents | B06, W01, W02, W03, W04, W05 |

## PublisherStudio

Compared `e96f3e90` with `005c5a12`.

| Commit | Source change | Acceptance cases |
| --- | --- | --- |
| `005c5a1297` | Handle normal macOS quit in PublisherStudio 5.2.2 | A01, A02, A03, A04, B01, B02, B03, B04, B05 |
| `d174be382f` | Repair the standalone DivStudio export test fixture | P01, P06, P07, P09 |
| `64f1342b63` | Refresh the PublisherStudio 5.2.1 documentation bundle | B06 |
| `55ba3c40cc` | Prepare PublisherStudio 5.2.1 | A01, A02, A03, A04, B03, B05 |
| `a49bf70681` | Use supported application cultures in Story Editor translation | L10, P02, W01 |
| `2192d47621` | Bump PublisherStudio to 5.2.0 | A01, A02, A03, A04, B03, B05 |
| `62bcc40399` | Show the outcome of 1-Wire workbook edits | P03, P06, W01, W02, W03, W04, W05 |
| `4ac3147659` | Keep source media trim in sync with its timeline segment | LM02, LM03, LM04, P01, P05, P06, P07, P08, P09 |
| `eef4b3e9cd` | Reject WAV recordings without audio samples | A01, A02, A03, A04, B03, B05, LM02, LM03, LM04, P01, P05, P08, P09 |
| `72cfecc752` | Refresh PublisherStudio 5.1.8 release documentation | B06 |
| `2589a283b3` | Center exported presentations in narrow viewports | A01, A02, A03, A04, B03, B05, P01, P06, P07, P09 |
| `c0d35b91ad` | Preserve page breaks and sheet sizes in publication print | A01, A02, A03, A04, B03, B05, P01, P09 |
| `e4575b026d` | Embed DevExtreme icon fonts in offline exports | A01, A02, A03, A04, B03, B05, L08, L10, P01, P09, S05 |
| `53573f121e` | Verify PublisherStudio 1-Wire links before reporting connected | A01, A02, A03, A04, B03, B05, W01, W02, W03, W04, W05 |
| `bf6c59734e` | Export the active PublisherStudio page as an image | A01, A02, A03, A04, B03, B05, P01, P09 |
| `c8c7dd0046` | Update Docs v512 | B07 manual review |
| `a77e9d15b6` | PublisherStudio 5.1.3: size AI Chat to fixed panels | A01, A02, A03, A04, B03, B05, B06, P06, P07, P09 |
| `4ec06fbbb8` | Scale PublisherStudio PDF chunks by memory range | B06 |
| `9933fe0bfa` | PublisherStudio 5.1.2: fix numeric canvas sizing | A01, A02, A03, A04, B03, B05, B06, P06, P07, P09 |
| `019e87322a` | PublisherStudio 5.0.11: make AI Chat resizable on phone canvases | A01, A02, A03, A04, B03, B05, B06, P06, P07, P09 |
| `94a0fed31f` | PublisherStudio 5.0.10: translate Story Editor selections over 1-Wire | A01, A02, A03, A04, B03, B05, B06, L10, P02, W01, W02, W03, W04, W05 |
| `ca197ed51b` | PublisherStudio 5.0.9: version the AI Chat preview repair | A01, A02, A03, A04, B03, B05, B06, P06, P07, P09 |
| `f4984f2890` | Fix the PublisherStudio AI Chat preview layout | P06, P07, P09 |
| `f6fa894443` | Refresh the AI Chat preview when provider settings change | P06, P07, P09 |
