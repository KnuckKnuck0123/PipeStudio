"""Measure rectangular sections of the exact curved-border fixture in Rhino.

Uses a disposable document and independent contour area/perimeter measurements.
PIPESTUDIO_ASSEMBLY and PIPESTUDIO_BORDER_FIXTURE select candidate inputs.
"""
import json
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
report_path = os.path.join(review, 'border-sections-regression.json')
report = {'cases': [], 'status': 'RUNNING'}
source = doc = batch = None


def save_report():
    with open(report_path, 'w') as stream:
        json.dump(report, stream, indent=2)


def closest_section(bodies, point, tangent):
    measurements = []
    for body in bodies:
        contours = rg.Brep.CreateContourCurves(body, rg.Plane(point, tangent))
        if contours is None:
            continue
        for contour in contours:
            try:
                if not contour.IsClosed:
                    continue
                mass = rg.AreaMassProperties.Compute(contour)
                if mass is None:
                    continue
                try:
                    measurements.append((mass.Centroid.DistanceTo(point),
                                         mass.Area, contour.GetLength()))
                finally:
                    mass.Dispose()
            finally:
                contour.Dispose()
    assert measurements, 'No closed section contour at the sampled rail station'
    return min(measurements, key=lambda item: item[0])


try:
    assembly = System.Reflection.Assembly.LoadFrom(os.environ.get(
        'PIPESTUDIO_ASSEMBLY', os.path.join(root, 'bin/Release/net7.0/PipeStudio.dll')))
    settings_type = assembly.GetType('PipeStudio.ProfileSettings')
    kind_type = assembly.GetType('PipeStudio.ProfileKind')
    build = assembly.GetType('PipeStudio.GeometryEngine').GetMethod(
        'Build', BindingFlags.Static | BindingFlags.NonPublic)
    source = Rhino.FileIO.File3dm.Read(os.environ.get(
        'PIPESTUDIO_BORDER_FIXTURE', os.path.join(root, 'tests/fixtures/converted_face_borders.3dm')))
    assert source is not None, 'Cannot read border fixture'
    doc = Rhino.RhinoDoc.CreateHeadless(None)
    doc.ModelUnitSystem = source.Settings.ModelUnitSystem
    doc.ModelAbsoluteTolerance = source.Settings.ModelAbsoluteTolerance
    doc.ModelAngleToleranceRadians = source.Settings.ModelAngleToleranceRadians
    ids = List[Guid]()
    for obj in source.Objects:
        if isinstance(obj.Geometry, rg.Curve):
            ids.Add(doc.Objects.AddCurve(obj.Geometry))
    assert ids.Count == 2, 'Expected the supplied two-border fixture'
    before = [doc.Objects.FindId(key).Geometry.DataCRC(0) for key in ids]
    original_count = doc.Objects.Count
    tolerance = doc.ModelAbsoluteTolerance

    for kind in ['Square', 'Rectangle']:
        width, depth = 2.0, (2.0 if kind == 'Square' else 4.0)
        expected_area = width * depth
        expected_perimeter = 2 * (width + depth)
        # A boundary uncertainty of one model tolerance contributes at most
        # roughly perimeter*tolerance to area. Enforce 1% when that is larger.
        area_tolerance = max(expected_area * .01, expected_perimeter * tolerance)
        perimeter_tolerance = max(expected_perimeter * .01, 8 * tolerance)
        center_tolerance = max(min(width, depth) * .01, 2 * tolerance)
        for joined in [False, True]:
            settings = System.Activator.CreateInstance(settings_type)
            settings.Kind = System.Enum.Parse(kind_type, kind)
            settings.Width = width
            settings.Height = depth
            settings.JoinMembers = joined
            case = {'profile': kind, 'joined': joined, 'sections': []}
            report['cases'].append(case)
            save_report()
            batch = build.Invoke(None, Array[Object]([doc, ids, settings]))
            try:
                assert batch.Errors.Count == 0, str(list(batch.Errors))
                bodies = [body for member in batch.Members for body in member.Breps]
                assert len(bodies) == (1 if joined else 2), 'Unexpected solid count'
                assert all(body.IsValid and body.IsSolid for body in bodies)
                for rail_index, rail_id in enumerate(ids):
                    rail = doc.Objects.FindId(rail_id).Geometry
                    segments = rail.DuplicateSegments()
                    try:
                        for segment_index, segment in enumerate(segments):
                            if segment.GetLength() < max(10.0, 4 * max(width, depth)):
                                continue
                            # The stations are interior to long spans, away from
                            # miter corner transitions and neighboring branches.
                            for fraction in [.25, .5, .75]:
                                ok, parameter = segment.NormalizedLengthParameter(fraction)
                                assert ok, 'Cannot locate section station'
                                point = segment.PointAt(parameter)
                                distance, area, perimeter = closest_section(
                                    bodies, point, segment.TangentAt(parameter))
                                measurement = {
                                    'rail': rail_index, 'segment': segment_index,
                                    'fraction': fraction, 'center_distance': distance,
                                    'area': area, 'perimeter': perimeter,
                                }
                                case['sections'].append(measurement)
                                save_report()
                                label = '%s join=%s rail=%s segment=%s station=%s' % (
                                    kind, joined, rail_index, segment_index, fraction)
                                assert not any(math.isnan(value) or math.isinf(value)
                                               for value in [distance, area, perimeter]), label + ': nonfinite measurement'
                                assert distance <= center_tolerance, label + ': section moved off rail'
                                assert abs(area - expected_area) <= area_tolerance, label + ': section area changed'
                                assert abs(perimeter - expected_perimeter) <= perimeter_tolerance, label + ': section perimeter changed'
                    finally:
                        for segment in segments:
                            segment.Dispose()
                assert case['sections'], 'No long-span sections were measured'
                assert doc.Objects.Count == original_count, 'Build changed source document object count'
                assert before == [doc.Objects.FindId(key).Geometry.DataCRC(0) for key in ids], \
                    'Build modified source rail geometry'
                case['status'] = 'PASS'
                save_report()
            finally:
                batch.Dispose()
                batch = None
    report['status'] = 'PASS'
    report['section_count'] = sum(len(case['sections']) for case in report['cases'])
    save_report()
    print('PASS: %s measured curved-border sections in four square/rectangle join cases' % report['section_count'])
except:
    report['status'] = 'FAIL'
    report['traceback'] = traceback.format_exc()
    save_report()
    raise
finally:
    if batch is not None:
        batch.Dispose()
    if doc is not None:
        doc.Dispose()
    if source is not None:
        source.Dispose()
