"""Verify creation does not truncate batches at the former 2,000-rail limit."""
import os
import Rhino
import Rhino.Geometry as rg
import System
from System import Array, Object, Guid
from System.Collections.Generic import List
from System.Reflection import BindingFlags

root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
assembly = System.Reflection.Assembly.LoadFrom(os.environ.get(
    'PIPESTUDIO_ASSEMBLY', os.path.join(root, 'bin/Release/net7.0/PipeStudio.dll')))
settings = System.Activator.CreateInstance(assembly.GetType('PipeStudio.ProfileSettings'))
settings.Kind = System.Enum.Parse(assembly.GetType('PipeStudio.ProfileKind'), 'Rectangle')
settings.Width, settings.Height = 2, 4
settings.JoinMembers = False
build = assembly.GetType('PipeStudio.GeometryEngine').GetMethod(
    'Build', BindingFlags.Static | BindingFlags.NonPublic)
doc = Rhino.RhinoDoc.CreateHeadless(None)
batch = None
try:
    doc.ModelAbsoluteTolerance = .001
    ids = List[Guid]()
    for index in range(2501):
        rail = rg.LineCurve(rg.Point3d(index * 10, 0, 0), rg.Point3d(index * 10, 0, 20))
        try:
            ids.Add(doc.Objects.AddCurve(rail))
        finally:
            rail.Dispose()
    crcs = [doc.Objects.FindId(id).Geometry.DataCRC(0) for id in ids]
    batch = build.Invoke(None, Array[Object]([doc, ids, settings]))
    assert batch.Errors.Count == 0, str(list(batch.Errors))
    assert batch.Members.Count == ids.Count, 'batch truncated'
    for index, member in enumerate(batch.Members):
        assert member.RailId == ids[index], 'incorrect rail association'
        assert member.Breps.Count == 1 and member.Breps[0].IsValid and member.Breps[0].IsSolid
    assert doc.Objects.Count == ids.Count, 'source count changed'
    assert crcs == [doc.Objects.FindId(id).Geometry.DataCRC(0) for id in ids], 'source geometry changed'
    print('Large batch PASS: 2,501 valid solids, all source rails preserved')
finally:
    if batch is not None:
        batch.Dispose()
    doc.Dispose()
