"""Exact supplied converted-SubD borders; run in Rhino with PIPESTUDIO_ASSEMBLY.
Uses only a temporary headless document and writes review artifacts under build.
"""
import os, traceback, math
import Rhino
import Rhino.Geometry as rg
import System
from System import Array, Object, Guid
from System.Collections.Generic import List
from System.Reflection import BindingFlags
root=os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
doc=None
batch=None
report=[]
os.makedirs(root+'/build/review',exist_ok=True)
def log(s):
 report.append(s)
 open(root+'/build/review/border-regression.txt','w').write('\n'.join(report))
try:
 assembly=System.Reflection.Assembly.LoadFrom(os.environ.get('PIPESTUDIO_ASSEMBLY',root+'/bin/Release/net7.0/PipeStudio.dll'))
 st=assembly.GetType('PipeStudio.ProfileSettings')
 kt=assembly.GetType('PipeStudio.ProfileKind')
 pt=assembly.GetType('PipeStudio.SectionPlacement')
 build=assembly.GetType('PipeStudio.GeometryEngine').GetMethod('Build',BindingFlags.Static|BindingFlags.NonPublic)
 source=Rhino.FileIO.File3dm.Read(os.environ.get('PIPESTUDIO_BORDER_FIXTURE',root+'/tests/fixtures/converted_face_borders.3dm'))
 doc=Rhino.RhinoDoc.CreateHeadless(None)
 doc.ModelAbsoluteTolerance=source.Settings.ModelAbsoluteTolerance
 doc.ModelUnitSystem=source.Settings.ModelUnitSystem
 ids=List[Guid]()
 for obj in source.Objects:
  if isinstance(obj.Geometry,rg.Curve):ids.Add(doc.Objects.AddCurve(obj.Geometry))
 result=Rhino.FileIO.File3dm()
 result.Settings.ModelUnitSystem=doc.ModelUnitSystem
 for kind in ['Square','Rectangle']:
  for placement in ['Center','Inside','Outside']:
   s=System.Activator.CreateInstance(st);s.Kind=System.Enum.Parse(kt,kind);s.Width=2;s.Height=4;s.Placement=System.Enum.Parse(pt,placement)
   batch=build.Invoke(None,Array[Object]([doc,ids,s]))
   log('%s %s members=%s errors=%s'%(kind,placement,batch.Members.Count,list(batch.Errors)))
   assert batch.Members.Count==2 and batch.Errors.Count==0
   solids=[]
   for i,member in enumerate(batch.Members):
    for b in member.Breps:
     assert b.IsValid and b.IsSolid
     meshes=rg.Mesh.CreateFromBrep(b,rg.MeshingParameters.QualityRenderMesh)
     max_distance=0
     for mesh in meshes:
      for v in mesh.Vertices:
       p=rg.Point3d(v);ok,t=doc.Objects.FindId(ids[i]).Geometry.ClosestPoint(p)
       max_distance=max(max_distance,p.DistanceTo(doc.Objects.FindId(ids[i]).Geometry.PointAt(t)))
     volume=rg.VolumeMassProperties.Compute(b).Volume
     log('rail%s volume=%.4f max-rail-distance=%.4f faces=%s'%(i,volume,max_distance,b.Faces.Count))
     assert volume>0 and max_distance<12
     if placement=='Center':
      expected=(4 if kind=='Square' else 8)*doc.Objects.FindId(ids[i]).Geometry.GetLength()
      assert abs(volume-expected)<expected*.05, 'centered frame volume differs by more than 5 percent'
     layer=Rhino.DocObjects.Layer();layer.Name='%s_%s_rail%s'%(kind,placement,i);result.AllLayers.Add(layer);idx=result.AllLayers.FindName(layer.Name,Guid.Empty).Index
     attr=Rhino.DocObjects.ObjectAttributes();attr.LayerIndex=idx;attr.Name=layer.Name
     result.Objects.AddBrep(b,attr)
     for mesh in meshes:
      ma=attr.Duplicate();ma.Name+=' mesh';result.Objects.AddMesh(mesh,ma)
     solids.append(b)
   # Exploratory offset unions are slow and have no success assertion here.
   # Strict assembly joining is covered by rhino_joined_border.py.
   if os.environ.get('PIPESTUDIO_BORDER_UNION_DIAGNOSTICS') == '1':
    union=rg.Brep.CreateBooleanUnion(solids,doc.ModelAbsoluteTolerance)
    log('union=%s'%([(x.IsValid,x.IsSolid) for x in union] if union else None))
    if union:
     for b in union:b.Dispose()
   batch.Dispose()
   batch=None
 os.makedirs(root+'/build/review',exist_ok=True)
 assert result.Write(root+'/build/review/PIPE-TEST-fixed.3dm',8)
 doc.Dispose()
 doc=None
 log('PASS')
except:
 log(traceback.format_exc())
 raise
finally:
 if batch is not None:batch.Dispose()
 if doc is not None:doc.Dispose()
