# LocalGPT 9.2.1 · Timorous Tamarin

[Published 30 December 2026](https://github.com/Michi0403/LocalGPT/releases/tag/v9.2.1)

- Separate optional Hyperlight toolchains from the app and make third-party terms visible during setup.

We’re sorry our earlier notices missed components inside the guest images. We reviewed the distribution and added license texts for Markdig, Hyperlight Unikraft and WABT. The Mac license screen and Setup’s `--licenses` option now show the notices. The earlier guest bundles still need a separate source review.

- Download optional guest images from GitHub Container Registry using **Install → Toolchains**. Verify the pinned archive and guest hashes before activating a complete set. Leave the launcher and compiler with the application.
- Omit guest images and Hyperlight NuGet bundles from the application release. Existing verified offline packages remain usable.

- SteamOS started the x64 Flatpak and ran all eight optional guests offline. Linux ARM64 builds were inspected and still need native testing. Keep the supplemental notice file with the optional web server.
