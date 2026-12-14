# Website 1.5.1 · Touch scratches, voice and scrollbars

The earlier 1.5.0 check only asserted that a stale overlay disappeared. The new check requires a visible paw that moves with the thumb. Its position comes from the scroll range and viewport size because a native scrollbar can consume every pointer move. The browser continues to handle dragging. The test compares two points within each drag, checks that a second stationary cursor is absent, and exercises the page, both grid axes, wheel input, Page Down, pointer recovery and forced colors.

Tap a score for a short three-claw mark and Peanut’s advice. Swipe sideways across a sticky model name to draw a line. Swipe through scores to scroll normally, or choose **Free scratching** to draw over the scores in any direction. Choose **Return to scrolling** to restore normal grid navigation. A native pan cancels its tentative stroke.

Touch playback now uses an in-memory mono WAV and a media element started directly by the gesture. Its playhead drives the word highlights. Each cue creates a short voiced pulse with harmonics. No recording, text or audio leaves the browser. A rejected playback offers **Retry sound**. Muting preserves the text and animation. Desktop mouse users retain the existing Web Audio voice.

## Checks on the staged package

- `build/Assert-PublicSiteScroll.ps1` passed in Edge with native scrollbars enabled.
- `build/Assert-PublicSiteTouch.ps1` passed with both `-Browser webkit` and `-Browser edge` at 390 × 844. Both media players advanced and the generated waveform contained 16 distinct pulses for the 16-word example. Both tests checked the tap mark, overlay, scrolling, fade, mute, replay and simulated playback rejection followed by a successful retry.
- Edge dispatched touch drags across a model and over scores in free mode. Independent horizontal and vertical swipes moved the grid. A vertical swipe left no scratch or advice panel.
- The Council advice tests covered 160 configurations and 35 roles. The ASP.NET tests passed for rendering, documentation, download integrity, range requests, read-only routes, deployment approvals and rollback. The two verified public documentation archives contain 2,242 LocalGPT and 950 PublisherStudio files.

After HTTPS deployment the owner confirmed that the update worked on their iPhone. The automated checks ran on macOS. The iOS version was unspecified and native Windows behavior remains unverified.
