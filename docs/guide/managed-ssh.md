# Managed SSH and SFTP

Use **Ubuntu and Plesk operations** in the Council to plan a check or transfer. The SSH and SFTP protocol expert prepares the request. A reviewer checks the target and receipt. Each network operation requires one exact decision in **Approvals & team**, including a remote directory listing. Declining a request prevents that dispatch. Recheck server state before repeating an interrupted action.

## Configure an operator-owned profile

SSH is disabled until a valid profile is available in the private LocalGPT host configuration. Set configuration on the LocalGPT machine, outside the public site, project workspaces and chat. The following example uses .NET configuration environment variable names. Replace each placeholder privately.

```text
Ssh__Profiles__website__Host=<operator-managed hostname>
Ssh__Profiles__website__Port=22
Ssh__Profiles__website__UserName=<dedicated unprivileged user>
Ssh__Profiles__website__PrivateKeyPath=<absolute private key path>
Ssh__Profiles__website__HostKeySha256=SHA256:<verified unpadded OpenSSH fingerprint>
Ssh__Profiles__website__RemoteRoot=/srv/localgpt-site/incoming
Ssh__Profiles__website__AllowUpload=false
Ssh__Profiles__website__AllowDownload=false
Ssh__Profiles__website__AllowReload=false
Ssh__Profiles__website__AllowSiteSelection=false
Ssh__Profiles__website__MaxBytes=67108864
```

Obtain the fingerprint through an independently trusted host console. The connection must present that exact host key. Rotate the profile after a verified key change. This version accepts a dedicated noninteractive key file. Keep it outside all transfer directories, with only the owner able to read it. LocalGPT rejects linked key files and Unix keys with group or other permissions. On Windows protect the file with an owner-only ACL. Do not enter credentials, host addresses or shell commands into DX calls.

Use a dedicated staging directory with no other writers or executable web content. Ensure the server account cannot write operator approvals, deployment binaries or web service configuration. Use different aliases and accounts for separate file servers, deployment selection and status checks. Only enable the permissions needed on each one. The alias, host, user, key path, host fingerprint, port, remote directory, permissions and size limit contribute to a profile revision. A configuration change invalidates pending requests for the old revision.

## Operations

Get aliases, revision digests and limits with `GET /api/ssh/profiles` or `ssh.profiles`. This is a local read. All other calls below use POST with a JSON object containing `profile` and `revision` plus the fields shown. These controllers and DX functions share the same dispatcher. Supplying a confirmation field cannot approve the action.

| DX function | API path | Additional fields and result |
| --- | --- | --- |
| `ssh.server.status` | `/api/ssh/server/status` | `check` is `nginx`, `apache2` or `plesk`. Returns the systemd active check or Plesk CLI exit status. |
| `ssh.nginx.reload` | `/api/ssh/nginx/reload` | Runs nginx validation before requesting a reload. Requires existing host permissions. |
| `sftp.list` | `/api/sftp/list` | Returns portable regular file names and sizes in the configured directory. |
| `sftp.upload` | `/api/sftp/upload` | `file` and `sha256`. Checks local bytes, uploaded bytes and remote readback before rename. |
| `sftp.download` | `/api/sftp/download` | `file` and `sha256`. Verifies a temporary copy before placing it in the inbox. |
| `ssh.site.select` | `/api/ssh/site/select` | `sha256` of an independently approved package. Switches the release link on a configured Unix host. |

Create `SshExchange/<alias>/outbox` and `SshExchange/<alias>/inbox` under the application's user data root. Keep them private to the operator. Supply a single portable name beginning with a letter or digit and containing only ASCII letters, digits, dot, underscore and hyphen. Existing files are preserved. Transfers default to 64 MiB with an 8 GiB configurable maximum and a 30-minute deadline. Use an independently verified digest. Check for orphaned partial files after connection loss. Neither upload nor download executes the file.

## Public website

The independent .NET 10 project `src/LocalGPT.Public` uses DevExpress Blazor for the theme and release layout. It serves only GET and HEAD. It has no reference to the LocalGPT host, its database or its SSH service. Use a separate web process with read-only access to the selected release and no SSH credentials.

LocalGPT uses `/` and PublisherStudio uses `/publisherstudio`. Each product has a separate download namespace, GitHub repository, change history and DocFX guide. Review the versioned `catalog.json` and `publisherstudio.json` in the website source. News and change entries are plain text rendered by Razor. The default download link follows GitHub Releases. The bundled DocFX content comes from the reviewed Pages ZIP, whose version is displayed independently. The snapshot stays outside the web root and is read without extracting files. Publish only trusted HTML and scripts.

An optional download entry contains `name`, `label`, `bytes`, `sha256` and `mirror`. For a null mirror, use the published site's private `downloads` directory for LocalGPT and `publisherstudio/downloads` for PublisherStudio. This separation is important for same-name Windows packages. Startup checks its size and digest. Only catalog entries are served, with range support. Use a read-only release directory.

For large files set `mirror` to an HTTPS URL ending in the exact file name. Configure a comma-separated `PublicSite__MirrorHosts` allowlist on the website host and during verification. The project's GitHub release download path is accepted by default. Remote links are checked for allowed destinations. Verify the bytes separately on each mirror before advertising them. Avoid query tokens, credentials, private training examples and unreviewed user submissions.

### Serve installers from the product website

After extracting a reviewed site into a new private application directory, put `site-settings.json` beside `LocalGPT.Public.dll`, outside `wwwroot`. The deployment repository excludes this file. Keep the existing operator details when updating. Enable the local mirror with `{"mirrorReleases":true}`. The worker fetches only numeric release tags from each product's own GitHub repository. It checks the byte count and SHA-256 before moving each download into place. An unavailable file keeps its GitHub link while the worker retries. External mirror hosts remain links.

Browser model downloads have an independent opt-in. Set `"mirrorBrowserModels": true` in the same private settings object. The first 15 reviewed Apache 2.0 GGUF files require about 3.74 GB. Each approved source revision is listed in `wwwroot/models/NOTICE.txt`. Keep that notice and the Apache license with the weights. The service verifies the SHA-256 and length before offering a resumable LocalGPT link. Hugging Face remains available while the mirror is offline. Browser weights, practice examples and trained adapters are separate downloads. User uploads never enter this mirror.

For a release that is already built locally, the operator can place verified files directly in the private `release-files` directory as `<sha256>-<name>` before startup. Grant the application access to this directory. Leave the installer names and digests exactly as listed in the matching catalog. The site checks existing copies at startup and leaves unexpected files unpublished. Compare the primary links, response lengths, ETags and range responses to the reviewed artifacts after deployment. Use the GitHub link in the checksum details as a backup. Run `dotnet run --project tests/PublicSite -c Release -- --check-mirrors <published-folder> <https-origin>` after the mirror finishes. This check also verifies both galleries, DocFX guides, Impressum links and private settings isolation.

Both products link to `/impressum`. The optional settings fields `operator` (name), `address` (lines) and `additionalDetails` (paragraphs) appear publicly as plain text. Supply the applicable provider details for each deployment. Keep the settings outside version control and use only values intended for publication.

### Build and stage

Start from an audited checkout. Use fresh output directories outside the source tree. Replace the sample directories with private operator paths. The packer expects a clean publish output.

```sh
dotnet publish src/LocalGPT.Public/LocalGPT.Public.csproj -c Release -o /private/build/site
dotnet publish src/LocalGPT.SiteDeployment/LocalGPT.SiteDeployment.csproj -c Release -o /private/build/deploy
dotnet /private/build/site/LocalGPT.Public.dll --verify
dotnet /private/build/deploy/LocalGPT.SiteDeployment.dll pack /private/build/site /private/outbox
```

Use the selected alias's outbox in the final command. Review the named `site-<SHA256>.zip`, its size and digest. Submit `sftp.upload` for exactly that name and digest. Check the returned receipt before requesting selection. The deployment utility accepts archives up to 512 MiB and 1 GiB expanded. Keep larger installers, manuals or adapter packages on separately managed download hosts.

### Manual Plesk Git staging

A second transport uses only the public publish output. Restore the two public projects once and run the following command from a trusted checkout. Use a private destination outside the repository and outside any document root.

```sh
pwsh -NoLogo -NoProfile -File build/New-PublicSiteDeployment.ps1 -Destination /private/deployments
```

To serve both guides locally, include `-PublisherDocumentation ../BlazorPublisher/.github/pages/publisherstudio-kawaii-docs.zip`. The script requires the reviewed PublisherStudio 5.3.3 snapshot. To update the guide, review the contents of the new archive and update the SHA-256 pin. Without this optional input, the PublisherStudio page links to the project's published GitHub Pages guide. The paired package serves DocFX at `/docs/` and `/publisherstudio/docs/`. Keep both archives and catalogs outside `wwwroot`.

The script verifies the catalogs and documentation, produces the ZIP described above and records the same files in an independent bare Git repository named `public-site.git`. Each build adds a commit to `codex/public-site`. No source history, SSH service, deployment utility, credentials or application database belongs in that repository. Treat even this compiled output as private until its redistribution and publication are approved.

Use [Plesk's local repository workflow](https://docs.plesk.com/en/administrator-documentation/website-management/git-support/using-a-local-repository/) with manual deployment, no post-deployment command and an empty staging directory outside existing websites. Verify the subscription and test read access with `git ls-remote` before an approved push. Use a credential manager. Never embed credentials in URLs. A 404 from an existing application does not prove a password problem. Check whether Plesk handles the Git path. Plesk documents a [known nginx-only hosting issue](https://support.plesk.com/hc/en-us/articles/13302814442007--BUG-Git-push-via-HTTP-S-to-a-local-Git-repository-in-Plesk-for-Linux-with-Nginx-fails-404-not-found). Review the effects on existing sites before changing any proxy setting.

Use a separate ASP.NET Core 10 host for the public site. Verify `Microsoft.AspNetCore.App 10.x` on the target and configure the application root to the selected publish directory, the document root to its `wwwroot` child and startup to `LocalGPT.Public.dll`. Preserve the previous working build and keep unrelated domains untouched. Check HTTPS, the version, a download, DocFX and the read-only HTTP policy after an authorized restart.

### Stage a paired website in Plesk File Manager

When the subscription has no SFTP access, upload the reviewed ZIP to an empty versioned directory outside every document root. Extract there with overwriting disabled. Check for both catalogs, both DocFX archives, `LocalGPT.Public.dll`, its runtime configuration and the `wwwroot` folder. Keep the prior directory and hosting settings for rollback.

Confirm the .NET 10 runtime and application routing on the dedicated subdomain before switching its public directory. If Plesk requires direct nginx hosting, check the effect of retiring Apache rules on that subdomain with the operator first. Leave the existing website and mail services alone. In the .NET extension use the versioned directory as the application root, `LocalGPT.Public.dll` as the entry point, and only its `wwwroot` child as the document root. An inactive ASP.NET application has no static homepage in that directory.

After activation, run the following from the source checkout. Use the local `webapp` folder created by the packaging script for this exact release. Replace the example origin with the authorized HTTPS origin.

```sh
dotnet run --project tests/PublicSite/PublicSite.csproj -c Release -- --check-paired /private/deployments/release/webapp https://products.example.org/
```

The check reads both product pages, matches each download link and hash on the same card, compares seven guide and API pages with the two archives, and verifies the icon and stylesheet. It follows no redirects and downloads no installers. For a local trial, supply the loopback origin of the packaged server. If activation or verification fails, restore the previous application, routing and document root, then verify the previous page over HTTPS.

### Select and recover

On Ubuntu the separate deployment utility runs under a restricted identity with a dedicated directory layout. Install the trusted utility binaries in `/srv/localgpt-site/bin` with the .NET 10 runtime at `/usr/bin/dotnet`. Keep `incoming`, `approved` and `releases` as real directories beside `bin`. Only the transfer account writes to incoming. Only the independent reviewer writes to approved. Only the selector writes to releases. Grant the web account read access solely to the selected content. Use a host-side command restriction to limit each identity to its purpose.

After reviewing a bundle, the operator can place a regular file named for its uppercase SHA-256 under `approved`, containing that same digest. This separate server authorization remains necessary even after an Inbox decision. Use `ssh.site.select` with the exact digest on the selection profile. The utility checks a private copy, rejects unexpected paths, duplicates and links, and switches `releases/current` atomically. Retain the previous bundle, approval and release until rollback is no longer needed. Re-selecting a previous authorized digest restores its content.

Use the host's supervised service to run `dotnet /srv/localgpt-site/releases/current/LocalGPT.Public.dll` behind the existing Plesk or nginx HTTPS endpoint. Restart the site service after selection, then check the public homepage, DocFX version, download and digest. Selection by itself does not restart a process. An nginx reload only affects nginx. Never expose the private LocalGPT service, deployment tool or release tree as a static directory.
