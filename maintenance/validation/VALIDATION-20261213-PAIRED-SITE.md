# LocalGPT and PublisherStudio public website 1.1.0

This release changes the separate website, packaging, operator instructions and verification. The LocalGPT desktop application remains 8.6.2. The public website uses .NET 10, ASP.NET Core Razor components with static rendering and DevExpress Blazor. It is independent of both application hosts.

- LocalGPT uses the root path with the [8.4.0 release](https://github.com/Michi0403/LocalGPT/releases/tag/v8.4.0) and 2,205 allowed documentation files.
- PublisherStudio uses `/publisherstudio` with the [5.3.0 release](https://github.com/Michi0403/BlazorPublisher/releases/tag/v530) and 946 allowed documentation files. The reviewed Pages archive came from the paired checkout at 2a433a90.
- Each product has seven direct download links. GitHub release metadata agreed with the separately downloaded checksum lists for all 40 LocalGPT and 25 PublisherStudio entries. The installer binaries were not downloaded for independent verification.
- A local HTTP test on the packaged site found both release menus, a 64-character hash disclosure and working navigation between products at 390 pixels. The two pages showed the correct distinct versions without horizontal overflow. Opening the pairing guide from the LocalGPT page reached the bundled PublisherStudio 1-Wire article.
- The independent test harness passed same-name download isolation, wrong-project link rejection, public GET and HEAD, write refusal, byte ranges, private file exclusions, local digest checks, approved release selection and rollback, and unsafe archive rejection.
- The combined ZIP was 53,607,784 bytes with digest `AB9D625CFDDA63B80C15856107E5BB49323841073FB596794C8E5BDE3593974E`. Its 189 entries matched the locally staged deployment Git tree byte for byte. This checksum belongs to that specific build. ZIP timestamps may change when rebuilding.

### Paired release check

The [read-only check](../../docs/guide/managed-ssh.md#stage-a-paired-website-in-plesk-file-manager) verified the combined package on loopback. It matched each of the 14 installer links to its digest on the same card and compared seven DocFX documents, the stylesheet and icon to the actual build. Substituting incorrect hashes in a disposable reference catalog returned a failure. The separate public site and selector regression tests passed again.

The combined release was staged and extracted privately with replacement disabled. The hosting panel accepted the application root and startup DLL. It reported a routing prerequisite for enabling .NET. The inactive document root returned HTTP 403, so the prior document root was restored and its original page verified over HTTPS. Activation, host runtime compatibility and independent public readback remain outstanding. Keep the separately hosted primary application and mail configuration intact.

See [deployment instructions](../../docs/guide/managed-ssh.md#manual-plesk-git-staging). Keep all site files outside the document root except for `wwwroot` contents. No production settings, keys or host identifiers are included here.
