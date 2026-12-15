# Paper scratches on the shared site

The public site now calls the same Web Audio function as the DocFX pages. Each mark starts a short, filtered burst of noise. A continuous drag can play another burst after 230 ms of movement. Ordinary touch panning stays silent. The stars control also toggles scratch sounds. The peanut voice has its own switch.

At 390 × 844 CSS pixels, the local 1.5.4 package passed `build/Assert-PublicSiteTouch.ps1` in WebKit and Edge. The test recorded a running audio context, a nonempty noise buffer and the end of one short source on a score tap. The separate voice clip advanced with 16 pulses for 16 highlighted words. Both browsers passed replay, muted effects, reduced motion and blocked voice recovery.

Edge also passed a slow finger drag with at least three bursts, no further sounds after release and no sounds from vertical or horizontal panning. The existing scrollbar, wheel, Page Down, forced-colors and pointer recovery checks passed. These checks cover browser playback. A physical iPhone speaker was outside the test.

The site suite passed read-only HTTP, release mirror policy, archive checks, DocFX, range requests and rollback. The Pages archive validator checked 2,113 HTML files, including 2,062 API pages. Only the shared script and its content version in referencing pages changed inside that archive.
