# LocalGPT 9.0.5 · Dazed Duckling

## .NET 10.0.16 and DevExpress 26.2.3

LocalGPT and its public website use DevExpress Blazor 26.2.3. The app, WebView wrapper and Windows setup use the updated .NET dependencies. The release uses .NET SDK 10.0.405. Version 9.0.4 was skipped.

## macOS installer correction

The Mac downloads from 9.0.3 should be avoided because the Mac installer could leave the application readable only by the system administrator. Installation could finish successfully even though the app would not open from Applications. Codex used a restrictive file creation mask during packaging and missed this in verification. This replacement uses the normal release environment and the same release scripts.

If you installed 9.0.3, quit LocalGPT and use the 9.0.5 installer for your Mac. Open LocalGPT from Applications. Keep your existing application data.

Release text written and contributed by Codex.
