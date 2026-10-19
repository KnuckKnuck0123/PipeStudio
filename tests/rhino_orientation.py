"""Check oriented rectangular section dimensions in disposable Rhino documents.

Run inside Rhino; PIPESTUDIO_ASSEMBLY optionally selects a candidate DLL.
"""
import math
import os
import traceback
import Rhino
import Rhino.Geometry as rg
import System
from System import Array, Object, Guid
from System.Collections.Generic import List
from System.Reflection import BindingFlags

root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
review = os.path.join(root, 'build', 'review')
os.makedirs(review, exist_ok=True)
report = []
failures = []
assembly = System.Reflection.Assembly.LoadFrom(os.environ.get(
    'PIPESTUDIO_ASSEMBLY', os.path.join(root, 'bin/Release/net7.0/PipeStudio.dll')))
settings_type = assembly.GetType('PipeStudio.ProfileSettings')
kind_type = assembly.GetType('PipeStudio.ProfileKind')
build = assembly.GetType('PipeStudio.GeometryEngine').GetMethod(
    'Build', BindingFlags.Static | BindingFlags.NonPublic)


def log(message):
    report.append(message)
    with open(os.path.join(review, 'orientation-regression.txt'), 'w') as stream:
        stream.write('\n'.join(report))


angle = math.radians(35)
planes = [
    ('XY', rg.Vector3d.XAxis, rg.Vector3d.YAxis),
    ('XZ', rg.Vector3d.XAxis, rg.Vector3d.ZAxis),
    ('YZ', rg.Vector3d.YAxis, rg.Vector3d.ZAxis),
    ('tilted', rg.Vector3d.XAxis, rg.Vector3d(0, math.cos(angle), math.sin(angle))),
]
executed = 0
for name, along, inward in planes:
    depth = rg.Vector3d.CrossProduct(along, inward)
    depth.Unitize()
    origin = rg.Point3d.Origin
    midpoint = origin + along * 10
    for rotation in [0, 90]:
        for reverse in [False, True]:
            measured = {}
            for joined in [False, True]:
                executed += 1
                label = '%s-r%s-reverse%s-join%s' % (name, rotation, reverse, joined)
                doc = None
                curve = None
                batch = None
                contours = []
                try:
                    points = [origin, origin + along * 20,
                              origin + along * 20 + inward * 20,
                              origin + inward * 20, origin]
                    curve = rg.PolylineCurve(points)
                    if reverse:
                        curve.Reverse()
                    doc = Rhino.RhinoDoc.CreateHeadless(None)
                    doc.ModelUnitSystem = Rhino.UnitSystem.Inches
                    doc.ModelAbsoluteTolerance = .01
                    ids = List[Guid]()
                    ids.Add(doc.Objects.AddCurve(curve))
                    crc = doc.Objects.FindId(ids[0]).Geometry.DataCRC(0)
                    settings = System.Activator.CreateInstance(settings_type)
                    settings.Kind = System.Enum.Parse(kind_type, 'Rectangle')
                    settings.Width = 2
                    settings.Height = 4
                    settings.RotationDegrees = rotation
                    settings.JoinMembers = joined
                    batch = build.Invoke(None, Array[Object]([doc, ids, settings]))
                    bodies = [b for m in batch.Members for b in m.Breps]
                    assert batch.Errors.Count == 0, str(list(batch.Errors))
                    assert len(bodies) == 1 and bodies[0].IsValid and bodies[0].IsSolid, 'invalid output'
                    contours.extend(rg.Brep.CreateContourCurves(bodies[0], rg.Plane(midpoint, along)))
                    candidates = []
                    for contour in contours:
                        if not contour.IsClosed:
                            continue
                        mass = rg.AreaMassProperties.Compute(contour)
                        if mass is not None:
                            try:
                                candidates.append((mass.Centroid.DistanceTo(midpoint), contour))
                            finally:
                                mass.Dispose()
                    assert candidates, 'missing closed midspan contour'
                    section = min(candidates, key=lambda item: item[0])[1]
                    success, polyline = section.TryGetPolyline()
                    assert success, 'section is not a rectangle'
                    widths = [(p - midpoint) * inward for p in polyline]
                    depths = [(p - midpoint) * depth for p in polyline]
                    size = (max(widths) - min(widths), max(depths) - min(depths))
                    expected = (2, 4) if rotation == 0 else (4, 2)
                    assert all(abs(a-b) < .02 for a,b in zip(size, expected)), 'oriented size %s expected %s' % (size, expected)
                    assert doc.Objects.Count == 1 and doc.Objects.FindId(ids[0]).Geometry.DataCRC(0) == crc, 'source changed'
                    measured[joined] = size
                    log('%s PASS width=%.5f depth=%.5f' % (label, size[0], size[1]))
                except Exception:
                    failures.append(label)
                    log('%s FAIL\n%s' % (label, traceback.format_exc()))
                finally:
                    for contour in contours:
                        contour.Dispose()
                    if batch is not None:
                        batch.Dispose()
                    if doc is not None:
                        doc.Dispose()
                    if curve is not None:
                        curve.Dispose()
            if len(measured) == 2:
                assert all(abs(a-b) < .02 for a,b in zip(measured[False], measured[True])), 'joining changed section orientation'

log('Executed %s orientation cases; failures=%s' % (executed, len(failures)))
if failures:
    raise AssertionError('Orientation regressions: ' + ', '.join(failures))
