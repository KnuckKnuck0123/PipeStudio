"""Run native release regressions in Rhino; UI test requires an owned scratch path.
PIPESTUDIO_ASSEMBLY must identify a fresh assembly when re-running in one host.
"""
import os,json,time,traceback
root=os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
report=os.path.join(root,'build/review/release-regression.json')
os.makedirs(os.path.dirname(report),exist_ok=True)
results=[]
for name in ['rhino_orientation.py','rhino_curved_orientation.py','rhino_large_batch.py','rhino_round_border.py','rhino_assemblies.py',
             'rhino_actual_border.py','rhino_joined_border.py','rhino_density.py',
             'rhino_smoke.py','rhino_ui_workflow.py']:
    if name=='rhino_ui_workflow.py' and not os.environ.get('PIPESTUDIO_UI_SCRATCH'):
        results.append({'suite':name,'status':'SKIPPED','reason':'No explicit owned scratch document'})
    else:
        started=time.time()
        try:
            path=os.path.join(root,'tests',name)
            exec(compile(open(path).read(),path,'exec'),{'__file__':path})
            results.append({'suite':name,'status':'PASS','seconds':round(time.time()-started,3)})
        except:
            results.append({'suite':name,'status':'FAIL','seconds':round(time.time()-started,3),'traceback':traceback.format_exc()})
    with open(report,'w') as stream:json.dump(results,stream,indent=2)
assert all(r['status']=='PASS' for r in results), 'Incomplete release checks: '+str([r['suite'] for r in results if r['status']!='PASS'])
