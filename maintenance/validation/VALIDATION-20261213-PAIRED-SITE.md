# LocalGPT and PublisherStudio public website

## Website 1.2.0 on December 13

The new package contains 225 files. Its SHA-256 is `30C51E85D949C127DBFAB20EE2AAF7ABFCE5FF78529C35C9CD51F3467D1DBA84`. The previous package remains available for rollback. Only the dedicated subdomain changed. The application, startup file and public directory were switched together.

- The published [feature galleries and Council results](ACORN-ZERG-CHECKPOINT.md#product-galleries-and-council-results-at-2038-utc) use a reviewed snapshot from 20:32 UTC. The live page rendered 160 configurations across 35 columns, with 5,600 result cells in total.
- The paired HTTPS test compared 15 screenshots, both static sample websites, seven DocFX documents, the Council JSON, scripts, theme and icon with the release. All matched. The proxy uses `application/javascript` where the local server uses `text/javascript`. The test permits either for scripts, rejects an HTML response and still compares every byte.
- Both product pages returned the expected security headers. Their stylesheets, including the DevExpress theme, matched the packaged copies. The 14 installer links and digests agreed with the two release catalogs. Following those links verified response sizes only. The private catalog and application assembly returned HTTP 404.
- The local publication and rollback suite passed, including write refusal, wrong-project links, archive traversal, duplicate entries and tampering. The desktop applications and public installers did not change.

## Website 1.1.0

This release changes the separate website, packaging, operator instructions and verification. The LocalGPT desktop application remains 8.6.2. The public website uses .NET 10, ASP.NET Core Razor components with static rendering and DevExpress Blazor. It is independent of both application hosts.

- LocalGPT uses the root path with the [8.4.0 release](https://github.com/Michi0403/LocalGPT/releases/tag/v8.4.0) and 2,205 allowed documentation files.
- PublisherStudio uses `/publisherstudio` with the [5.3.0 release](https://github.com/Michi0403/BlazorPublisher/releases/tag/v530) and 946 allowed documentation files. The reviewed Pages archive came from the paired checkout at 2a433a90.
- Each product has seven direct download links. GitHub release metadata agreed with the separately downloaded checksum lists for all 40 LocalGPT and 25 PublisherStudio entries. The installer binaries were not downloaded for independent verification.
- A local HTTP test on the packaged site found both release menus, a 64-character hash disclosure and working navigation between products at 390 pixels. The two pages showed the correct distinct versions without horizontal overflow. Opening the pairing guide from the LocalGPT page reached the bundled PublisherStudio 1-Wire article.
- The independent test harness passed same-name download isolation, wrong-project link rejection, public GET and HEAD, write refusal, byte ranges, private file exclusions, local digest checks, approved release selection and rollback, and unsafe archive rejection.
- The combined ZIP was 53,607,784 bytes with digest `AB9D625CFDDA63B80C15856107E5BB49323841073FB596794C8E5BDE3593974E`. Its 189 entries matched the locally staged deployment Git tree byte for byte. This checksum belongs to that specific build. ZIP timestamps may change when rebuilding.

### Paired release check

The [read-only check](../../docs/guide/managed-ssh.md#stage-a-paired-website-in-plesk-file-manager) verified the combined package on loopback. It matched each of the 14 installer links to its digest on the same card and compared seven DocFX documents, the stylesheet and icon to the actual build. Substituting incorrect hashes in a disposable reference catalog returned a failure. The separate public site and selector regression tests passed again.

The combined release was staged and extracted privately with replacement disabled. The hosting panel accepted the application root and startup DLL. It reported a routing prerequisite for enabling .NET. The inactive document root returned HTTP 403, so the prior document root was restored and its original page verified over HTTPS. After the operator approved the dedicated subdomain change, the proxy setting was saved and independently reopened. The public directory was set to the release's `wwwroot` and the .NET application was enabled. No routing changes were made to the primary website, other subdomains, DNS or mail.

### Public verification on December 13

- The [shared site commit](https://github.com/Michi0403/LocalGPT/actions/runs/49142570797) passed all three jobs with four retained artifacts.
- The paired HTTPS check succeeded on the live application. Both product pages, the seven expected DocFX pages, the stylesheet and icon returned successfully. The public HTML paired each of the 14 download links with its expected digest. The Office White DevExpress stylesheet and the site stylesheet matched the staged bytes on both pages.
- Following the installer links for response metadata gave the catalog byte counts for all seven LocalGPT and seven PublisherStudio files. This verified availability and size. The installer bodies were not independently hashed.
- Direct GET requests for `/LocalGPT.Public.dll` and `/catalog.json` returned 404. The two product pages supplied the configured frame and content type protections.
- Edge initially displayed a cached placeholder. A hard refresh showed the LocalGPT page. Navigation to PublisherStudio, the bundled LocalGPT and 1-Wire article, and back to the LocalGPT homepage succeeded.
- The transport was Plesk File Manager. No SSH account or production deployment credentials were configured. The pre-deployment paths and rollback procedure are recorded privately alongside the build.

See [deployment instructions](../../docs/guide/managed-ssh.md#manual-plesk-git-staging). Keep all site files outside the document root except for `wwwroot` contents. No production settings, keys or host identifiers are included here.
