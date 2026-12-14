"""Headless density and shape regression for the supplied converted face borders.

Run inside Rhino with optional PIPESTUDIO_ASSEMBLY and PIPESTUDIO_BORDER_FIXTURE.
Writes standalone Breps and a report under build/review; never edits the active doc.
"""
import hashlib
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
destination = os.path.join(root, 'build', 'review')
os.makedirs(destination, exist_ok=True)
report_path = os.path.join(destination, 'density-regression.txt')
report = []
doc = None
source = None
batch = None

# Alpha.5 measurements are provenance for density and historical corner-volume
# changes, not the expected shape of alpha.11's repaired individual corners.
# Counts include all stored underlying surfaces, matching the saved Brep.
baseline = {
    ('Square', False): (10820, [696.64270976641, 694.5642897646635]),
    ('Square', True): (5176, [1136.1635496803165]),
    ('Rectangle', False): (10770, [1382.855756414292, 1389.4855435971922]),
    ('Rectangle', True): (4816, [2266.8362230329913]),
}


def log(value):
    report.append(value if isinstance(value, str) else json.dumps(value, sort_keys=True))
    with open(report_path, 'w') as output:
        output.write('\n'.join(report))


def fingerprint(path):
    with open(path, 'rb') as stream:
        return hashlib.sha256(stream.read()).hexdigest()


try:
    assembly = System.Reflection.Assembly.LoadFrom(os.environ.get(
        'PIPESTUDIO_ASSEMBLY', os.path.join(root, 'bin', 'Release', 'net7.0', 'PipeStudio.dll')))
    settings_type = assembly.GetType('PipeStudio.ProfileSettings')
    kind_type = assembly.GetType('PipeStudio.ProfileKind')
    build = assembly.GetType('PipeStudio.GeometryEngine').GetMethod(
        'Build', BindingFlags.Static | BindingFlags.NonPublic)
    fixture = os.environ.get('PIPESTUDIO_BORDER_FIXTURE', os.path.join(
        root, 'tests', 'fixtures', 'converted_face_borders.3dm'))
    original_hash = fingerprint(fixture)
    source = Rhino.FileIO.File3dm.Read(fixture)
    assert source is not None, 'Could not read the regression fixture'
    doc = Rhino.RhinoDoc.CreateHeadless(None)
    doc.ModelAbsoluteTolerance = source.Settings.ModelAbsoluteTolerance
    doc.ModelAngleToleranceRadians = source.Settings.ModelAngleToleranceRadians
    doc.ModelUnitSystem = source.Settings.ModelUnitSystem
    ids = List[Guid]()
    for obj in source.Objects:
        if isinstance(obj.Geometry, rg.Curve):
            ids.Add(doc.Objects.AddCurve(obj.Geometry))
    assert ids.Count == 2, 'Density budgets apply to the two converted face borders'
    original_crcs = [doc.Objects.FindId(key).Geometry.DataCRC(0) for key in ids]
    rail_lengths = [doc.Objects.FindId(key).Geometry.GetLength() for key in ids]
    log('Assembly: ' + assembly.FullName)
    for kind in ['Square', 'Rectangle']:
        for joined in [False, True]:
            settings = System.Activator.CreateInstance(settings_type)
            settings.Kind = System.Enum.Parse(kind_type, kind)
            settings.Width = 2
            settings.Height = 4
            settings.JoinMembers = joined
            batch = build.Invoke(None, Array[Object]([doc, ids, settings]))
            assert batch.Errors.Count == 0, str(list(batch.Errors))
            bodies = [body for member in batch.Members for body in member.Breps]
            assert len(bodies) == (1 if joined else 2), 'Unexpected assembly count'
            assert all(body.IsValid and body.IsSolid for body in bodies), 'Invalid or open output'
            control_points = 0
            volumes = []
            volumes_by_rail = {}
            if not joined:
                # Preserve source identity: sorting independent body volumes can
                # compare one rail against the other rail's historical result.
                for member in batch.Members:
                    key = str(member.RailId)
                    assert key in [str(id) for id in ids], 'Unknown source rail association'
                    assert key not in volumes_by_rail, 'Duplicate source rail association'
                    assert member.Breps.Count == 1, 'Expected one independent solid per rail'
                    mass = rg.VolumeMassProperties.Compute(member.Breps[0])
                    assert mass is not None, 'Cannot measure independent member volume'
                    try:
                        volumes_by_rail[key] = mass.Volume
                    finally:
                        mass.Dispose()
            for body in bodies:
                for surface in body.Surfaces:
                    nurbs = surface.ToNurbsSurface()
                    try:
                        control_points += nurbs.Points.CountU * nurbs.Points.CountV
                    finally:
                        nurbs.Dispose()
                mass = rg.VolumeMassProperties.Compute(body)
                assert mass is not None, 'Could not measure the output volume'
                try:
                    assert mass.Volume > 0 and not math.isnan(mass.Volume) and not math.isinf(mass.Volume), \
                        'Nonfinite or nonpositive member volume'
                    volumes.append(mass.Volume)
                finally:
                    mass.Dispose()
            filename = 'density-%s-%s.3dm' % (kind.lower(), 'joined' if joined else 'individual')
            artifact_path = os.path.join(destination, filename)
            artifact = Rhino.FileIO.File3dm()
            try:
                artifact.Settings.ModelUnitSystem = doc.ModelUnitSystem
                artifact.Settings.ModelAbsoluteTolerance = doc.ModelAbsoluteTolerance
                for body in bodies:
                    artifact.Objects.AddBrep(body, Rhino.DocObjects.ObjectAttributes())
                assert artifact.Write(artifact_path, 8), 'Could not write the review Breps'
            finally:
                artifact.Dispose()
            old_points, old_volumes = baseline[(kind, joined)]
            historical_deltas = None
            ideal_volumes = None
            if not joined:
                volumes = [volumes_by_rail[str(key)] for key in ids]
                historical_deltas = [(actual - old) / old for actual, old in zip(volumes, old_volumes)]
                area = 4.0 if kind == 'Square' else 8.0
                ideal_volumes = [area * length for length in rail_lengths]
            log({'profile': kind, 'joined': joined, 'control_points': control_points,
                 'baseline_control_points': old_points, 'bytes': os.path.getsize(artifact_path),
                 'faces': sum(body.Faces.Count for body in bodies), 'volumes': volumes,
                 'volume_source_rails': None if joined else [str(key) for key in ids],
                 'historical_relative_volume_changes': historical_deltas,
                 'ideal_symmetric_sweep_volumes': ideal_volumes,
                 'volume_acceptance': ('historical_assembly_0.5_percent' if joined else
                                       'source_associated_ideal_symmetric_sweep_2_percent')})
            budget = .4 if joined else .6
            assert control_points <= old_points * budget, 'Control point count exceeds the reduced-geometry budget'
            if joined:
                for actual, expected in zip(sorted(volumes), sorted(old_volumes)):
                    assert abs(actual - expected) <= expected * .005, 'Assembly volume changed by more than 0.5 percent'
            else:
                # A centered, symmetric section's ideal regular sweep integrates
                # to section area * rail length. Local miter transitions depart
                # from that ideal. The actual-border suite already uses this
                # independent ideal metric with a 5% envelope; enforce a tighter
                # 2% per-rail envelope here, alongside independent section tests.
                # Do not silently rebaseline historical corner-shape changes.
                for index, (actual, ideal) in enumerate(zip(volumes, ideal_volumes)):
                    assert actual > 0 and abs(actual - ideal) <= ideal * .02, \
                        'Rail %s volume deviates more than 2%% from its ideal symmetric sweep' % (index + 1)
            assert doc.Objects.Count == ids.Count, 'Build added or deleted input document objects'
            assert original_crcs == [doc.Objects.FindId(key).Geometry.DataCRC(0) for key in ids], \
                'Build modified a source rail'
            batch.Dispose()
            batch = None
    assert fingerprint(fixture) == original_hash, 'The source fixture changed'
    log('PASS')
except:
    log(traceback.format_exc())
    raise
finally:
    if batch is not None:
        batch.Dispose()
    if doc is not None:
        doc.Dispose()
    if source is not None:
        source.Dispose()
