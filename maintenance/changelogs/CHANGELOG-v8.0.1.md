# LocalGPT 8.0.1

- Uses float16 weights for Stable Video Diffusion when the selected GPU would otherwise use bfloat16. This lets the released Diffusers pipeline handle its float32 VAE image input.
- Verified full-weight image-to-video on an AMD Radeon RX 7900 XTX through LocalGPT’s managed ROCm runtime. PublisherStudio imported and served the resulting MP4 with the same SHA-256 digest.
