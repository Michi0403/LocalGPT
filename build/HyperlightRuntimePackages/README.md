# Hyperlight runtime package

This package holds the version-matched Hyperlight Unikraft launcher, eight guest initrds and the WABT compiler for one LocalGPT runtime identifier. The contents under `tools/hyperlight` preserve the application payload layout.

The Hyperlight Unikraft license and the WABT license are included. Guest files come from the pinned platform-specific upstream OCI initrd images and retain the metadata and license files that they contain. See `inputs.json` in the accompanying build artifacts for the upstream input digests. A guest execution test requires the target operating system, CPU architecture and an available hypervisor.

Use the LocalGPT release tooling to restore and verify the exact package version before bundling it into the application.
