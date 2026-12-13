# LocalGPT 8.6.2

- Fixed a native PyTorch crash when CPU cleanup attempted to initialize Apple Metal. Eviction now tracks each cached model's actual device.
- Added a file-based learning library for reviewed, immutable adapters and separately approved examples. Temporary image generation can combine one to four compatible Stable Diffusion UNet adapters.
- Added seven installer links checked against published release metadata and the checksum list. The public website can be prepared as an isolated Git deployment or ZIP.
- Added a tool to copy published branch and tag history from a local checkout to an independent bare repository with object verification.

[Learning exchange](../../docs/guide/learning-exchange.md) · [Site deployment](../../docs/guide/managed-ssh.md)
