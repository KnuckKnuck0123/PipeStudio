"""Run native release regressions in Rhino; UI test requires an owned scratch path.
PIPESTUDIO_ASSEMBLY must identify a fresh assembly when re-running in one host.
"""
import os,json,time,traceback
root=os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
report=os.path.join(root,'build/review/release-regression.json')
os.makedirs(os.path.dirname(report),exist_ok=True)
results=[]
capabilities=[]
for name in ['rhino_join_quality.py','rhino_flat_caps.py','rhino_orientation.py','rhino_curved_orientation.py','rhino_large_batch.py','rhino_batch_invariance.py','rhino_round_border.py','rhino_assemblies.py',
             'rhino_actual_border.py','rhino_joined_border.py','rhino_density.py','rhino_border_sections.py',
             'rhino_smoke.py','rhino_ui_workflow.py']:
    if name=='rhino_ui_workflow.py' and not os.environ.get('PIPESTUDIO_UI_SCRATCH'):
        results.append({'suite':name,'status':'SKIPPED','reason':'No explicit owned scratch document'})
        capabilities.append({'suite':name,'outcome':'untested','detail':'No explicit owned scratch document'})
    else:
        started=time.time()
        try:
            path=os.path.join(root,'tests',name)
            scope={'__file__':path}
            exec(compile(open(path).read(),path,'exec'),scope)
            coverage=scope.get('QA_CAPABILITIES', [{'case':name,'outcome':'supported'}])
            coverage+=scope.get('QA_KNOWN_LIMITS', [])
            results.append({'suite':name,'status':'PASS','seconds':round(time.time()-started,3),'coverage':coverage})
            capabilities.extend(dict(item,suite=name) for item in coverage)
        except:
            results.append({'suite':name,'status':'FAIL','seconds':round(time.time()-started,3),'traceback':traceback.format_exc()})
    with open(report,'w') as stream:json.dump(results,stream,indent=2)
    with open(os.path.join(root,'build/review/release-capabilities.json'),'w') as stream:
        json.dump({'outcomes':capabilities,
                   'note':'PASS means the suite assertions passed; fallback_verified and known_failure do not claim successful joined geometry.'},stream,indent=2)
assert all(r['status']=='PASS' for r in results), 'Incomplete release checks: '+str([r['suite'] for r in results if r['status']!='PASS'])
