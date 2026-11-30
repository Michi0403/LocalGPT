# LocalGPT 7.9.7

- Fixes parallel Visual Studio builds where the solution and the desktop wrapper could compile into the same intermediate server output at once.
- Preserves the shared AnyCPU project configurations while keeping wrapper architecture and runtime identifiers out of shared server and packaging dependencies. The PowerShell publish gate verifies these references.
