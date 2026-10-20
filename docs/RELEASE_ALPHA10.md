# Pipe Studio 0.10.0-alpha.10

Fixes unexpected non-circular section rotation along curved rails and removes the fixed path-selection limit.

## Changes since alpha.9

- Open planar curves keep their sections aligned to the rail plane, including vertical/tilted arcs and S curves.
- Spatial curves use section frames transported through the full rail so constant, tapered, and multi-station sections share consistent orientation.
- Select as many path curves as available memory and geometry complexity allow. The viewport previews the first 200; Create processes the full selection.

## Validation

- 172 measured curved-orientation cases pass; the previous build failed 88 of these cases.
- A 2,501-path batch produces 2,501 valid solids and preserves every source rail.
- Existing native geometry suites, 193 standalone profile assertions, both framework builds, and Yak archive integrity checks pass.
- Noah confirmed the improved curved-profile behavior in Rhino 8 macOS and approved publication.

## Known limits

- Converted-SubD circular border assemblies and some curved offset/rotated rectangular assemblies still cannot be reliably merged. Failed joins report an issue and retain valid individual members.
- Strongly folded spatial borders and tight bends may fail. Inspect generated geometry for the intended dimensions and clearance.
- Rhino 7 and Windows remain unverified native hosts. Interactive selection above 2,000 remains a manual check.

See [host validation](https://github.com/KnuckKnuck0123/PipeStudio/blob/v0.10.0-alpha.10/docs/TESTING.md) for measured results and regression coverage.
