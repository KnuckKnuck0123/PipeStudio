# Testing PipeStudio prereleases

PipeStudio turns Rhino path curves into architectural members. The published package is **0.10.0-alpha.10**. The local **0.10.0-alpha.11** candidate adds clearer flat-cap controls and improved individual curved-border alignment and corner transitions.

Allow about 15–20 minutes for the basic checks. Large batches and additional host checks are optional. Use a new model or a copy of a project so the original is available for comparison.

## Install and start

1. Run `PackageManager` in Rhino.
2. Enable **Include pre-releases**, search for **PipeStudio**, and install **0.10.0-alpha.10**.
3. Restart Rhino. Run `PipeStudio` and check the version in the dialog title.
4. Set document units and tolerance before testing. The examples below assume inches; choose similarly proportioned dimensions in other units.

Package Manager instructions are also in [McNeel's installation guide](https://www.rhino3d.com/en/docs/guides/scripts-plugins/how-to-use/). Downloads are available on the [alpha.10 release page](https://github.com/KnuckKnuck0123/PipeStudio/releases/tag/v0.10.0-alpha.10).

For the local alpha.11 candidate, use the matching `build/packages/PipeStudio-0.10.0-alpha.11-*.yak` with Yak's local install command, then restart Rhino. Alpha.11 is not yet on Package Manager.

Rhino 8 on macOS Apple Silicon has native automated coverage and user confirmation. Rhino 7 and Windows packages are available, but those hosts still need testing. Include your Rhino version and platform even when everything passes.

## First member

1. Draw a straight path about 100 inches long.
2. Run `PipeStudio`, click **Select path curves…**, select the path, and press Enter.
3. Choose **Rectangle**, width **2**, height **4**, rotation **0**, start/end scales **1**, **Centered** placement, and zero adjustments. Enable **Flat cap ends** (**Cap ends** in alpha.10); leave **Join touching members** off. This gives every profile planar end faces on open paths; uncheck it for open ends. Closed loops have no ends to cap.
4. Inspect the preview, then click **Create members**.
5. Check that the source path remains and the member is on the current layer. Measure the section: it should be 2 × 4, with no unexpected taper.
6. After the command closes, Undo once and then Redo. Only the new member should disappear and return; the source path should remain.

Settings currently reset when you reopen the command. Generated members are static Rhino geometry; editing the source path or profile does not rebuild them.

## Test sequence

Record **Pass**, **Fail**, or **Not tested** for each row. A closed solid can still have a distorted section, so inspect its shape and dimensions too.

| Check | Try this | Expected result |
| --- | --- | --- |
| Curved section alignment | Use the 2 × 4 rectangle on a broad arc and an S curve in plan, then on vertical and tilted copies. Inspect near the start, middle, and end. | Consistent orientation relative to the curve plane, without sudden roll, flips, or collapsed sections. |
| Rotation and direction | Repeat with rectangle rotation 30° and 90°. Try an **Angle / L** or **C Stud**, then reverse a copy of its rail. | Rotation has a predictable effect; no sudden flips along a smooth rail. Reversing direction may change asymmetric placement and swaps taper ends. |
| Spatial curve | Use a gently bending curve that leaves its initial plane. | The section follows the rail smoothly. It need not stay upright relative to world Z, but should not roll abruptly. |
| Taper | On an open rail, set start scale 1 and end scale 0.5. With Rectangle, add lateral adjustment 0.375 and depth adjustment -0.25 to check offset behavior. Separately try equal end scales of 1 with stations `0.25:0.5, 0.75:0.5`. | The entire section scales, including steel thickness. No added twist; the lateral/depth adjustments remain constant in local section coordinates. Station positions follow rail length; the native sweep may blend smoothly between scales. |
| Closed border placement | Use a broad rectangular or rounded closed border, approximately 40 × 60. Try Rectangle with Centered, Inside, and Outside, then lateral/depth adjustments. | Placement responds consistently. Adjustments use model units and follow rotated section axes; their distance is not scaled by taper. Closed rails require matching start/end scales. |
| Curved border corners | On a closed curved PolyCurve, create a 2 × 4 Rectangle with joining off. Inspect the miter corners and measure sections along the curved sides. | Smooth transitions into the corner sections, consistent 2 × 4 dimensions, and no section drift away from the centered rail. |
| Built-in profiles | On simple rails, try Circle, Triangle, Square, Polygon, Lumber, I Beam, Angle / L, and C Stud. | Dimensions and visible controls match the profile. Lumber 2x4 means actual 1.5 × 3.5 inches, converted to model units. Triangle/polygon diameter is measured across the circumcircle, not flat-to-flat. |
| Custom solid and hollow | Draw one closed planar profile. Then try two nested coplanar circles, picking outer first and inner second. Press Enter to finish a single-profile selection. | The shape is retained. With two loops, a section cut shows the inner void; capped ends form rings. An uncapped member has open ends. |
| Joined assembly | Select two touching straight rectangular frames and enable Join touching members. Compare with joining off. Also test two disconnected frames. | Eligible touching members merge, disconnected groups remain separate, and source curves remain. A failed join reports an issue and retains valid individual geometry. |
| Cancel and reopen | Change dimensions rapidly, enter path selection and cancel it, then cancel the dialog and reopen. | Prior paths survive cancelled picking. Preview recovers, disappears on dialog cancellation, and leaves no preview objects in the model. |

## Large selections

There is no fixed path-selection cap. Start with 200 simple separated rails, then try 201 and, if practical, more than 2,000. Keep joining off for the first batch check. Native automated testing has created 2,501 separate rectangular members successfully.

- The viewport previews only the first **200** paths. A missing preview on the remaining paths is expected.
- **Create** processes the full selection. If all rails are valid and joining is off, check that every rail gets a member; read any reported issues when the counts differ.
- Record the selected count, created object count, elapsed time, profile, join setting, and whether Rhino stayed responsive.
- Practical capacity depends on available memory and rail complexity. The successful 2,501-line test does not establish a maximum for complex curved or joined batches.

## Known limits and common surprises

- Circular sections are solid when capped. For a hollow round member, use a custom profile with outer and inner circles.
- The converted-SubD circular border assembly used in development still does not merge reliably. Some curved offset or rotated rectangular assemblies also fail to join. Report new examples, but distinguish failed joining from an invalid individual member.
- Tight bends, oversized sections, and strongly folded spatial borders may fail. Spatial border Inside/Outside placement uses a fitted plane.
- Kinked rails with taper can produce disconnected pieces or misaligned endpoint sections; constant-section kinked rails and smooth tapered rails have broader validation coverage.
- Custom profiles need closed planar curves; two loops must be coplanar and nested. Zero or negative taper scales are unsupported.
- Steel sections have idealized sharp corners and custom dimensions; they are not a manufacturer or structural-property catalog.
- If some rails fail, Create can still add the valid members. Review the issue count in the dialog and copy the detailed messages from Rhino's command history afterward.

## Report a result

Open a [GitHub issue](https://github.com/KnuckKnuck0123/PipeStudio/issues/new/choose). One reproducible problem per issue is easiest to investigate. A small `.3dm` containing only the failing path and any custom profile is especially useful; remove unrelated or confidential project geometry.

```text
PipeStudio version: (copy the installed version from the dialog title)
Rhino full version / runtime:
OS / processor:
Document units / absolute tolerance:
Test or workflow:
Result: Pass / Fail / Not tested
Profile and all changed settings:
Rail type / selected count / Join on or off:
Steps to reproduce:
Expected result:
Actual result:
Preview matches created geometry: Yes / No
Command-history messages:
Attachments: minimal .3dm, screenshot showing the issue
```

Successful reports help too, especially from Rhino 7, Windows, or a real project workflow. Record which checks you ran and which you skipped. See [TESTING.md](TESTING.md) for the detailed automated coverage and host matrix.
