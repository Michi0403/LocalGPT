# LocalGPT 8.3.9 · Hyperlight setup and repair

- LocalGPT Setup 5.0.4 verifies the bundled Hyperlight launcher, all eight guest images and the WASI compiler. Setup can restore a matching package directly or use a downloaded package offline.
- The Install workbench shows virtualization prerequisites, can repair the runtime for the current account and runs a Python test guest with an expected output.
- Recovery uses the five SHA-256-pinned packages from the public 8.3.7 release. LocalGPT verifies the recovered files again when it uses them.
- Windows Setup can enable Windows Hypervisor Platform with administrator approval. Linux requires usable KVM, and Apple silicon requires Hypervisor.framework. Native Hyperlight is unavailable on 32-bit Windows and Intel Macs.
