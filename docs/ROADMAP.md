# PipeStudio next steps

These are design notes, not promised release dates. Alpha.10 is published for testing. Custom solid/hollow profiles, multiple taper stations, border placement/offsets, Join touching members, and uncapped batch selection have shipped. See the [tester guide](TESTER_GUIDE.md) for the current workflow and [TESTING.md](TESTING.md) for measured coverage.

Alpha.11 is installed locally. The [2026-10-25 QA/QC review](QA_QC_REVIEW.md) adds measured selection-context failures and a repeatable spatial cage. Its implementation order takes priority over the older feature ordering below: first material coverage and predictable frames, then clear issue/preview inspection, then robust joint topology, then repeat/edit convenience. New tests that expose unresolved defects are identified explicitly; they are not included in the existing passing release summary.

## Recommended priorities

During testing, prioritize reproducible geometry failures and the Rhino 7/Windows host checks over expanding the profile catalog.

1. **Make orientation visible.** Show the start frame, rail direction, and section axes in preview, with Flip direction and Rotate 90° actions. Let users understand asymmetric sections and taper before creating geometry.
2. **Remember the last setup.** Restore profile, dimensions, rotation, placement, taper, caps, and preview settings, with a clear Reset action. Avoid retaining stale source-object IDs across documents.
3. **Identify failed rails.** Highlight problem paths and associate each issue with its source rail. Offer an easy way to copy settings and environment details into a bug report, especially when most of a large batch succeeds.
4. **Edit generated members.** Store the complete versioned settings before adding a rebuild command; current metadata does not include every input. Define behavior when source rails or custom profiles have changed or disappeared, and keep edits in one undo step.
5. **Save named presets.** Save frequent built-in dimensions and custom profiles, including units and a deliberate profile origin. Make preset geometry independent of temporary document IDs.

The first three improve testing and everyday use without adding new geometry families. Editable members and presets should follow a settled data model.

## Launch convenience

**Rhino toolbar button and command icon.** Ship a small PipeStudio toolbar with a button that runs `_PipeStudio`. Give it a short tooltip and a 24–32 px mark that reads clearly in both light and dark UI. The existing 64 px Yak icon is for Package Manager; simplify its bent pipe and cyan path for the toolbar rather than shrinking the detailed artwork. Explore a right-click action only after there is a useful second command, such as “repeat last profile.”

Deliver the toolbar definition with the Yak package and test that it appears, runs the command, and survives restart/update in Rhino 7 and 8 on Mac and Windows. Rhino's RUI model stores toolbar buttons, images, and macros together; the older automatic loading guidance for a same-named `.rui` file is Windows-specific, so verify the Mac installation path instead of assuming it works there.

## Further workflow improvements

- **Anchor the section.** Extend the current centered/inside/outside placement and offsets with top, bottom, left, or right section anchors. This would make walls, studs, and beams easier to place against reference lines.
- **Polish the panel.** Add a compact profile diagram and units beside individual dimension inputs. Keep the existing grouped, hidden-when-inactive fields, document-unit label, and invalid-geometry feedback.

## Larger geometry ideas

- **Custom profile origin:** extend the existing one/two-loop custom workflow with a user-picked origin, saved profiles, and clearer orientation controls. Preserve the existing arc/NURBS outlines.
- **Uniform wall convenience:** derive an inner loop from an outer custom curve and numeric wall thickness, rejecting invalid or collapsed offsets. The current two-loop workflow already supports intentionally uneven walls.
- **Taper editor:** replace comma-separated text with an editable station list and visible viewport markers. Preserve distance-along-rail station positions and equal endpoint scales on closed rails. Make any interpolation choices explicit; current native sweeps can blend smoothly between stations.
- **Hollow round and rectangular tubes:** outer size and wall thickness, with open or capped ends. The current circular section is solid when capped.
- **Preset libraries:** common steel sections and custom saved profiles, with source and unit system visible. Keep manufacturer/rated properties separate from the modeled outline.
- **Joint and end treatments:** improve the existing **Join touching members** behavior for its documented curved/offset failures, then explore trim-to-neighbor tools for short or oblique joints. Joining alone will not close a gap left by a short rail. Start with predictable pairwise cases before automatic network cleanup.
- **Curved-rail frame control:** a user-picked reference plane or guide curve to reduce unwanted twist on spatial rails.
- **Batch organization:** optional layer naming, material assignment, and object names while preserving a single undo step.

## Suggested order

1. Collect real workflow reports and finish the remaining host/UI checks in [TESTING.md](TESTING.md), especially Rhino 7/Windows and interactive selections above 2,000.
2. Add orientation indicators, remembered settings, and failed-rail feedback.
3. Design complete member settings storage, then add editing and presets.
4. Add the toolbar and optional output organization as small workflow improvements.
5. Expand tube/joint geometry only after the existing curved and assembly cases are dependable.

## Design decisions for custom profiles and taper

- Current custom curves come from the active document, and generated members are static. Future editing/presets need an explicit choice between linked source curves and stored profile geometry.
- Keep the existing distance-along-rail positions so a station at 50% lands halfway along the rail's length.
- Show each station's position and scale in the viewport preview; make add, move, edit, and remove actions undoable in the panel before creating geometry.
- Check profile loop correspondence and orientation during sweeps so the inner wall does not twist or flip when the rail curves.

## Rhino UI references

- [Rhino UI system and RUI structure](https://developer.rhino3d.com/guides/general/rhino-ui-system/)
- [Plug-in toolbar deployment guidance (Windows)](https://developer.rhino3d.com/guides/rhinocommon/create-deploy-plugin-toolbar/)
