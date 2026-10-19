# Pipe Studio 0.10.0-alpha.9

Alpha prerelease for Rhino 7 and 8. Native validation is on Rhino 8 macOS; Rhino 7 and Windows host validation remain pending.

## Changes since alpha.3

- Compact scrolling settings with persistent selection and creation actions.
- Interactive path picking with preselected curves supported, preview paused while picking, and prior paths preserved on cancel.
- Centered, inside/infill, outside/frame, lateral offset, and depth/inlay controls for square, rectangle, and lumber sections.
- Lightweight straight frame assemblies with shared/reversed edge removal, partial overlaps, and consistent planar section orientation.
- Converted-SubD square and rectangle borders with lighter fitted geometry.
- Circular border fallback that preserves the requested smooth-span diameter and closes the corners with short miter transitions.
- Source curves remain unchanged; created members retain rail metadata. Automated creation checks passed for 1 and 200 curves. Noah confirmed completion of manual mouse selection, normal command Undo/Redo, and cancel/reopen preview checks on 2026-10-19.

## Known limits

- The supplied converted-SubD circular border pair does not reliably merge into one assembly. Use individual circle members; failed joins retain valid geometry and report an issue.
- Some curved offset or rotated rectangular assemblies cannot be merged. Inspect the preview and reported issue count.
- Spatial border placement uses a fitted plane; strongly folded borders and tight radii may fail.
- Rhino 7 and Windows are build targets, not yet natively validated hosts.

See [host validation](https://github.com/KnuckKnuck0123/PipeStudio/blob/v0.10.0-alpha.9/docs/TESTING.md) for measured results and regression coverage.
