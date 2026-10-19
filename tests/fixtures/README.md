# Converted face borders

`converted_face_borders.3dm` contains the two closed NURBS polycurves supplied by Noah in `PIPE-TEST.3dm` for the SubD → NURBS → DupFaceBorder regression. The fixture includes only the curves, generic object names, and model units/tolerances; it omits the original model metadata.

Both borders have five segments, sharp corners at their original seams, and short curved returns. They share a curved edge. Test circle, square, and rectangular sections across the corners and closure, and inspect the geometry as well as its validity/solid flags.

Run `tests/rhino_actual_border.py` for square/rectangle and `tests/rhino_round_border.py` for circular sections inside Rhino. Circular assembly joins remain unresolved; the round regression explicitly checks preservation after a join failure. `PIPESTUDIO_BORDER_FIXTURE` can point to another model for diagnosis.
