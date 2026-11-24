# Console usability and HDMI playback implementation plan

**Goal:** Keep navigation, scenes, output selection and video playback usable in the existing desktop layout, including HDMI output.

**Scope:** The user's approved review findings: clipped output controls, overflowing source tabs, oversized scenes, ambiguous output state, inconsistent scene visuals, and missing video player when HDMI is connected. Preserve the horizontal source bar and icons, saved layouts/content, playback continuity and user scene customizations.

**Approach:** Reuse WPF and AvalonDock controls. Work in the current experiment/tema-lima checkout because it contains the user's ongoing approved UI changes. Publish a new local version and open it after verification; no remote publication or data reset.

- [x] Navigation and monitor layout: responsive horizontal source tabs, visible output selector and compact scenes. Retain video controls inside the original player (user correction).
- [x] Scene visuals: consistent compact default icons while retaining explicitly customized images/colors. Keep all scene commands and accessibility labels.
- [x] Output state: separate local/HDMI status from the displayed scene and correct misleading empty-output hints for Logo/blackout.
- [x] HDMI diagnosis: user identified pause, seek and volume. DWM thumbnails cover WPF overlays; mirror the existing ProjectionSurface visual on HDMI, as Preview and fullscreen player already do. Preserve original overlay, hover/focus behavior and volume popup.
- [x] Verification: focused desktop regressions, 448 core / 78 remote checks, independent review, local release packaging and final visual inspection. Physical HDMI remains unverified: one display detected. Older split-controls / production-card failures reproduced on isolated HEAD; details in docs/validacion.md.

**Ownership:** Main agent owns MainWindow.xaml, Docking, CompactOutput and integration. Delegate HDMI investigation/fix and SceneTileVisual changes with nonoverlapping file ownership. Run desktop tests serially to avoid competing for the user's desktop.

**Progress:** Implemented and verified, local 0.44.27-lima packaged. No worktree or data migration was required for this in-place follow-up. A proposed fixed playback row was discarded after the user clarified that the original player position should remain.

**User correction, 0.44.28:** Restore prior scene artwork, dimensions and labels; keep all top-tab labels visible beside their icons. Removed adaptive label hiding and compact scene styling. HDMI correction and output footer remain. Verified with tab-text and scene-config.
