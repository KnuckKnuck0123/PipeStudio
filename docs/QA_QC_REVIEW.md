# PipeStudio QA/QC review — 2026-10-25

Scope: alpha.11 code, existing native regression results, the complete create workflow, and Noah's spatial cage screenshot. This is a product and geometry audit, not certification of the deleted screenshot model. No original working model is modified by the audit.

## Main recommendation

Prioritize predictable spatial joints and clear feedback before adding more profiles. The next useful milestone is: **every intended member survives, the preview predicts creation, and the user can locate any exception.** Alpha.11's improved curved rectangular sections and lighter geometry are established gains, but a passing solid check alone cannot certify the cage.

## What the screenshot establishes

The reference shows dense edges and small transition regions around shared curved borders and branch nodes. Some lines may be real overlaps; others may be ordinary Brep boundaries, source curves, or display edges. Pixels alone cannot identify which is which. The image does not show an isolated open circular endpoint, so it also cannot resolve the colleague's flat-cap report.

The deleted source is unavailable. A session-copy attempt found no open document to recover. The preserved [reference image](../build/review/qa-qc-reference.png) and a new synthetic, shared-edge spatial cage should guide a repeatable QC exercise; the synthetic cage must not be presented as the original design.

## Prioritized findings

### 1. High — Runtime joins need proof that all intended material survived

**Confirmed acceptance gap, demonstrated failure mode in a rejected prototype.** [GeometryEngine.cs](../src/GeometryEngine.cs#L254) accepts Boolean results using validity and solidity. A previous candidate passed those flags while silently losing a shared beam. The candidate was rejected; that observation does not establish that alpha.11 is currently dropping beams.

Add input-material coverage checks before replacing originals. Samples must first be verified inside their actual input solid, so hollow or concave profiles are not judged using an empty profile center. Include finite volume, connected-component expectations, and preserved openings; use section checks where meaningful. If validation fails, keep the valid original members and identify the suspect joint. Retry alternatives after invalid nonempty results as well as null results.

**Acceptance:** a valid closed result deliberately missing a span is rejected; a genuinely disconnected assembly remains separate; hollow openings are preserved. Never inflate tolerance or discard a member merely to obtain a solid flag.

### 2. High — Unjoined orientation depends on other selected rails

**Confirmed by native measurements.** [GeometryEngine.cs](../src/GeometryEngine.cs#L47) computes a fitted plane across the full curved batch even when joining is off. That plane overrides the individual rail's frame. Selecting an unrelated, differently oriented loop changes an existing member's orientation. Two circular rails with 2 × 4 rectangular sections reproduce it: one rail's section bounds in its own reference axes change from 2 × 4 to approximately 3.732 × 4.464 after adding a 60° tilted loop. Section area stays 8, confirming unwanted rotation rather than a change in material area. Reordering the mixed selection does not resolve it.

This also affects preview confidence: [StudioDialog.cs](../src/StudioDialog.cs#L335) previews only the first 200 rails, while creation builds all selected rails. The first 200 can be evaluated in a different frame context during creation. Joining introduces a second, explicit difference in connectivity between sample and full builds.

Use stable individual frames for independent members. For joined members, define a deliberate reference frame per connected component, or expose a user-selected reference. Preview and creation must share the same frame/topology context.

**Acceptance:** an unjoined rectangular member has equivalent sections alone, in a mixed-plane batch, and after selection reordering. A 201-rail test verifies the previewed members against final creation. Direction-sensitive profiles must have documented reversal behavior.

**Trial fix:** gating the shared frame on `JoinMembers` makes the small-case comparisons pass with zero measured change. The larger translated-circle 200/201 case exposes additional sweep failures, so this candidate is not installed or promoted into the production source. Its build/report remain under `/private/tmp/pipe-qa-frame-check` and `build/review/qa-frame-fix-native.json`. The new `rhino_batch_invariance.py` intentionally fails the current alpha.11 behavior and is not yet part of the passing release suite.

### 3. High — Joint topology needs a dedicated QC fixture

**Coverage gap and comparison gap.** Existing section tests deliberately measure long spans away from corners. They prove alpha.11's alignment fix, not the quality of the short returns and triple nodes visible here. Shared-span deduplication compares ordinary section samples while actual miter end polygons are constructed separately; matching middle spans do not necessarily have interchangeable ends.

Build a network of unique spans and junctions before assigning end treatments. Define explicit miter, trim, and merge behavior; do not treat Boolean union as a universal joint-design operation. Diagnose short-segment clearance and tight bends before silently compressing transition allowances.

**Acceptance:** shared-edge pairs and three-/four-way spatial nodes remain complete after rail shuffling/reversal. Joint neighborhoods have no unintended gaps, thin fins, or duplicate material; intended openings remain open. Cross-section area is not expected to remain constant inside an intentional miter itself.

### 4. High — Failures and partial success need to be visible in the model

**Confirmed UX gap.** The panel displays only the first issue string. Full details are written to command history, and creation can close the panel after adding only the valid subset. “Member count” also mixes input-rail success with output-solid counts after joining.

Introduce structured issues containing rail identity, stage, severity, and action. Add an issue list with **Select / Zoom to rail**. Show separate counts for selected rails, successful rails, failed rails, output solids, and join outcome. Name partial creation **Create valid members (N)** and retain a useful completion summary.

**Acceptance:** a mixed-success cage clearly identifies every skipped rail and failed join before creation; a reduced solid count from successful joining is not reported as a failed rail.

### 5. Medium — Display clutter obscures geometry diagnosis

**Confirmed preview behavior; screenshot cause remains uncertain.** [Preview.cs](../src/Preview.cs#L26) always draws Brep wires, even with shaded preview. Ordinary Rhino display of created objects can add its own edges and source-curve clutter independently.

Offer shaded inspection, edge inspection, and diagnostic topology modes, with a separate source-rail visibility control. Mark suspect regions using issue status. Include a start section, local axes, and direction arrow for the active rail. Hiding edges must never be used as evidence that overlapping geometry is fixed.

**Acceptance:** a user can inspect the form with minimal clutter, then reveal topology and issues without rebuilding geometry or losing the selected rail.

### 6. Medium — Long builds need an explicit interaction strategy

**Confirmed synchronous work; interactive cage timings not yet measured.** The UI timer directly runs native generation. Create rebuilds the sample preview and, for large batches, then builds the full selection. Joining can be expensive even on small curved groups. The 2,501-rail pass covers separated straight members, not a dense curved network.

Measure selection, preview, full validation, and creation separately. Keep the last valid preview marked stale while settings change. Offer a draft preview and an explicit full update for expensive joins; provide phase/progress feedback. Preserve UI and document lifecycle rules rather than moving Rhino kernel calls onto arbitrary background threads.

**Acceptance:** benchmark the curved cage at 1/20/200/201 rails; define measured latency budgets; Cancel/reopen and document switching remain safe; no stale preview is described as current validated output.

### 7. Medium — Repeating and editing need complete settings

**Confirmed workflow gap.** Settings reset on every invocation. Created metadata omits key inputs including dimensions, thickness, rotation, caps, and lumber size. Static output cannot currently be rebuilt reliably from its stored properties.

First remember the last valid setup with a clear Reset. Store complete, versioned settings and units before implementing Edit/Rebuild or named presets. Keep custom profile geometry/origin deliberate and independent of stale document IDs. Put units beside dimension fields, show actual lumber dimensions, and replace taper text with an editable percentage/scale list.

**Acceptance:** reopening restores useful dimensions without stale selections; an eventual edit rebuilds the intended members in one Undo step; tiny positive dimensions are not displayed as zero.

### 8. High for release reporting — Green test summaries need outcome categories

**Confirmed reporting and test gap.** Some passing suites verify that an unsupported join fails safely. Kinked taper is excluded from the 172 passing cap cases. Report **supported**, **fallback verified**, **known failure**, and **untested**, rather than treating these as equivalent successful geometry.

The density test also sorts individual-member volumes before comparison, losing source association. Current Rectangle volumes are `[1393.26722, 1389.23636]`, while the same-order historical baseline is `[1382.85576, 1389.48554]`. The first rail changes **+0.7529%**, exceeding the nominal 0.5% individual-member budget, but sorting cross-pairs the bodies and passes. This is a real assertion/claim mismatch, not proof the new corner geometry is worse. Compare by rail identity and explicitly review intended volume changes before approving a new baseline.

**Acceptance:** per-rail changes cannot pass by swapping identities; failed-join paths also verify source CRCs/counts; UI skips stay visible; host validation is reported separately from native geometry checks.

## Proposed implementation order

| Pass | Deliverable | Exit condition |
| --- | --- | --- |
| 1 — Trust | Stable independent frames; preview/full context; post-join coverage; source-associated volume assertions; explicit capability outcomes | Invariance and missing-span regressions pass; no hidden acceptance exceptions |
| 2 — Inspect | Issue list and Select/Zoom; meaningful counts; shaded/edge/diagnostic preview; axes/direction | A partial cage can be understood and corrected without hunting through command history |
| 3 — Joints | Unique span/node topology, clearance diagnostics, deliberate end treatments | Spatial shared-edge, triple-node and short-return fixtures pass geometry and fixed-view visual QC |
| 4 — Iterate | Remember settings, complete metadata, presets/editing; measured preview strategy | Repeat and revise reliably in one Undo step, with useful performance feedback |

## Minimum repeatable QA matrix

| Dimension | Cases / measurements |
| --- | --- |
| Topology | One closed loop; shared-edge pair; three-/four-way node; synthetic full cage; disconnected extra component |
| Sections | Circle, Square, Rectangle, one asymmetric profile, custom hollow; long spans and locations immediately before/after joints |
| Settings | Join off/on; centered/inside/outside; rotation; small/large section; taper tracked separately from constant section |
| Invariance | Alone/batch; shuffled order; reversed rails; unrelated differently oriented component; 200-preview/201-create |
| Material | Intended span coverage, missing/duplicate material, preserved openings, components, signed finite volumes, cap planes |
| Preservation | Source CRC/count/layers/selection; normal-command Undo/Redo; Cancel/reopen; document close/switch |
| Scale | Inch and millimeter copies with proportionally scaled tolerances |
| Experience | Find each issue; inspect without wire clutter; restore settings; understand partial success |
| Performance | Real curved networks at 1/20/200/201 rails; preview/full-build time and responsiveness |
| Hosts | Current Rhino 8 Mac; Rhino 7 and Windows remain separate checks |

Before wider publication, require the cage's material/opening checks, preview/final agreement, and a current registered-command Undo/Redo pass. Existing alpha.11 improvements remain useful; this review narrows what their passing tests actually establish.

## Audit artifacts and current status

- `tests/fixtures/qa_spatial_cage.3dm`: generated synthetic rounded/warped cage, 24 closed face borders, 48 unique shared curved edges, 26 junctions. Generate it with `tests/create_qa_cage.py` inside Rhino. It is a repeatable input, not a passing full-cage benchmark.
- `tests/rhino_batch_invariance.py`: new native regression exposing the selection-context bug, plus a 200/201 boundary case when the smaller case passes.
- `build/review/batch-invariance-alpha11-before.json`: measured alpha.11 reproduction.
- `build/review/qa-frame-fix-native.json`: trial outcome, including the additional sweep failures at larger translated coordinates.
- The screenshot model could not be recovered; no active model objects were restored or modified.
- This audit changes no installed plugin behavior. Alpha.11 remains the installed version. The report, new tests, and synthetic fixture are the deliverables; unresolved findings are release gates, not silently accepted successes.
