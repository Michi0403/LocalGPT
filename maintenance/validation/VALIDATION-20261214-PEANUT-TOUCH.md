# Website 1.4.10 · Touch and scrolling

The paired package for LocalGPT and PublisherStudio passed the PublicSite suite on macOS, including the 160 configurations, 35 roles, read-only routes, mirrors, DocFX, range responses, archive containment and rollback. Both product catalogs contained seven installer links.

- In a 390 × 844 phone viewport, WebKit and Edge each generated 16 cues for a 16-word tip. The analyzer measured nonzero samples on the connected output. Tapping the model, replaying, muting, disabling the paw and re-enabling it passed. The entire overlay held its viewport position during grid scrolling and faded after speech. WebKit emitted a mouse move after a touch scroll. Both browsers left the resting paw at the edge after that scroll.
- In Edge the page scrollbar and the two native grid scrollbars, wheel and Page Down all released the mouse overlay. Pointer motion brought it back. The speech test observed 22 consecutive words, with a maximum offset of 53 ms from the audio cues. The drag tests covered scratch gradients on Home and both feature pages in light and dark modes.
- Run `build/Assert-PublicSiteTouch.ps1` with `-FixturePort` and `-Browser webkit` or `-Browser edge`. Use `build/Assert-PublicSiteScroll.ps1` with the same isolated port for the native drag checks.

These browser tests do not establish physical speaker output, a specific iOS version or native Windows behavior.
