# Changelog

## 0.10.0 — 2026-12-13

- Promote the 0.10 feature set to a standard (non-prerelease) Rhino Package Manager release.
- Includes the `PipeStudio` Rhino toolbar button (`PipeStudio.rui`), custom solid/hollow profiles, multi-station taper, closed-border placement/offsets, **Join touching members** with post-join material coverage verification, independent curved rail frames, structured issue inspection with path selection/zoom, independent preview edge visibility, remembered settings with Reset, and uncapped path selection.
- Native validation covers Rhino 8 on macOS Apple Silicon (13/13 headless suites + 193 profile assertions); Rhino 7 and Windows host checks remain pending.

## 0.10.0-alpha.13 — 2026-12-13

- Add a `PipeStudio` Rhino toolbar (`PipeStudio.rui`) bundled in both Yak packages, with a button that runs `! _PipeStudio` and simplified light/dark vector SVG icons.

## 0.10.0-alpha.12 — 2026-10-25

- Keep independent curved members aligned to their own rail frames, regardless of unrelated selected curves or the 200-member preview boundary.
- Build independent closed frames near a local origin to avoid translated closed-curve sweep failures.
- Verify input material coverage before accepting joined geometry, retaining valid originals when a union loses material or is invalid.
- Add structured rail/join issues, clearer partial-success counts, selectable problem rails, and independent preview edge visibility.
- Remember valid settings with Reset and save complete versioned member settings for future editing.
- Include alpha.11's flat-cap clarification and common-parameter curved-frame corner improvements.
- Correct per-source volume QC and distinguish supported geometry, verified fallbacks, known limitations, and untested host behavior.
- Circular converted-border assembly joins, some curved offset/rotated joins, and kinked taper remain limited; Rhino 7 and Windows host checks remain pending.

## 0.10.0-alpha.11 — Local testing build

- Clarify the existing flat end-cap option as **Flat cap ends**, including its behavior for hollow custom profiles and closed loops.
- Add native checks for planar endpoint caps and open ends across all profiles, taper modes, and supported curved/kinked paths.
- Preserve valid individual members until every joined result has finished normalization and validation.
- Keep the four boundaries of individual curved square/rectangle/lumber frames on shared parameters and blend them smoothly into their miter corners. This removes measured section drift and reduces stored control points on the supplied converted-face borders.
- Add 72 measured curved-border sections with joins on and off. Circular assembly joins and the documented offset/rotated join cases remain unresolved.

## 0.10.0-alpha.10 — 2026-10-19

- Keep open planar curved sections aligned to the rail plane using matching section frames and sweep orientation, including vertical/tilted arcs and S curves.
- Transport spatial section frames across the full rail rather than only the requested taper stations, keeping constant and multi-station orientations consistent.
- Remove the fixed 2,000-path selection limit. Preview remains limited to the first 200 curves; Create processes the full selection.
- Add measured curved-section orientation regressions and a 2,501-member batch regression.
- Noah confirmed the curved-profile behavior improved in the locally installed build and approved prerelease publication.

## 0.10.0-alpha.9 — 2026-10-19

- Preserve rectangular width/depth orientation on vertical and tilted planar straight assemblies when enabling Join.
- Use exact independent solids for eligible closed straight frames with joining disabled, avoiding section shrinkage on reversed loops.
- Added directional section checks across four planes, rotations, and both curve directions, and real dialog creation/undo/redo checks for 1 and 200 curves.
- Noah confirmed completion of manual mouse selection, normal command Undo/Redo, and cancel/reopen preview checks. Automated script-context Undo/Redo remains inconclusive.
- Added a native release test runner with per-suite reports; optional exploratory offset unions stay available separately from strict join regressions.
- Known converted-border circular assembly joins and some curved offset joins remain unsupported; valid individual geometry is preserved on failure.

## 0.10.0-alpha.8 — Unreleased

- Added a circular border fallback when native Pipe returns missing, invalid, or open geometry on a closed PolyCurve. Native circular tubes preserve the smooth spans; shared elliptical miter sections and short ruled transitions close the corners.
- Added exact converted-SubD circle regression at diameters 0.5, 2, and 4, measuring actual circular cross-section size and preserving source geometry.
- The supplied circle pair still cannot be reliably unioned. Failed joins retain both valid individual pipes and report an issue.

## 0.10.0-alpha.7 — Unreleased

- Path selection now enters interactive picking even when curves are already selected. Preview rebuilding pauses during selection, and cancelling restores the previous rails and preview.
- Added exact box-based construction for centered, capped, constant-section square/rectangle/lumber assemblies made from straight segments. Shared edges, partial overlaps, crossings, and reversed duplicates are resolved before union.
- Removed duplicate constant-radius circular paths before joining while retaining Rhino's native circle pipe builder.
- Moved closed polyline sweep seams away from corners and retained individual plane orientation for straight border batches.
- Preserved the lighter curved-border fitting from alpha.6.

## 0.10.0-alpha.6 — Unreleased

- Reduced the control-point count of closed border sweeps with shared cubic fits and adaptive knots. Exact corner endpoints are retained, and fits must stay within one quarter of model tolerance against the sampled tracks.
- Removed unused geometry from joined Breps.
- On the supplied square/rectangle fixture, joined frames use about 70% fewer surface control points; individual frames use 45–56% fewer. Saved Brep models are 31–45% smaller than alpha.5.
- Added native density, volume, source-preservation, and closed-solid regressions.

## 0.10.0-alpha.5 — Unreleased

- Added **Join touching members** and source-rail metadata for joined assemblies.
- Built shared centered border spans once before union, resolving the supplied square and rectangle assembly merge failures.
- Added a portable joined-border regression with source preservation and volume checks to detect duplicated shared members or filled openings.
- Retained individual valid members and reported an issue when a join cannot be completed.

## 0.10.0-alpha.4 — Unreleased

- Added centered, inside/infill, and outside/frame placement for closed square, rectangle, and lumber members, plus lateral and depth/inlay adjustments.
- Reworked the compact dialog so irrelevant controls leave no empty rows, settings scroll, and Create/Cancel remain visible at the minimum window size.
- Added the supplied converted-face borders as a portable Rhino regression fixture and expanded multi-point rail checks.
- Constructed closed square/rectangle/lumber PolyCurve frames with shared corner sections to avoid folded native sweep miters on short curved returns.
- Corrected tapered straight polygon sections with offsets and retained connected sweeps for multi-point paths.
- Separate overlapping frames still require downstream joining; Rhino BooleanUnion does not reliably merge the supplied shared-edge pair.

## 0.10.0-alpha.3 — 2026-10-12

- Added custom solid profiles from one closed planar curve and hollow profiles from two nested closed curves.
- Added intermediate taper stations along rail length for grow/shrink patterns.
- Added native Rhino geometry checks for custom loops, hollow walls, and station dimensions.
- Kept dialog actions visible on smaller screens and enabled picking already selected custom profile curves.
- Raised batch selection to 2,000 curves; large batches preview the first 200 and process all curves on creation.
- Kept the existing flat cap control. Automatic trimming and joining of different members remain future work.

## 0.9.0 — 2026-10-12

- Added architectural profile sweeps, tapered sections, lumber presets, viewport preview, and batch creation.
- Packaged separate Rhino 7 and multi-runtime Rhino 8 Yak distributions.
- Added a package icon and corrected tapered circular sweeps and solid orientation.
- Verified 169 profile assertions and native geometry in Rhino 8 on macOS Apple Silicon. Other host and UI checks are listed in [docs/TESTING.md](docs/TESTING.md).
