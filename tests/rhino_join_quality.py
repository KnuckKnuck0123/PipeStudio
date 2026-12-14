"""Join acceptance must retain material, including valid-solid negative cases.

Run inside Rhino with PIPESTUDIO_ASSEMBLY. No active document is modified.
"""
import json
import os
import traceback
import Rhino.Geometry as rg
import System
from System import Array, Object
from System.Collections.Generic import List
from System.Reflection import BindingFlags

root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
path = os.path.join(root, 'build/review/join-quality-regression.json')
os.makedirs(os.path.dirname(path), exist_ok=True)
report = {'status': 'RUNNING', 'cases': []}
owned = []


def save():
    with open(path, 'w') as stream:
        json.dump(report, stream, indent=2)


def box(x0, x1, y0, y1, z0, z1):
    body = rg.Box(rg.Plane.WorldXY, rg.Interval(x0, x1), rg.Interval(y0, y1),
                  rg.Interval(z0, z1)).ToBrep()
    assert body.IsValid and body.IsSolid
    owned.append(body)
    return body


def check(name, inputs, outputs, expected):
    original = [body.DataCRC(0) for body in inputs + outputs]
    first, second = List[rg.Brep](), List[rg.Brep]()
    for body in inputs:
        first.Add(body)
    for body in outputs:
        second.Add(body)
    actual = bool(validate.Invoke(None, Array[Object]([first, second, .001])))
    report['cases'].append({'case': name, 'expected': expected, 'accepted': actual})
    save()
    assert original == [body.DataCRC(0) for body in inputs + outputs], name + ': input geometry mutated'
    assert actual == expected, name + ': incorrect join acceptance'


try:
    save()
    assembly = System.Reflection.Assembly.LoadFrom(os.environ.get(
        'PIPESTUDIO_ASSEMBLY', root + '/bin/Release/net7.0/PipeStudio.dll'))
    quality_type = assembly.GetType('PipeStudio.JoinQuality')
    assert quality_type is not None, 'JoinQuality helper missing'
    validate = quality_type.GetMethod('CoversInputs', BindingFlags.Static | BindingFlags.NonPublic)
    assert validate is not None, 'CoversInputs method missing'
    first = box(0, 20, 0, 2, 0, 2)
    detached = box(40, 50, 0, 2, 0, 2)
    # A topologically valid closed result can still omit an entire beam.
    check('valid solid missing a disconnected beam', [first, detached], [first], False)
    check('genuine disconnected components retained', [first, detached], [first, detached], True)
    branch = box(9, 11, -8, 10, 0, 2)
    union = rg.Brep.CreateBooleanUnion([first, branch], .001)
    assert union is not None and len(union) == 1 and union[0].IsValid and union[0].IsSolid
    owned.extend(union)
    check('joined crossing beams retained', [first, branch], list(union), True)
    check('valid solid missing a branch', [first, branch], [first], False)
    outside = box(0, 10, 0, 10, 0, 10)
    cutter = box(3, 7, 3, 7, -1, 11)
    hollow = rg.Brep.CreateBooleanDifference(outside, cutter, .001)
    assert hollow is not None and len(hollow) == 1 and hollow[0].IsValid and hollow[0].IsSolid
    owned.extend(hollow)
    assert not hollow[0].IsPointInside(rg.Point3d(5, 5, 5), .001, True)
    check('hollow member retains its material without requiring an occupied center', list(hollow), list(hollow), True)
    check('filled hollow opening rejected by volume envelope', list(hollow), [outside], False)
    check('empty result rejected', [first], [], False)
    report['status'] = 'PASS'
    save()
    print('PASS: %s join quality acceptance cases' % len(report['cases']))
except:
    report['status'] = 'FAIL'
    report['traceback'] = traceback.format_exc()
    save()
    raise
finally:
    for body in owned:
        body.Dispose()
