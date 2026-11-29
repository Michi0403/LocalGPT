# LocalGPT 7.9.5

- Uses a separate output directory for local-only macOS releases and skips Apple notarization in that mode, including when credentials are configured.
- Starts notarization only after a macOS runtime has finished packaging successfully.
- Compiles the documentation assembly without provisioning guest runtimes. Runtime publishes still provision the guests required by their target.
- Keeps browser diagnostics manifests stable across host locales and excludes Finder metadata from the release source fingerprint.
- Includes the scoped PublisherStudio delivery receipts and preserved benchmark task evidence from the 7.9.5 development checkpoint.
