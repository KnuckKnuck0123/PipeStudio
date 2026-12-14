"""Unjoined curved sections must not depend on unrelated selected rails.

Run inside Rhino with optional PIPESTUDIO_ASSEMBLY. First compare two closed
curved rails in different planes alone, together, and in reversed selection
order. If that small case passes, compare the first member of a 200-rail
preview subset with the same member in the full 201-rail selection.

All geometry lives in a disposable headless document. Generated Brep CRCs are
not used: independent contours measure section dimensions and placement in
each rail's own plane. Source CRCs and object counts are checked after builds.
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
report_path = os.path.join(review, 'batch-invariance-regression.json')
report = {'status': 'RUNNING', 'cases': [], 'comparisons': [], 'failures': []}
doc = None
source_ids = []
rail_planes = {}
fractions = [.125, .25, .375, .625, .75, .875]
measurement_tolerance = .03


def save_report():
    with open(report_path, 'w') as stream:
        json.dump(report, stream, indent=2)


def add_circle(plane, radius):
    curve = rg.Circle(plane, radius).ToNurbsCurve()
    try:
        key = doc.Objects.AddCurve(curve)
        assert key != Guid.Empty, 'Cannot add test rail'
        source_ids.append(key)
        rail_planes[str(key)] = plane
        return key
    finally:
        curve.Dispose()


def section_measurement(bodies, rail, plane, fraction):
    ok, parameter = rail.NormalizedLengthParameter(fraction)
    assert ok, 'Cannot locate section station'
    point = rail.PointAt(parameter)
    tangent = rail.TangentAt(parameter)
    inward = plane.Origin - point
    assert inward.Unitize(), 'Invalid radial direction'
    frame = rg.Plane(point, inward, plane.Normal)
    candidates = []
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
                    delta = mass.Centroid - point
                    center_distance = delta.Length
                    contour.Transform(rg.Transform.PlaneToPlane(frame, rg.Plane.WorldXY))
                    bounds = contour.GetBoundingBox(True)
                    candidates.append({
                        'fraction': fraction,
                        'width': bounds.Max.X - bounds.Min.X,
                        'depth': bounds.Max.Y - bounds.Min.Y,
                        'center_x': delta * inward,
                        'center_y': delta * plane.Normal,
                        'center_distance': center_distance,
                        'area': mass.Area,
                    })
                finally:
                    mass.Dispose()
            finally:
                contour.Dispose()
    assert candidates, 'No closed contour at station %s' % fraction
    result = min(candidates, key=lambda item: item['center_distance'])
    assert all(not math.isnan(result[name]) and not math.isinf(result[name])
               for name in ['width', 'depth', 'center_x', 'center_y', 'area']), \
        'Nonfinite section measurement'
    return result


def run_case(name, selected_ids, measured_ids):
    case = {'name': name, 'selected_count': len(selected_ids),
            'status': 'RUNNING', 'rails': {}}
    report['cases'].append(case)
    save_report()
    batch = None
    before = [doc.Objects.FindId(key).Geometry.DataCRC(0) for key in source_ids]
    original_count = doc.Objects.Count
    try:
        ids = List[Guid]()
        for key in selected_ids:
            ids.Add(key)
        batch = build.Invoke(None, Array[Object]([doc, ids, settings]))
        case['errors'] = [str(error) for error in batch.Errors]
        assert batch.Errors.Count == 0, str(case['errors'])
        assert batch.Members.Count == len(selected_ids), 'Member count changed'
        by_rail = {}
        for member in batch.Members:
            key = str(member.RailId)
            assert key not in by_rail, 'Duplicate source association'
            assert member.Breps.Count == 1, 'Expected one body per unjoined rail'
            assert all(body.IsValid and body.IsSolid for body in member.Breps), \
                'Invalid or open result'
            by_rail[key] = list(member.Breps)
        for key in measured_ids:
            rail_key = str(key)
            assert rail_key in by_rail, 'Missing source association'
            rail = doc.Objects.FindId(key).Geometry
            case['rails'][rail_key] = [section_measurement(
                by_rail[rail_key], rail, rail_planes[rail_key], fraction)
                for fraction in fractions]
            save_report()
        case['status'] = 'PASS'
    except:
        case['status'] = 'FAIL'
        case['error'] = traceback.format_exc()
        report['failures'].append(name + ': build or measurement failed')
    finally:
        if batch is not None:
            batch.Dispose()
        assert doc.Objects.Count == original_count, name + ': source object count changed'
        assert before == [doc.Objects.FindId(key).Geometry.DataCRC(0) for key in source_ids], \
            name + ': source rail geometry changed'
        save_report()
    return case


def compare(name, reference, candidate, measured_ids):
    comparison = {'name': name, 'status': 'RUNNING', 'maximum_dimension_change': 0.0,
                  'maximum_center_change': 0.0}
    report['comparisons'].append(comparison)
    try:
        assert reference['status'] == 'PASS' and candidate['status'] == 'PASS', \
            'A build or section measurement failed'
        for key in measured_ids:
            old = reference['rails'][str(key)]
            new = candidate['rails'][str(key)]
            for first, second in zip(old, new):
                dimension_change = max(abs(first[name] - second[name])
                                       for name in ['width', 'depth'])
                center_change = math.sqrt(sum((first[name] - second[name]) ** 2
                                              for name in ['center_x', 'center_y']))
                comparison['maximum_dimension_change'] = max(
                    comparison['maximum_dimension_change'], dimension_change)
                comparison['maximum_center_change'] = max(
                    comparison['maximum_center_change'], center_change)
        assert comparison['maximum_dimension_change'] <= measurement_tolerance, \
            'Unrelated selected rails changed oriented section dimensions'
        assert comparison['maximum_center_change'] <= measurement_tolerance, \
            'Unrelated selected rails moved the section center'
        comparison['status'] = 'PASS'
    except AssertionError as error:
        comparison['status'] = 'FAIL'
        comparison['error'] = str(error)
        report['failures'].append(name + ': ' + str(error))
    save_report()


try:
    save_report()
    assembly = System.Reflection.Assembly.LoadFrom(os.environ.get(
        'PIPESTUDIO_ASSEMBLY', os.path.join(root, 'bin/Release/net7.0/PipeStudio.dll')))
    report['assembly'] = assembly.FullName
    settings_type = assembly.GetType('PipeStudio.ProfileSettings')
    kind_type = assembly.GetType('PipeStudio.ProfileKind')
    build = assembly.GetType('PipeStudio.GeometryEngine').GetMethod(
        'Build', BindingFlags.Static | BindingFlags.NonPublic)
    settings = System.Activator.CreateInstance(settings_type)
    settings.Kind = System.Enum.Parse(kind_type, 'Rectangle')
    settings.Width, settings.Height = 2, 4
    settings.JoinMembers = False
    doc = Rhino.RhinoDoc.CreateHeadless(None)
    doc.ModelUnitSystem = Rhino.UnitSystem.Inches
    doc.ModelAbsoluteTolerance = .001
    tilted_y = rg.Vector3d(0, math.cos(math.pi / 3), math.sin(math.pi / 3))
    tilted_plane = rg.Plane(rg.Point3d(70, 0, 0), rg.Vector3d.XAxis, tilted_y)
    first = add_circle(rg.Plane.WorldXY, 20)
    second = add_circle(tilted_plane, 20)
    alone_first = run_case('XY alone', [first], [first])
    alone_second = run_case('tilted alone', [second], [second])
    for baseline in [alone_first, alone_second]:
        if baseline['status'] != 'PASS':
            continue
        for sections in baseline['rails'].values():
            assert all(abs(item['width'] - 2) <= measurement_tolerance and
                       abs(item['depth'] - 4) <= measurement_tolerance
                       for item in sections), 'Single-rail reference dimensions are incorrect'
    together = run_case('mixed planes', [first, second], [first, second])
    reversed_order = run_case('mixed planes reversed selection', [second, first], [first, second])
    compare('XY alone versus mixed planes', alone_first, together, [first])
    compare('tilted alone versus mixed planes', alone_second, together, [second])
    compare('mixed selection order', together, reversed_order, [first, second])

    if report['failures']:
        report['preview_boundary'] = {'status': 'SKIPPED',
                                      'reason': 'Small two-rail case already reproduces batch dependence'}
    else:
        # The final large, tilted rail substantially changes the full selection's
        # fitted plane. The first 200 are ordinary coplanar closed rails.
        preview_ids = [first]
        for index in range(1, 200):
            preview_ids.append(add_circle(
                rg.Plane(rg.Point3d(index * 60, 0, 0), rg.Vector3d.ZAxis), 20))
        final_rail = add_circle(rg.Plane(rg.Point3d(13000, 0, 0),
                                        rg.Vector3d.XAxis, tilted_y), 400)
        preview = run_case('preview first 200', preview_ids, [first])
        full = run_case('full 201', preview_ids + [final_rail], [first])
        compare('preview subset versus full selection', preview, full, [first])
        report['preview_boundary'] = {'status': report['comparisons'][-1]['status']}
    report['status'] = 'FAIL' if report['failures'] else 'PASS'
    save_report()
    assert not report['failures'], '\n'.join(report['failures'])
    print('PASS: unjoined curved sections retain dimensions/orientation across batch contexts')
except:
    report['status'] = 'FAIL'
    report['traceback'] = traceback.format_exc()
    save_report()
    raise
finally:
    if doc is not None:
        doc.Dispose()
