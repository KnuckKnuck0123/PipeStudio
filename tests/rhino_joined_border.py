"""Joined converted-face border regression; run inside Rhino's Python runtime.

PIPESTUDIO_ASSEMBLY and PIPESTUDIO_BORDER_FIXTURE override the portable defaults.
Uses disposable headless documents; writes review geometry and a text report.
"""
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
doc = source = result = batch = None


def log(message):
    report.append(message)
    with open(os.path.join(review, 'joined-border-regression.txt'), 'w') as handle:
        handle.write('\n'.join(report))


def snapshot(document, ids):
    return [[document.Objects.FindId(id).Geometry.PointAt(t)
             for t in document.Objects.FindId(id).Geometry.DivideByCount(16, True)]
            for id in ids]


def unique_length(curves, tolerance):
    unique = []
    try:
        for curve in curves:
            for segment in curve.DuplicateSegments():
                points = [segment.PointAt(segment.Domain.ParameterAt(f))
                          for f in (0, .25, .5, .75, 1)]
                duplicate = any(all(a.DistanceTo(b) < tolerance for a, b in zip(points, old))
                                or all(a.DistanceTo(b) < tolerance for a, b in zip(points, reversed(old)))
                                for _, old in unique)
                if duplicate:
                    segment.Dispose()
                else:
                    unique.append((segment, points))
        return sum(segment.GetLength() for segment, _ in unique)
    finally:
        for segment, _ in unique:
            segment.Dispose()


try:
    assembly = System.Reflection.Assembly.LoadFrom(os.environ.get(
        'PIPESTUDIO_ASSEMBLY', os.path.join(root, 'bin', 'Release', 'net7.0', 'PipeStudio.dll')))
    settings_type = assembly.GetType('PipeStudio.ProfileSettings')
    kind_type = assembly.GetType('PipeStudio.ProfileKind')
    placement_type = assembly.GetType('PipeStudio.SectionPlacement')
    build = assembly.GetType('PipeStudio.GeometryEngine').GetMethod(
        'Build', BindingFlags.Static | BindingFlags.NonPublic)
    source = Rhino.FileIO.File3dm.Read(os.environ.get(
        'PIPESTUDIO_BORDER_FIXTURE', os.path.join(root, 'tests', 'fixtures', 'converted_face_borders.3dm')))
    assert source is not None, 'Cannot read border fixture'
    doc = Rhino.RhinoDoc.CreateHeadless(None)
    doc.ModelAbsoluteTolerance = source.Settings.ModelAbsoluteTolerance
    doc.ModelAngleToleranceRadians = source.Settings.ModelAngleToleranceRadians
    doc.ModelUnitSystem = source.Settings.ModelUnitSystem
    ids = List[Guid]()
    for obj in source.Objects:
        if isinstance(obj.Geometry, rg.Curve):
            ids.Add(doc.Objects.AddCurve(obj.Geometry))
    assert ids.Count == 2, 'Fixture must contain the exact pair of shared-edge borders'
    before = snapshot(doc, ids)
    before_crcs = [doc.Objects.FindId(key).Geometry.DataCRC(0) for key in ids]
    original_count = doc.Objects.Count
    length = unique_length([doc.Objects.FindId(id).Geometry for id in ids],
                           doc.ModelAbsoluteTolerance * .1)
    result = Rhino.FileIO.File3dm()
    result.Settings.ModelUnitSystem = doc.ModelUnitSystem
    result.Settings.ModelAbsoluteTolerance = doc.ModelAbsoluteTolerance
    cases = [(kind, 'Center', 0, 0) for kind in ('Square', 'Rectangle')]
    QA_CAPABILITIES = []
    if os.environ.get('PIPESTUDIO_JOIN_EXTENDED') == '1':
        cases.extend((kind, placement, 0, 0) for kind in ('Square', 'Rectangle')
                     for placement in ('Inside', 'Outside'))
        cases.extend([('Rectangle', 'Center', 90, 0), ('Rectangle', 'Center', 90, .25)])
    for kind, placement, rotation, depth in cases:
        name = '%s_%s_rotation%s_depth%s' % (kind, placement, rotation, depth)
        settings = System.Activator.CreateInstance(settings_type)
        settings.Kind = System.Enum.Parse(kind_type, kind)
        settings.Placement = System.Enum.Parse(placement_type, placement)
        settings.Width = 2
        settings.Height = 4
        settings.RotationDegrees = rotation
        settings.OffsetY = depth
        settings.JoinMembers = True
        batch = build.Invoke(None, Array[Object]([doc, ids, settings]))
        log('%s members=%s errors=%s' % (name, batch.Members.Count, list(batch.Errors)))
        # Failed-join paths must prove preservation too, before their continue.
        assert doc.Objects.Count == original_count, name + ': source document object count changed'
        assert before_crcs == [doc.Objects.FindId(key).Geometry.DataCRC(0) for key in ids], \
            name + ': source rail geometry changed'
        strict = placement == 'Center' and rotation == 0 and depth == 0
        if strict:
            assert batch.Errors.Count == 0, name + ': join reported an error'
        bodies = [body for member in batch.Members for body in member.Breps]
        if batch.Errors.Count:
            assert not strict and len(bodies) == 2, name + ': failed join must retain both valid frames'
            assert all(b.IsValid and b.IsSolid for b in bodies)
            assert all(str(error).startswith('Join:') for error in batch.Errors)
            QA_CAPABILITIES.append({'case': name, 'outcome': 'fallback_verified',
                                    'detail': 'Join failed explicitly; valid originals and source rails preserved'})
            batch.Dispose()
            batch = None
            continue
        assert batch.Members.Count == 1 and len(bodies) == 1, name + ': expected one assembly solid'
        body = bodies[0]
        assert body.IsValid and body.IsSolid, name + ': output is not a valid closed solid'
        QA_CAPABILITIES.append({'case': name, 'outcome': 'supported'})
        properties = rg.VolumeMassProperties.Compute(body)
        try:
            volume = properties.Volume
        finally:
            properties.Dispose()
        log('%s volume=%.6f unique-rail-length=%.6f' % (name, volume, length))
        assert volume > 0
        if placement == 'Center' and rotation == 0 and depth == 0:
            expected = length * (4 if kind == 'Square' else 8)
            assert abs(volume - expected) <= expected * .05, name + ': duplicate span or filled opening'
        attributes = Rhino.DocObjects.ObjectAttributes()
        attributes.Name = name
        result.Objects.AddBrep(body, attributes)
        assert doc.Objects.Count == original_count, name + ': source document object count changed'
        after = snapshot(doc, ids)
        assert all(a.DistanceTo(b) < 1e-12 for old, new in zip(before, after)
                   for a, b in zip(old, new)), name + ': source rails changed'
        batch.Dispose()
        batch = None

    disjoint = List[Guid]()
    for x in (0, 40):
        points = [rg.Point3d(x, 0, 0), rg.Point3d(x + 20, 0, 0),
                  rg.Point3d(x + 20, 20, 0), rg.Point3d(x, 20, 0), rg.Point3d(x, 0, 0)]
        curve = rg.PolyCurve()
        try:
            for index in range(4):
                curve.Append(rg.Line(points[index], points[index + 1]))
            disjoint.Add(doc.Objects.AddCurve(curve))
        finally:
            curve.Dispose()
    settings = System.Activator.CreateInstance(settings_type)
    settings.Kind = System.Enum.Parse(kind_type, 'Square')
    settings.Width = 2
    settings.JoinMembers = True
    batch = build.Invoke(None, Array[Object]([doc, disjoint, settings]))
    log('disjoint members=%s errors=%s' % (batch.Members.Count, list(batch.Errors)))
    assert batch.Errors.Count == 0
    bodies = [body for member in batch.Members for body in member.Breps]
    assert len(bodies) == 2 and all(body.IsValid and body.IsSolid for body in bodies), \
        'Disjoint loops should retain two closed solids'
    assert all(doc.Objects.FindId(id) is not None for id in disjoint)
    assert result.Write(os.path.join(review, 'PIPE-TEST-joined.3dm'), 8)
    log('PASS')
except:
    log(traceback.format_exc())
    raise
finally:
    if batch is not None:
        batch.Dispose()
    if result is not None:
        result.Dispose()
    if doc is not None:
        doc.Dispose()
    if source is not None:
        source.Dispose()
