"""Invoke C# UI checks without Python timer callbacks across native modal picks.
Requires an explicitly owned scratch document and the validation harness build.
"""
import os
import Rhino,System
from System import Array,Object
root=os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
doc=Rhino.RhinoDoc.ActiveDoc
scratch=os.environ.get('PIPESTUDIO_UI_SCRATCH')
assert scratch and doc.Path and os.path.realpath(doc.Path)==os.path.realpath(scratch), 'Explicit scratch document required'
assembly=System.Reflection.Assembly.LoadFrom(os.environ['PIPESTUDIO_ASSEMBLY'])
harness=System.Reflection.Assembly.LoadFrom(os.environ.get('PIPESTUDIO_UI_HARNESS',root+'/validation/bin/Release/net7.0/NativeUiChecks.dll'))
entry=harness.GetType('PipeStudio.Validation.NativeUiChecks',True).GetMethod('Run')
entry.Invoke(None,Array[Object]([assembly,doc,root+'/build/review/ui-workflow.txt']))
