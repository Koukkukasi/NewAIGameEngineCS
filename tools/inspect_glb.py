import struct, json, sys

path = sys.argv[1]
f = open(path, 'rb')
magic, ver, length = struct.unpack('<III', f.read(12))
jlen, jtype = struct.unpack('<II', f.read(8))
gltf = json.loads(f.read(jlen))
accessors = gltf.get('accessors', [])
meshes = gltf.get('meshes', [])
verts = 0
tris = 0
for m in meshes:
    name = m.get('name', 'unnamed')
    for p in m['primitives']:
        v = accessors[p['attributes']['POSITION']]['count']
        t = accessors[p['indices']]['count'] // 3 if 'indices' in p else 0
        print(f"  Mesh '{name}': {v} vertices, {t} triangles")
        verts += v
        tris += t
print(f"TOTAL: {verts} vertices, {tris} triangles (polygons)")
