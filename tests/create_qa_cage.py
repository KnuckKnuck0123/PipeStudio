"""Create a reproducible synthetic spatial face-border cage inside Rhino.

This is a replacement QA fixture, not a reconstruction of Noah's deleted model.
Only writes a new File3dm; never changes an active Rhino document.
"""
import math
import os
import Rhino
import Rhino.Geometry as rg

root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
destination = os.environ.get('PIPESTUDIO_QA_CAGE', os.path.join(
    root, 'tests', 'fixtures', 'qa_spatial_cage.3dm'))


def surface_point(key):
    x, y, z = key
    denominator = (x ** 4 + y ** 4 + z ** 4) ** .25
    px, py, pz = 60 * x / denominator, 36 * y / denominator, 30 * z / denominator
    pz += 7 * math.sin(px / 30) * math.cos(py / 25)
    return rg.Point3d(px, py, pz)


model = Rhino.FileIO.File3dm()
edges = {}
try:
    model.Settings.ModelUnitSystem = Rhino.UnitSystem.Inches
    model.Settings.ModelAbsoluteTolerance = .01
    model.Settings.ModelAngleToleranceRadians = math.pi / 180
    for axis in range(3):
        remaining = [index for index in range(3) if index != axis]
        for side in [-1, 1]:
            for u in [-1, 0]:
                for v in [-1, 0]:
                    vertices = []
                    for a, b in [(u, v), (u + 1, v), (u + 1, v + 1), (u, v + 1)]:
                        key = [0, 0, 0]
                        key[axis], key[remaining[0]], key[remaining[1]] = side, a, b
                        vertices.append(tuple(key))
                    loop = rg.PolyCurve()
                    try:
                        for index, start in enumerate(vertices):
                            end = vertices[(index + 1) % 4]
                            canonical = tuple(sorted([start, end]))
                            if canonical not in edges:
                                first, last = canonical
                                points = [surface_point(tuple(
                                    first[j] + (last[j] - first[j]) * k / 16.0
                                    for j in range(3))) for k in range(17)]
                                edges[canonical] = rg.Curve.CreateInterpolatedCurve(points, 3)
                            segment = edges[canonical].DuplicateCurve()
                            try:
                                if canonical[0] != start:
                                    segment.Reverse()
                                assert loop.Append(segment), 'Cannot append cage edge'
                            finally:
                                segment.Dispose()
                        assert loop.IsValid and loop.IsClosed
                        attributes = Rhino.DocObjects.ObjectAttributes()
                        attributes.Name = 'QA cage axis%s side%s cell%s_%s' % (axis, side, u, v)
                        model.Objects.AddCurve(loop, attributes)
                    finally:
                        loop.Dispose()
    assert len(edges) == 48 and model.Objects.Count == 24
    assert model.Write(destination, 8)
    print('QA cage: 24 closed borders, 48 unique shared curved edges, 26 junctions: ' + destination)
finally:
    for edge in edges.values():
        edge.Dispose()
    model.Dispose()
