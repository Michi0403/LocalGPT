# LocalGPT 7.9.3

- PowerShell development builds keep incremental restore and compilation outputs. Use `-Clean` to explicitly rebuild from clean project outputs.
- The checkout cleanup script reports each removal and summarizes removed, skipped and already absent paths.
- Documentation diagrams preserve explicit line breaks and wrap long labels. The build checks that labels fit inside their boxes at desktop and narrow widths.
- Previously published PDFs are reused only when their documentation inputs match, including diagram sources and renderer code.
- Local AI setup shows which accelerator profiles match detected GPUs and displays the active Python device next to installation controls.
- The AMD ROCm profile installs AMD's pinned source metapackage while continuing to require wheels for the remaining packages.
- DX Functions opens with the paged grid, so large catalogs keep the workbench navigation responsive.
- The DX Functions workbench validates previews without executing them and checks the exact preview fingerprint on execution.
- Install shows Ollama listener addresses and process IDs alongside the saved and verified model folders. You can review and stop an individual Ollama listener with confirmation.
- Guided Ollama pulls use the selected provider endpoint and verify the installed files for local stores. LM Studio downloads use its configured storage, and Install flags a running server on a different port and links to its model folder controls.
