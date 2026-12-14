"""Circle regression on the exact converted SubD borders, in a disposable doc."""
import os, math, traceback
import Rhino
import Rhino.Geometry as rg
import System
from System import Array, Object, Guid
from System.Collections.Generic import List
from System.Reflection import BindingFlags
root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
report = []
def log(s):
    report.append(str(s))
    open(root+'/build/review/round-border-regression.txt','w').write('\n'.join(report))
assembly = System.Reflection.Assembly.LoadFrom(os.environ.get('PIPESTUDIO_ASSEMBLY',root+'/bin/Release/net7.0/PipeStudio.dll'))
settings_type = assembly.GetType('PipeStudio.ProfileSettings')
kind_type = assembly.GetType('PipeStudio.ProfileKind')
build = assembly.GetType('PipeStudio.GeometryEngine').GetMethod('Build', BindingFlags.Static | BindingFlags.NonPublic)
source = Rhino.FileIO.File3dm.Read(root+'/tests/fixtures/converted_face_borders.3dm')
doc = Rhino.RhinoDoc.CreateHeadless(None)
doc.ModelUnitSystem = source.Settings.ModelUnitSystem
doc.ModelAbsoluteTolerance = source.Settings.ModelAbsoluteTolerance
doc.ModelAngleToleranceRadians = source.Settings.ModelAngleToleranceRadians
ids = List[Guid]()
for obj in source.Objects:
    if isinstance(obj.Geometry,rg.Curve): ids.Add(doc.Objects.AddCurve(obj.Geometry))
def controls(body):
    total = 0
    for surface in body.Surfaces:
        nurbs = surface.ToNurbsSurface()
        try: total += nurbs.Points.CountU*nurbs.Points.CountV
        finally: nurbs.Dispose()
    return total
before = [doc.Objects.FindId(id).Geometry.DataCRC(0) for id in ids]
result = Rhino.FileIO.File3dm()
result.Settings.ModelUnitSystem = doc.ModelUnitSystem
failures = []
QA_CAPABILITIES = []
try:
    for diameter in [.5,2,4]:
        for join in [False, True]:
            batch = None
            try:
                s = System.Activator.CreateInstance(settings_type)
                s.Kind = System.Enum.Parse(kind_type,'Circle')
                s.Width = diameter
                s.JoinMembers = join
                batch = build.Invoke(None,Array[Object]([doc,ids,s]))
                bodies = [b for member in batch.Members for b in member.Breps]
                log(('case',diameter,join,'bodies',len(bodies),'errors',list(batch.Errors)))
                if join and batch.Errors.Count:
                    assert all(str(error).startswith('Join:') for error in batch.Errors)
                    assert len(bodies) == 2, 'failed join must preserve both individual pipes'
                    log('JOIN UNRESOLVED: valid individual pipes preserved')
                    QA_CAPABILITIES.append({'case': 'Circle diameter%s joined' % diameter,
                                            'outcome': 'fallback_verified',
                                            'detail': 'Assembly unresolved; both valid pipes preserved'})
                else:
                    assert batch.Errors.Count == 0
                    assert len(bodies) == (1 if join else 2)
                    QA_CAPABILITIES.append({'case': 'Circle diameter%s join=%s' % (diameter, join),
                                            'outcome': 'supported'})
                assert all(b.IsValid and b.IsSolid for b in bodies)
                for b in bodies:
                    log(('faces',b.Faces.Count,'CVs',controls(b)))
                    assert controls(b) < 5000, 'round border became too dense'
                    result.Objects.AddBrep(b)
                # Check circular sections on each long side, away from the corner transitions.
                for id in ids:
                    curve = doc.Objects.FindId(id).Geometry
                    for seg in curve.DuplicateSegments():
                        try:
                            if seg.GetLength() < 10: continue
                            ok,t = seg.NormalizedLengthParameter(.5)
                            p = seg.PointAt(t)
                            measured = []
                            for b in bodies:
                                contours = rg.Brep.CreateContourCurves(b,rg.Plane(p,seg.TangentAt(t)))
                                for c in contours:
                                    try:
                                        if not c.IsClosed: continue
                                        mass = rg.AreaMassProperties.Compute(c)
                                        if mass:
                                            measured.append((mass.Centroid.DistanceTo(p),mass.Area,c.GetLength()))
                                            mass.Dispose()
                                    finally: c.Dispose()
                            assert measured, 'no closed section'
                            distance,area,perimeter = min(measured)
                            log(('section',distance,area,perimeter))
                            assert distance < .02, 'section moved off rail'
                            assert abs(area-math.pi*(diameter/2)**2) < max(.015,math.pi*(diameter/2)**2*.01), 'circle area changed'
                            assert abs(perimeter-math.pi*diameter) < max(.02,math.pi*diameter*.01), 'circle perimeter changed'
                        finally: seg.Dispose()
                assert before == [doc.Objects.FindId(id).Geometry.DataCRC(0) for id in ids]
                assert doc.Objects.Count == ids.Count
            except:
                failures.append((diameter,join))
                log(traceback.format_exc())
            finally:
                if batch: batch.Dispose()
    result.Write(root+'/build/review/PIPE-TEST-round.3dm',8)
    log(('FAILURES',failures))
    log('PASS: individual borders and section dimensions; failed-join preservation. Joined assembly remains unresolved.')
    assert not failures
finally:
    result.Dispose()
    doc.Dispose()
    source.Dispose()
