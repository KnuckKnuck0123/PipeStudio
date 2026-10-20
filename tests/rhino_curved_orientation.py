"""Measure profile orientation along planar open rails in disposable Rhino docs.

Run inside Rhino; PIPESTUDIO_ASSEMBLY optionally selects a candidate DLL.
Unlike the straight-border suite, this checks sections through curved members,
including the inflection of an S curve and the direction of an asymmetric angle.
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
station_type = assembly.GetType('PipeStudio.TaperStation')
build = assembly.GetType('PipeStudio.GeometryEngine').GetMethod(
    'Build', BindingFlags.Static | BindingFlags.NonPublic)


def log(message):
    report.append(message)
    with open(os.path.join(review, 'curved-orientation-regression.txt'), 'w') as stream:
        stream.write('\n'.join(report))


def canonical_normal(u, v):
    normal = rg.Vector3d.CrossProduct(u, v)
    normal.Unitize()
    components = [normal.X, normal.Y, normal.Z]
    dominant = max(range(3), key=lambda i: abs(components[i]))
    if components[dominant] < 0:
        normal = -normal
    return normal


def rail_for(shape, u, v):
    def point(x, y):
        return rg.Point3d.Origin + u * x + v * y
    if shape == 'spatial':
        return rg.Curve.CreateInterpolatedCurve([
            rg.Point3d(-100, -12, -20), rg.Point3d(-65, -22, 5),
            rg.Point3d(-30, -17, 28), rg.Point3d(0, 0, 0),
            rg.Point3d(30, 17, -20), rg.Point3d(65, 22, 8),
            rg.Point3d(100, 12, 25)], 3)
    if shape == 'arc':
        return rg.Arc(point(-70, 0), point(0, 35), point(70, 0)).ToNurbsCurve()
    # Symmetric interpolation makes the center a true curvature inflection.
    points = [point(-100, -12), point(-65, -22), point(-30, -17),
              point(0, 0), point(30, 17), point(65, 22), point(100, 12)]
    return rg.Curve.CreateInterpolatedCurve(points, 3)


def angle_centroid(width, height, thickness):
    # Union of the horizontal/vertical legs, subtracting their shared square.
    horizontal = width * thickness
    vertical = height * thickness
    overlap = thickness * thickness
    area = horizontal + vertical - overlap
    left = -width / 2.0
    bottom = -height / 2.0
    return ((vertical - overlap) * (left + thickness / 2.0) / area,
            (horizontal - overlap) * (bottom + thickness / 2.0) / area)


def run_case(plane_name, u, v, shape, mode, rotation, reverse, kind):
    label = '%s-%s-%s-r%s-reverse%s-%s' % (
        plane_name, shape, mode, rotation, reverse, kind)
    rail = None
    doc = None
    batch = None
    try:
        rail = rail_for(shape, u, v)
        assert rail is not None and rail.IsValid, 'invalid test rail'
        if reverse:
            rail.Reverse()
        doc = Rhino.RhinoDoc.CreateHeadless(None)
        doc.ModelUnitSystem = Rhino.UnitSystem.Inches
        doc.ModelAbsoluteTolerance = .001
        ids = List[Guid]()
        ids.Add(doc.Objects.AddCurve(rail))
        crc = doc.Objects.FindId(ids[0]).Geometry.DataCRC(0)
        settings = System.Activator.CreateInstance(settings_type)
        settings.Kind = System.Enum.Parse(kind_type, kind)
        settings.Width = 2
        settings.Height = 4
        settings.Thickness = .3
        settings.RotationDegrees = rotation
        settings.JoinMembers = False
        if kind == 'Rectangle':
            settings.OffsetX = .375
            settings.OffsetY = -.25
        if mode == 'taper':
            settings.EndScale = .6
        elif mode == 'equal-stations':
            station = System.Activator.CreateInstance(station_type)
            station.Position = .5
            station.Scale = 1
            settings.IntermediateStations.Add(station)
        batch = build.Invoke(None, Array[Object]([doc, ids, settings]))
        bodies = [body for member in batch.Members for body in member.Breps]
        assert batch.Errors.Count == 0, str(list(batch.Errors))
        assert len(bodies) == 1 and bodies[0].IsValid and bodies[0].IsSolid, 'invalid output'
        positions = [.2, .5, .8]
        normal = canonical_normal(u, v) if shape != 'spatial' else None
        spatial_frames = None
        if shape == 'spatial':
            # Rhino's dense minimal-rotation transport is the independent spatial
            # reference. Include the exact inspection/station parameters, and
            # seed at the rail start just as production section transport does.
            samples = list(rail.DivideByCount(512, True))
            inspection = []
            for position in positions:
                success, parameter = rail.NormalizedLengthParameter(position)
                assert success, 'cannot locate spatial reference section'
                inspection.append(parameter)
            all_parameters = sorted(set(samples + inspection))
            frames = rail.GetPerpendicularFrames(Array[System.Double](all_parameters))
            assert frames is not None and len(frames) == len(all_parameters), 'missing spatial reference frames'
            spatial_frames = [frames[all_parameters.index(parameter)] for parameter in inspection]
        measurements = []
        measured_scales = []
        for sample_index, position in enumerate(positions):
            success, parameter = rail.NormalizedLengthParameter(position)
            assert success, 'cannot locate test section'
            origin = rail.PointAt(parameter)
            tangent = rail.TangentAt(parameter)
            tangent.Unitize()
            if spatial_frames is not None:
                frame = rg.Plane(spatial_frames[sample_index])
            else:
                x = rg.Vector3d.CrossProduct(normal, tangent)
                x.Unitize()
                y = rg.Vector3d.CrossProduct(tangent, x)
                y.Unitize()
                frame = rg.Plane(origin, x, y)
            frame.Rotate(math.radians(rotation), frame.ZAxis)
            contours = rg.Brep.CreateContourCurves(bodies[0], frame)
            masses = []
            try:
                for contour in contours:
                    if not contour.IsClosed:
                        continue
                    mass = rg.AreaMassProperties.Compute(contour)
                    if mass is not None:
                        masses.append((mass.Centroid.DistanceTo(origin), contour, mass))
                assert masses, 'no closed contour at %.2f' % position
                _, contour, mass = min(masses, key=lambda item: item[0])
                delta = mass.Centroid - origin
                centroid = (delta * frame.XAxis, delta * frame.YAxis)
                contour.Transform(rg.Transform.PlaneToPlane(frame, rg.Plane.WorldXY))
                bounds = contour.GetBoundingBox(True)
                size = (bounds.Max.X - bounds.Min.X, bounds.Max.Y - bounds.Min.Y)
                # This suite verifies orientation, independent of Rhino's native
                # smooth taper interpolation. Area supplies the local scale;
                # projected dimensions still detect section rotation/distortion.
                scale = math.sqrt(mass.Area / 8.0) if mode == 'taper' else 1
                if mode == 'taper':
                    assert .6 - .04 < scale < 1 + .04, 'taper scale outside endpoint range'
                    measured_scales.append(scale)
                expected_size = (2 * scale, 4 * scale)
                if kind == 'Angle':
                    cx, cy = angle_centroid(2, 4, .3)
                    expected_centroid = (cx * scale, cy * scale)
                else:
                    expected_centroid = (.375, -.25)
                tolerance = .04
                assert all(abs(a-b) < tolerance for a, b in zip(size, expected_size)), \
                    'section %.2f size %s expected %s' % (position, size, expected_size)
                assert all(abs(a-b) < tolerance for a, b in zip(centroid, expected_centroid)), \
                    'section %.2f centroid %s expected %s' % (position, centroid, expected_centroid)
                measurements.append('%.2f:(%.4f,%.4f)' % (position, size[0], size[1]))
            finally:
                for _, _, mass in masses:
                    mass.Dispose()
                for contour in contours:
                    contour.Dispose()
        if mode == 'taper':
            assert all(a > b for a, b in zip(measured_scales, measured_scales[1:])), \
                'taper scale did not decrease: %s' % measured_scales
        assert doc.Objects.Count == 1 and doc.Objects.FindId(ids[0]).Geometry.DataCRC(0) == crc, 'source changed'
        log(label + ' PASS ' + ' '.join(measurements))
    except Exception:
        failures.append(label)
        log(label + ' FAIL\n' + traceback.format_exc())
    finally:
        if batch is not None:
            batch.Dispose()
        if doc is not None:
            doc.Dispose()
        if rail is not None:
            rail.Dispose()


angle = math.radians(35)
planes = [
    ('XY', rg.Vector3d.XAxis, rg.Vector3d.YAxis),
    ('XZ', rg.Vector3d.XAxis, rg.Vector3d.ZAxis),
    ('YZ', rg.Vector3d.YAxis, rg.Vector3d.ZAxis),
    ('tilted', rg.Vector3d.XAxis, rg.Vector3d(0, math.cos(angle), math.sin(angle))),
]
executed = 0
for name, u, v in planes:
    for shape in ['arc', 's']:
        for mode in ['constant', 'taper', 'equal-stations']:
            for rotation in [0, 30, 90]:
                for reverse in [False, True]:
                    run_case(name, u, v, shape, mode, rotation, reverse, 'Rectangle')
                    executed += 1
        # An angle's centroid detects 180-degree flips hidden by rectangle sizes.
        for reverse in [False, True]:
            run_case(name, u, v, shape, 'constant', 30, reverse, 'Angle')
            executed += 1
for mode in ['constant', 'taper', 'equal-stations']:
    for rotation in [0, 30]:
        for reverse in [False, True]:
            run_case('spatial', rg.Vector3d.XAxis, rg.Vector3d.YAxis,
                     'spatial', mode, rotation, reverse, 'Rectangle')
            executed += 1
log('Executed %s curved orientation cases; failures=%s' % (executed, len(failures)))
if failures:
    raise AssertionError('Curved orientation regressions: ' + ', '.join(failures))
