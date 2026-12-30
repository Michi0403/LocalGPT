# Third-party notices

LocalGPT project-owned source is licensed under Apache License 2.0. Third-party components, services, model weights, assets, and generated artifacts remain under their own terms.

## Proprietary components

- **DevExpress Blazor, RichEdit, PivotTable, PDF Viewer, AI Integration, DevExtreme assets, and related packages** — proprietary Developer Express Inc. software. The maintained source build requires an appropriately licensed DevExpress development environment. Current .NET package restore uses NuGet.org; the developer license identity is a separate build-time requirement. This repository does not grant or redistribute a private DevExpress developer license or credential. Any DevExpress runtime redistribution remains governed by DevExpress's own terms.

See `docs/architecture/frontend-and-themes.md`.

## Direct package/runtime dependencies declared by LocalGPT

- .NET / ASP.NET Core / Blazor / SignalR / Entity Framework Core / Microsoft.Extensions.AI / System.CodeDom — Microsoft terms applicable to each package and runtime.
- Azure.AI.OpenAI and Microsoft.Extensions.AI.OpenAI — package licenses plus the configured service/provider terms.
- OllamaSharp — MIT license; Ollama runtime and individual model weights are separately governed.
- Markdig 1.4.0 — BSD-2-Clause. See `third_party/Markdig/LICENSE.txt`.
- MessagePack for C# and SignalR MessagePack protocol support — MIT and applicable Microsoft package licenses.
- SQLitePCLRaw / bundled SQLite native library — upstream package licenses and SQLite public-domain dedication apply as distributed.
- DocFX — MIT-licensed documentation build tool restored through the repository-local .NET tool manifest. It is used to generate HTML/API documentation and a versioned PDF; it is not part of LocalGPT's runtime authority model.

## Included browser/UI assets

- Bootstrap — MIT license.
- Open Iconic icon files — MIT license; its font files are governed by the SIL Open Font License. The repaired source ZIP omits binary font files; license texts and CSS references remain for authorized restoration from upstream/original assets.
- Other image, icon, sample, and font assets already present in the project must be reviewed for provenance before redistribution. Their presence in a working tree does not relicense them under Apache-2.0.

Generated projects or artifacts may add dependencies. Review their manifests, transitive dependency notices, model licenses, and asset provenance before distribution.


## Optional open-source learning sources and game configuration studies

- `id-Software/DOOM` may be downloaded only when a user explicitly selects that optional knowledge source. LocalGPT uses it as a source-code architecture reference for an original ASCII/runtime-class configuration. The original repository's license and notices apply. Commercial DOOM data files, WADs, trademarks, artwork, sounds, levels, and the original engine runtime are not included.
- `lotgd/lotgd` may be downloaded only when a user explicitly selects that optional knowledge source. Its own license and notices apply. LocalGPT's Green Dragon runtime story is an original configuration example and is not an official LOTGD distribution.

LocalGPT is not affiliated with, endorsed by, or sponsored by id Software, ZeniMax, Bethesda, LOTGD, or their contributors. Names are used only to identify optional upstream source references selected by the user.

## Release-documentation PDF tooling

- **PDFsharp 6.2.4 (vendored MIT source)** — original empira Software GmbH source in `third_party/PDFsharp` with full MIT `LICENSE` and provenance notice. The local .NET 10 `PdfSharp`, `PdfSharp.Shared`, and `PdfSharp.System` projects are referenced by `LocalGPT.ReleasePackaging` to merge bounded browser-rendered documentation PDF chunks. No PDFsharp 6.5+ NuGet dependency or PDFsharp license activation is required. It is build/release tooling, not a DevExpress component.
- **qpdf** — Apache-2.0 license. Optional external build-time PDF optimizer when installed; not bundled with LocalGPT.
- **Ghostscript** — AGPL-3.0-or-later. Optional external build-time PDF optimizer when installed; not bundled with LocalGPT. The normal browser-chunk/PDFsharp merge path does not require it.


## Release notice distribution (5.7.7)

`THIRD-PARTY-NOTICES.txt` is the single consolidated, human-readable notice copied
into the application and installer publish payloads and the versioned release
folder, and packed in `LocalGPT.ReleasePackaging.nupkg` under `licenses/`.
The original upstream licenses remain in their source locations. The release
bundle includes the project `LICENSE.MD` separately. The NuGet package
identifies the tool's project-owned code as Apache-2.0 and includes PDFsharp's
original MIT license as a separate NuGet archive entry.
These are distribution safeguards, not certification of all commercial runtime
or transitive asset obligations; review changed dependencies before each release.

## Hyperlight toolchains

The application includes the Hyperlight Unikraft v0.19.1 launcher on supported platforms and WABT 1.0.39 for WebAssembly compilation. The original Apache 2.0 texts are in `third_party/Hyperlight-Unikraft/LICENSE.txt` and `third_party/WABT/LICENSE.txt`. The Apple silicon launcher is signed with the hypervisor entitlement.

The optional guest downloads come from https://github.com/hyperlight-dev/hyperlight-unikraft/tree/v0.19.1/drivers through GitHub Container Registry. They include third-party programs with separate terms. Examples include BusyBox 1.36.1 (GPLv2), glibc (LGPL) and Temurin (GPLv2 with the Classpath Exception for applicable files). See https://busybox.net/license.html and the respective driver definitions. Check component licenses, corresponding source, patches, build scripts and configuration before redistributing any guest image. A download link to a project alone does not provide the corresponding source for a particular binary.

Older releases included guest images. We’re sorry our notices missed those components. The change to optional downloads applies from 9.2.1 onward. Previous bundles still require a separate source and license review.
