"""Native Rhino assembly regression. Uses disposable documents only.

PIPESTUDIO_ASSEMBLY selects a candidate DLL. PIPESTUDIO_ASSEMBLY_CASE filters
case labels by substring (for example: adjacent-Square-r0).
"""
import os
import math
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
output = Rhino.FileIO.File3dm()
output.Settings.ModelUnitSystem = Rhino.UnitSystem.Inches


def log(message):
    report.append(message)
    with open(os.path.join(review, 'assemblies-regression.txt'), 'w') as stream:
        stream.write('\n'.join(report))


def polygon(points):
    points = [rg.Point3d(*p) for p in points]
    return rg.PolylineCurve(points + [points[0]])


def rectangle(x, y, width=20, height=20, z=0):
    return polygon([(x, y, z), (x+width, y, z),
                    (x+width, y+height, z), (x, y+height, z)])


def make_case(name):
    if name == 'plain-line':
        return [rg.LineCurve(rg.Point3d(0, 0, 0), rg.Point3d(20, 0, 0))], 1
    if name == 'plain-L':
        return [rg.PolylineCurve([rg.Point3d(0, 0, 0), rg.Point3d(20, 0, 0),
                                  rg.Point3d(20, 20, 0)])], 1
    if name == 'plain-Z':
        return [rg.PolylineCurve([rg.Point3d(0, 0, 0), rg.Point3d(20, 0, 0),
                                  rg.Point3d(20, 20, 0), rg.Point3d(40, 20, 0)])], 1
    if name == 'plain-closed':
        return [rectangle(0, 0)], 1
    if name == 'parallel-overlap':
        return [rg.LineCurve(rg.Point3d(0, y, 0), rg.Point3d(20, y, 0))
                for y in [0, 1]], 1
    if name == 'adjacent':
        return [rectangle(0, 0), rectangle(20, 0)], 1
    if name == 'partial-edge':
        return [rectangle(0, 0), rectangle(20, 10)], 1
    if name == 'duplicate-reversed':
        first = rectangle(0, 0)
        reverse = first.DuplicateCurve()
        reverse.Reverse()
        return [first, first.DuplicateCurve(), reverse], 1
    if name == 'disjoint':
        return [rectangle(0, 0), rectangle(60, 0)], 2
    corners = [rg.Point3d(x, y, z) for z in [0, 20]
               for y in [0, 20] for x in [0, 20]]
    if name == 'box-edges':
        pairs = [(0,1),(1,3),(3,2),(2,0),(4,5),(5,7),
                 (7,6),(6,4),(0,4),(1,5),(2,6),(3,7)]
        return [rg.LineCurve(corners[a], corners[b]) for a,b in pairs], 1
    if name in ('box-faces', 'plain-box-faces'):
        loops = [(0,1,3,2),(4,6,7,5),(0,4,5,1),
                 (2,3,7,6),(0,2,6,4),(1,5,7,3)]
        return [rg.PolylineCurve([corners[i] for i in loop] + [corners[loop[0]]])
                for loop in loops], (6 if name == 'plain-box-faces' else 1)
    if name == 'three-adjacent':
        return [rectangle(0, 0), rectangle(20, 0), rectangle(20, 20)], 1
    raise ValueError(name)


def control_points(brep):
    count = 0
    for surface in brep.Surfaces:
        nurbs = surface.ToNurbsSurface()
        try:
            count += nurbs.Points.CountU * nurbs.Points.CountV
        finally:
            nurbs.Dispose()
    return count


assembly = System.Reflection.Assembly.LoadFrom(os.environ.get(
    'PIPESTUDIO_ASSEMBLY', os.path.join(root, 'bin/Release/net7.0/PipeStudio.dll')))
settings_type = assembly.GetType('PipeStudio.ProfileSettings')
kind_type = assembly.GetType('PipeStudio.ProfileKind')
build = assembly.GetType('PipeStudio.GeometryEngine').GetMethod(
    'Build', BindingFlags.Static | BindingFlags.NonPublic)
case_filter = os.environ.get('PIPESTUDIO_ASSEMBLY_CASE', '')
executed = 0

for case in ['plain-line', 'plain-L', 'plain-Z', 'plain-closed',
             'adjacent', 'partial-edge', 'duplicate-reversed', 'three-adjacent',
             'box-edges', 'box-faces', 'disjoint', 'parallel-overlap', 'plain-box-faces']:
    plain = case.startswith('plain-')
    for kind in ['Circle', 'Square', 'Rectangle']:
        if case == 'plain-box-faces' and kind == 'Circle':
            continue
        for rotation in ([0] if plain and kind == 'Circle' else [0, 30, 90]):
            label = '%s-%s-r%s' % (case, kind, rotation)
            if case_filter and case_filter not in label:
                continue
            executed += 1
            doc = None
            batch = None
            curves = []
            try:
                curves, expected = make_case(case)
                doc = Rhino.RhinoDoc.CreateHeadless(None)
                doc.ModelUnitSystem = Rhino.UnitSystem.Inches
                doc.ModelAbsoluteTolerance = .01
                ids = List[Guid]()
                for curve in curves:
                    ids.Add(doc.Objects.AddCurve(curve))
                original_count = doc.Objects.Count
                original_crc = [doc.Objects.FindId(i).Geometry.DataCRC(0) for i in ids]
                settings = System.Activator.CreateInstance(settings_type)
                settings.Kind = System.Enum.Parse(kind_type, kind)
                settings.Width = 2
                settings.Height = 4
                settings.RotationDegrees = rotation
                settings.JoinMembers = not plain
                settings.CapEnds = True
                batch = build.Invoke(None, Array[Object]([doc, ids, settings]))
                bodies = [body for member in batch.Members for body in member.Breps]
                log('%s members=%s bodies=%s expected=%s errors=%s' %
                    (label, batch.Members.Count, len(bodies), expected, list(batch.Errors)))
                for index, body in enumerate(bodies):
                    log('  body%s valid=%s solid=%s faces=%s surface-CPs=%s' %
                        (index, body.IsValid, body.IsSolid, body.Faces.Count,
                         control_points(body)))
                assert doc.Objects.Count == original_count, 'source object count changed'
                assert original_crc == [doc.Objects.FindId(i).Geometry.DataCRC(0) for i in ids], 'source geometry changed'
                assert batch.Errors.Count == 0, 'reported build errors'
                assert len(bodies) == expected, 'unexpected connected component count'
                assert all(body.IsValid and body.IsSolid for body in bodies), 'invalid or open output'
                if case != 'parallel-overlap':
                    # Other fixtures have an unobstructed first member along +X.
                    # Measure its midspan so a valid union cannot silently enlarge it.
                    contours = []
                    for body in bodies:
                        contours.extend(rg.Brep.CreateContourCurves(body,
                            rg.Plane(rg.Point3d(10, 0, 0), rg.Vector3d.XAxis)))
                    measured = []
                    try:
                        for contour in contours:
                            if not contour.IsClosed:
                                continue
                            mass = rg.AreaMassProperties.Compute(contour)
                            if mass is None:
                                continue
                            try:
                                measured.append((mass.Centroid.DistanceTo(rg.Point3d(10, 0, 0)),
                                                 mass.Area, contour.GetLength()))
                            finally:
                                mass.Dispose()
                        assert measured, 'no closed midspan section'
                        _, area, perimeter = min(measured)
                        expected_area = math.pi if kind == 'Circle' else 4 if kind == 'Square' else 8
                        expected_perimeter = 2 * math.pi if kind == 'Circle' else 8 if kind == 'Square' else 12
                        assert abs(area - expected_area) < .02, 'section area changed'
                        assert abs(perimeter - expected_perimeter) < .02, 'section dimensions changed'
                    finally:
                        for contour in contours:
                            contour.Dispose()
                layer = Rhino.DocObjects.Layer()
                layer.Name = label
                output.AllLayers.Add(layer)
                layer_index = output.AllLayers.FindName(label, Guid.Empty).Index
                attributes = Rhino.DocObjects.ObjectAttributes()
                attributes.LayerIndex = layer_index
                attributes.Name = label
                for body in bodies:
                    output.Objects.AddBrep(body, attributes)
                log('  PASS')
            except Exception:
                failures.append(label)
                log('  FAIL ' + traceback.format_exc())
            finally:
                if batch is not None:
                    batch.Dispose()
                if doc is not None:
                    doc.Dispose()
                for curve in curves:
                    curve.Dispose()

assert output.Write(os.path.join(review, 'assemblies-regression.3dm'), 8)
output.Dispose()
log('Executed %s cases; %s failed: %s' % (executed, len(failures), ', '.join(failures)))
assert executed > 0, 'case filter matched no cases'
assert not failures, 'assembly regression failures: ' + ', '.join(failures)
