# Host validation

For installation, manual test steps, and reporting results, use the [tester guide](TESTER_GUIDE.md). This page records developer validation evidence and remaining host checks.

## Alpha.12 frame invariance, join coverage, and issue inspection (2026-12-13)

- Rhino 8 on macOS Apple Silicon passes all 13 headless native suites on the alpha.12 Release build: `rhino_join_quality.py` (7 cases), `rhino_flat_caps.py` (172 cases), `rhino_orientation.py` (32 cases), `rhino_curved_orientation.py` (172 cases), `rhino_large_batch.py` (2,501 solids), `rhino_batch_invariance.py` (selection-context invariance + 200/201 preview boundary), `rhino_round_border.py` (6 cases: 3 supported, 3 fallback verified), `rhino_assemblies.py` (106 cases), `rhino_actual_border.py`, `rhino_joined_border.py` (2 supported + 6 extended fallback verified), `rhino_density.py` (per-source volume + CV budgets), `rhino_border_sections.py` (72 measured curved-border sections), and `rhino_smoke.py` (279 assertions).
- `JoinQuality.CoversInputs` requires valid closed output solids, finite positive volume within the union envelope, and at least 80% interior sample coverage per input solid — catching dropped beams, missing branches, and filled hollow openings while permitting minor miter-corner and deduplicated-end trims on valid joined assemblies.
- Standalone profile checks pass 193 assertions; both `net48` and `net7.0` Release targets compile with 0 errors (existing NU1701/NU1900 warnings remain). Both alpha.12 Yak archives pass ZIP integrity checks. `rhino_ui_workflow.py` was skipped (no owned scratch document); interactive UI/Undo checks on alpha.12 and Rhino 7/Windows host checks remain pending.

## Alpha.11 flat caps and curved border sections (2026-10-25)

- Rhino 8.36 on macOS Apple Silicon passes 172 flat-cap/open-end cases. All built-in profiles and custom solid/hollow sections are tested on lines and arcs with constant, endpoint, and intermediate-station taper. Circle, Square, Rectangle, and custom solid/hollow sections also cover spatial rails with taper and constant-section kinked rails. The checks measure planar endpoint faces normal to the rail tangents, solid/open status, and circular sections along unequal polyline legs. The panel now explicitly labels the existing option **Flat cap ends**.
- Kinked rails with taper remain a limitation: an exploratory run found disconnected sweep pieces or misaligned endpoint sections across several profiles. Those cases are not included in the 172 passing cases. No experimental geometry routing was retained.
- Join result normalization now completes before replacing the original valid members, so a cleanup exception retains the originals as reported.
- Independent edge interpolation on individual curved frames could shear the section near corners. Common station parameters now preserve the four section corners together, with tangent-matched cubic transitions into the existing miter polygons. The measured maximum Rectangle center error falls from at least .0407 inch to .00115 inch on the supplied .01-inch-tolerance fixture. All 72 Square/Rectangle sections at 25%, 50%, and 75% of long spans pass area, perimeter, center, and source-preservation checks with joining on and off.
- The supplied individual Square pair drops from 4,804 to 2,040 stored surface control points; Rectangle drops from 5,932 to 1,928. Geometry density and volume budgets pass. The joined construction is retained: the supplied centered assemblies and disconnected groups pass, while documented offset/rotated cases retain individual solids on failure.
- All 11 native headless suites pass on the integrated alpha.11 review build: flat caps, orientation, curved orientation, 2,501-member batches, round borders, assemblies, actual borders, joined borders (including explicit failure preservation), density, measured border sections, and smoke. Standalone profiles pass 193 assertions; both framework builds pass with the existing NU1701/NU1900 warnings. Both Yak archives pass integrity checks; Rhino 8 accepted the local alpha.11 installation. No release was published.
- Circular assembly joins on the converted-border fixture remain unresolved. This change improves individual rectangular border geometry; it does not add support for every curved assembly intersection. Noah relayed a colleague's report of circular caps appearing non-flat, but the exact failing rail/settings are not available. Standard tested circular caps are planar; the reported case remains unconfirmed.

## Alpha.10 curved orientation and unlimited selection (2026-10-19)

- Rhino 8.35 on macOS Apple Silicon passes 172 measured curved orientation cases: planar arcs/S curves in XY, XZ, YZ, and tilted planes, plus a spatial S curve; constant/tapered/multiple equal stations; rotations and reversed directions. Rectangle checks measure dimensions and fixed offsets at three interior sections; Angle centroid checks detect flips hidden by symmetric sections. The previous alpha.9 review build fails 88 of these cases.
- Planar open curves now share a canonical plane normal for section placement and roadlike sweep orientation. Spatial section placement uses transport through 128 rail intervals, including requested station parameters; spatial regressions compare against a denser 512-interval native reference. This covers the tested smooth curves, not every possible tight spatial bend.
- The fixed 2,000-path picker rejection is removed. A native 2,501-rail Rectangle batch produces 2,501 valid solids with correct source associations and unchanged source curves. The preview remains capped at 200. Interactive selection above 2,000 remains a manual check; memory and geometry complexity determine practical capacity.
- Existing orientation, round-border, 106 assembly/path cases, exact converted-border, joined-border, density, and 279-assertion smoke suites pass. Standalone profiles pass 193 assertions. Both Release framework builds pass with existing NU1701/NU1900 warnings; build with `--disable-build-servers --maxcpucount:1 /p:UseSharedCompilation=false` to avoid a stalled shared compiler in this environment.
- Both alpha.10 Yak archives pass ZIP integrity checks. Rhino 8 accepted the local installation. Noah subsequently confirmed that curved-profile orientation was much better and approved prerelease publication. Interactive selection above 2,000 and Rhino 7/Windows checks remain pending.

Rhino 8 macOS Apple Silicon has native geometry, dialog layout, and local Yak installation checks. Noah confirmed completion of the manual path-selection, creation, Undo/Redo, and cancel/reopen checks on 2026-10-19. Other host rows remain pending.

## Alpha.9 manual release confirmation (2026-10-19)

- Noah confirmed that the previously requested manual workflow checks had already been completed: successful mouse path selection, member creation with normal command Undo/Redo, and cancel/reopen preview cleanup. This is user-confirmed manual validation, not a new automated UI pass.
- The prior script-context Undo/Redo failures remain recorded below for traceability; the automated UI report remains inconclusive. They are not being relabeled as passing automated assertions.
- Release scope remains an alpha prerelease with the documented join limitations and pending Rhino 7/Windows host validation.

## Alpha.9 release review (2026-10-17)

- Fixed rectangular section orientation when toggling Join on vertical and tilted planar straight frames. Added 32 directional section cases across XY, XZ, YZ, and tilted planes, rotations 0°/90°, both curve directions, and Join on/off. All pass.
- Those tests also found slight section shrinkage on reversed closed straight loops in the native sweep. Eligible unjoined closed straight frames now use exact per-rail solids. The 106 assembly/path cases pass again; overlapping unjoined frames remain separate and retain source rail IDs.
- Final candidate passes all seven headless suites: orientation, round borders (including failed-join preservation), straight assemblies, exact converted borders, square/rectangle joined borders, density/volume budgets, and 279 native smoke assertions. Standalone profile validation passes 193 assertions. Both framework builds have zero errors; existing NU1701/NU1900 warnings remain. Both alpha.9 Yak archives pass ZIP integrity checks.
- Native C# UI checks passed two cancel/reopen cycles with preview pause/restore. Creation of 1 and 200 rectangular members passed valid-solid, current-layer, metadata, and unchanged-source checks before undo testing.
- **Automated UI result was inconclusive:** native script-context undo/redo assertions failed (single-member Redo and subsequent 200-member Undo). The independent control could not be run because the user opened ONAIR; its scratch guard prevented writes. This has not been reproduced as a product bug after normal command completion. Successful mouse selection and normal command Undo/Redo were still pending at this review; see the subsequent manual confirmation above. No UI automation continued on ONAIR.
- At this review, alpha.9 was packaged locally, not published. Circular converted-border assembly joins remain unresolved, as documented below. Rhino 7 and Windows host checks remain pending.

### Repeat release validation

Build the product and `validation/NativeUiChecks.csproj` in Release, then run `tests/rhino_release.py` inside Rhino. `PIPESTUDIO_ASSEMBLY` selects a fresh candidate DLL. UI checks require `PIPESTUDIO_UI_SCRATCH` to point to an explicitly owned empty document named `pipestudio-ui-empty.3dm`; the default harness is `validation/bin/Release/net7.0/NativeUiChecks.dll`. Missing UI authorization is recorded as skipped rather than passed. Detailed per-suite output goes to `build/review/release-regression.json`. Avoid scripted acceptance injection and native active-picker introspection; these are not reliable in this host.

## Alpha.8 exact circle border checks (2026-10-16)

- The alpha.7 fixture checks omitted Circle. Reproducing that profile on the exact two converted-SubD borders found open native Pipe surfaces before any assembly union.
- Native FitRail and closed native Sweep alternatives were rejected: valid solids alone hid incorrect circular sections along long smooth spans. The fallback keeps native circular tubes on trimmed smooth spans and joins short ruled transitions through shared rational miter ellipses.
- The new regression exercises diameters 0.5, 2, and 4 with joining off and on. Individual borders must remain valid closed solids; midspan section area, perimeter, and center must match the requested circle. Source CRCs and object counts must stay unchanged. The density budget is 5,000 surface control points per body.
- **Circle assembly joining remains unresolved on this fixture.** The regression accepts only an explicit join error with both valid individual borders preserved, and checks their dimensions. It does not count those cases as successful joined assemblies. Use Join touching members off when testing the individual circular borders.

- Final alpha.8 candidate passed the circle fixture's six cases (including explicit failed-join preservation), all 106 existing assembly/path cases, converted-border joins for square/rectangle, density/volume budgets, and the native smoke suite. Individual fallback borders use 15 faces and roughly 630–740 surface control points. Both framework builds and ZIP integrity checks pass. Alpha.8 is installed locally for Rhino 8; restart is required. No package was published.

## Alpha.7 selection and simple assembly checks (2026-10-16)

- Rhino 8 macOS passed 106 assembly/path cases: Circle, Square, and Rectangle; single lines, L/Z paths, closed loops, adjacent and partially shared frames, duplicate/reversed curves, three-frame aggregates, twelve box edges, six box-face borders, disjoint frames, and parallel members whose sections overlap. Square/Rectangle also passed separate box-face batches with joining disabled. Rotations include 0°, 30°, and 90°.
- Assertions check valid closed solids, expected connected component counts, unchanged source objects and CRCs, and requested section area/perimeter at an unobstructed midspan. The deliberate parallel-overlap case checks the enlarged combined solid instead of an individual section. Reports: `build/review/assemblies-alpha7-100cases.txt` and `assemblies-regression.txt` (six additional cases).
- Straight centered, capped, constant-section Square/Rectangle/Lumber assemblies use exact planar box solids and deduplicated segment topology. Other settings retain the existing sweep paths; the 106 cases do not establish reliability for arbitrary curved offsets or taper joins.
- Constant-radius circular paths retain native Rhino pipe construction. Duplicate/reversed copies are removed before union.
- Native semi-modal picker passed two cancel/reopen cycles with a curve already selected. Each cycle verifies preview pause, suppression of queued rebuilds during picking, restoration of prior rails on cancellation, and preview recovery. Successful interactive mouse selection remains a user check after restart.
- Alpha.7 Yak archives pass ZIP integrity checks, and Rhino 8 accepted the local installation. Restart Rhino to load the update. No package was published.
- Supplied converted-border joining, density/volume budgets, and the full native geometry smoke suite pass again. Both framework targets compile; 193 standalone profile assertions pass. Existing NU1701 reference warnings and unavailable NuGet vulnerability-feed warning remain.

## Alpha.6 lighter geometry checks (2026-10-16)

The exact supplied borders were measured in Rhino 8.35 on macOS, in inches with .01 model tolerance. Each fitted boundary must pass parameter-wise and curve-deviation checks within .0025 inch of its dense reference; endpoints are fixed. Individual frames remain two valid solids, and centered joined frames remain one valid solid. Measured volume changes are below .001%.

| Profile / mode | Alpha.5 surface CVs | Alpha.6 surface CVs | Standalone model bytes, before → after |
| --- | ---: | ---: | ---: |
| Square / individual pair | 10,820 | 4,804 | 547,939 → 303,261 |
| Square / joined | 5,176 | 1,584 | 551,698 → 378,860 |
| Rectangle / individual pair | 10,770 | 5,932 | 551,153 → 352,547 |
| Rectangle / joined | 4,816 | 1,480 | 531,682 → 364,460 |

These sizes contain Breps without extra review meshes. `tests/rhino_density.py` enforces control-point budgets, volume, solid count, and source preservation. Final generation takes roughly .25–.41 seconds for these examples versus .07–.15 seconds before fitting; the optimization targets saved model weight, not generation time. Joint face counts are retained to preserve the verified join construction.

## Alpha.5 assembly join checks (2026-10-16)

- **Join touching members** constructs each physically identical shared span once before union. On the supplied pair, centered Square (2 × 2) and Rectangle (2 × 4) each produce one valid closed assembly solid at .01-inch tolerance. Volumes are 1136.164 and 2266.836 cubic inches, within 2% of unique rail length × section area; the openings remain open.
- Inside/outside placement and Rectangle rotated 90° still fail to merge this pair. The panel reports a join issue and preserves both valid individual frames. Those variants are not counted as successful joined assemblies.
- `tests/rhino_joined_border.py` checks the centered assemblies, source preservation, volume, and disconnected groups. Set `PIPESTUDIO_JOIN_EXTENDED=1` to also check failure preservation for offset/rotated variants.

## Alpha.4 candidate checks (2026-10-16)

- The standalone profile suite passes 193 assertions, including placement/offset validation and cloning.
- Native Mac dialog rendering passes for Circle, Rectangle, and Custom at 420 × 440 and 380 × 340. Hidden fields leave no gaps, settings scroll, and Create/Cancel remain visible with a two-line status message.
- `tests/fixtures/converted_face_borders.3dm` preserves the two supplied converted-face borders as a portable geometry regression. `tests/rhino_actual_border.py` exercises this fixture inside Rhino. Validity and solid flags alone are insufficient: corner overlap, section dimensions, and joins also need checking.
- Both supplied borders produce one valid closed member each for square and rectangle sections in centered, inside, and outside placement (12 solids). Centered volumes are within 2% of section area × rail length. Shared corner polygons replace native sweep extensions on closed PolyCurves; curved sides are interpolated from tolerance-based samples.
- Native Rhino smoke passes, including L/Z multi-point paths with rectangular profiles and rotated offsets on tapered straight square/rectangle members. Both framework targets compile. The archives pass ZIP integrity checks; alpha.4 is installed locally for Rhino 8 and needs a restart to load.
- Joining separate overlapping frame members remains unreliable: BooleanUnion at document tolerance failed for five of six supplied profile/placement pairs. Each individual border is continuous and closed. No automatic assembly union is offered.

## Multi-point and converted-face border fix (2026-10-13)

- Rhino 8 native geometry smoke now covers L and Z polyline rails with circle, square, and custom profiles. Each creates one valid solid instead of separate capped pieces. A varying-radius circle on unequal polyline legs keeps its requested sizes at 25% and 75% of rail length.
- A synthetic closed, nonplanar PolyCurve resembling a face border from SubD converted to NURBS produces one valid solid with circle and square profiles. When Rhino cannot make a continuous custom-profile sweep on this border, Pipe Studio reports one failed rail and creates no fragments.
- Both Rhino targets build, the standalone profile suite passes 178 assertions, and the expanded Rhino 8 geometry smoke passes. Interactive command, preview, and an actual converted-face `.3dm` remain to be checked.
- The dialog now starts at 420 × 440, hides controls that do not apply to the chosen profile, and keeps rail selection, status, and Create/Cancel outside the scrolling settings area. Both targets compile; visual layout and keyboard interaction still need a Rhino host check.
- A screenshot of the still-loaded older dialog shows two selected paths with one failed sweep and a visibly distorted preview near an endpoint. Recheck both curves with a newly loaded build; the screenshot alone does not identify the failing curve or prove whether the new geometry fallback resolves it.

## 0.10 alpha feature checks (2026-10-12)

- Both Rhino targets build; the standalone profile suite passes 178 assertions.
- In Rhino 8.35 on macOS Apple Silicon, a disposable headless document passes geometry smoke checks for one-loop custom circles and polylines, two nested circular loops with caps on and off, a curved hollow ellipse with varying wall and multiple taper stations, and the existing built-in profiles.
- Cross sections measured at 25%, 50%, and 75% of a straight rail match requested grow/shrink scales. Noncoplanar and non-nested inner loops are rejected.
- The 0.10 alpha Yak archives pass ZIP integrity checks. Rhino 8 accepted the local alpha package, but command loading and interaction after restart remain unverified; the installed-package geometry result below applies to 0.9.
- Review feedback found that the expanded dialog can exceed the screen height, hiding Create members. The settings now scroll and the action buttons remain visible. Rhino 8 has the local 0.10 alpha.3 package installed; restart Rhino to load it. Interactive layout, preview, creation, and undo still need a user-facing check.
- A follow-up alpha raises the path-curve batch limit from 200 to 2,000. Preview is bounded to the first 200 curves for larger batches; Create builds the full selection and reports skipped rails. A large-batch host check remains pending.
- Custom profile picking now accepts a source curve that is already selected. Picking one profile curve requires Enter to finish; picking two ends selection automatically.
- User review of the locally installed Rhino 8 alpha reported the dialog and custom profile workflow working well enough to publish as a prerelease. Full host matrix, undo, and Rhino 7/Windows checks remain open.

## 0.9 verification (2026-10-12)

- The standalone profile suite passed 169 assertions.
- Both Release targets compiled with zero errors. NU1701 warns that the pinned Rhino 8 reference uses .NET Framework assets for the .NET 7 target; NU1900 arose because NuGet vulnerability data was unavailable in this environment.
- Rhino 8.35.26251.13002 on macOS Apple Silicon passed the native geometry smoke test after correcting tapered circle sweeps and solid orientation. The same test passed against the `net7.0` assembly from a locally installed 0.9 Yak package.
- Both 0.9 Yak archives passed ZIP integrity checks and include the manifest icon.

## Initial build verification (2026-09-27)

- Both Release targets (`net48` and `net7.0`) compiled with zero errors. Two NU1701 warnings came from the baseline Rhino 8 NuGet reference assets described in the readme.
- The standalone profile suite passed 169 assertions.
- Both local Yak archives passed ZIP integrity checks. McNeel's Yak CLI also rebuilt extracted copies successfully and inferred the expected `rh7_0-any` and `rh8_0-any` distribution tags.
- No package was installed or published. Native geometry smoke checks and the host/UI matrix below remain pending.

| Host | Runtime/build | Load and command | UI and preview | Geometry / undo |
| --- | --- | --- | --- | --- |
| Rhino 7 Windows | .NET Framework / net48 | Pending | Pending | Pending |
| Rhino 7 macOS | Mono / net48 | Pending | Pending | Pending |
| Rhino 8 Windows | Default .NET / net7.0 | Pending | Pending | Pending |
| Rhino 8 Windows | Legacy .NET Framework / net48 | Pending | Pending | Pending |
| Rhino 8 macOS Intel | .NET / net7.0 | Pending | Pending | Pending |
| Rhino 8 macOS Apple Silicon | .NET / net7.0 | Local Yak installed; command workflow confirmed by Noah | Manual selection and cancel/reopen confirmed by Noah (2026-10-19) | Native geometry suites pass; normal command Undo/Redo confirmed by Noah (2026-10-19) |

Record Rhino's exact version, operating system, CPU architecture, document units, tolerance, and runtime for each pass. Include early Rhino 8 and the current service release when validating the .NET 7 baseline across Rhino's later runtime updates.

## Manual checks

1. Install the matching local Yak package and restart Rhino. Confirm `PipeStudio` is recognized. Confirm the multi-target Rhino 8 package selects the runtime's correct assembly and does not ship host DLLs.
2. On one straight horizontal curve, create every profile with and without caps. Inspect the cross-section dimensions, rotation, validity, and solid/open status. For circle, width is diameter; for triangle and polygon it is the corner/circumcircle diameter.
3. Repeat on a vertical line, diagonal line, arc, smooth spatial curve, and kinked polyline. Confirm the preview matches final geometry and orientation is inspectable. Tight bends or sections larger than bend clearance may fail; errors must be shown without adding invalid members.
4. Create a closed circular rail with equal start/end scale. Try unequal scales and confirm rejection. Inspect seam continuity, twist, and geometry validity for each section family.
5. Taper a line and an arc from 1 to 0.5 and then from 0.5 to 1. Check circle diameters and polygon/steel dimensions at both ends. Confirm material thickness scales with the whole section. Change both scales to 2 and confirm uniform doubling. Confirm zero/negative scale cannot be entered.
6. Rotate asymmetrical C and angle profiles by 0, 90, and 180 degrees on horizontal and vertical rails; inspect start and end alignment. Reverse a rail and inspect the effect on taper and orientation.
7. In inches, millimeters, and feet documents, choose 2x4 lumber and confirm actual dimensions correspond to 1.5 × 3.5 inches. Repeat 1x12, 4x4, and 6x6. In unitless/custom-unit documents, confirm lumber creation is blocked with a useful message.
8. Try impossible thickness and lip values; confirm a useful validation message and disabled creation. Try a deleted rail or a rail shorter than model tolerance; confirm errors identify skipped rails. A mixed batch must report failures and add only valid members when requested.
9. Change dimensions rapidly and toggle preview shading/caps. Confirm the preview updates, no temporary objects enter the document, and cancel removes the preview. Reopen the command and confirm no stale preview remains.
10. Create several rails as a batch. Confirm original curves remain, members go to the current layer, and one Undo removes the generated batch. Confirm Redo restores it.
11. While the dialog is open, close its document and switch between documents. Confirm cleanup and preview confinement. Test window sizing, input focus, Enter, Escape, and the curve-selection button on both macOS and Windows.

## Automated checks

The profile tests exercise dimension validation, outline geometry, and lumber presets independently of Rhino. They do not test Rhino's native geometry kernel, Eto host behavior, caps, or package loading.

After loading the plugin, run `tests/rhino_smoke.py` with Rhino's `RunPythonScript` command. This separate in-host smoke check exercises native geometry for straight and curved rails across the profile families, including taper and a volume check. Record its result in the host matrix; it does not cover UI interaction or package selection.

Run `tests/rhino_actual_border.py` inside Rhino for the supplied converted-face regression. It uses a disposable document and writes review geometry under `build/review/`. Inspect the sharp returns and shared edge in addition to checking the numerical results. `PIPESTUDIO_ASSEMBLY` selects a candidate assembly, and `PIPESTUDIO_BORDER_FIXTURE` selects another input model.

```sh
dotnet run --project tests/PipeStudio.ProfileTests.csproj
dotnet build PipeStudio.csproj -c Release
python3 scripts/build_package.py --no-build
```
