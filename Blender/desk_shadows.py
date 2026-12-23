"""Contact and soft key-light visibility for the moving desk objects.
The shadow catcher follows each pivot. No moving silhouette goes in a room lightmap.
"""
from math import sqrt, sin, cos, pi
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import bpy
import numpy as np

# Blender X/Y, increasing from lower left of the tile. Metres.
FOOTPRINTS = [
    ('Huntsman', .53, .33),
    ('DeathAdder', .18, .21),
    ('G432', .32, .34),
    ('Intuos', .27, .24),
    ('SlimBlade', .23, .25),
    ('MiniLab', .45, .33),
    ('P_Stylus', .18, .055),
]


def bake_shadows(bitmap):
    bpy.context.view_layer.update()
    # Equal-area spiral on the disc gives cosine-weighted hemisphere samples.
    directions = []
    for j in range(64):
        r = sqrt((j+.5)/64)
        a = j*2.39996323
        directions.append(Vector((r*cos(a),r*sin(a),sqrt(1-r*r))))
    side = 160
    atlas = np.zeros((512,512,4),'f')
    atlas[:,:,3] = 1
    for i,(name,w,h) in enumerate(FOOTPRINTS):
        # Retain the existing atlas indices, leaving the former desk shadow empty.
        if name == 'G432':
            continue
        o = bpy.data.objects[name]
        pivot = o.matrix_world.translation
        vertices = []
        faces = []
        for part in [o]+[c for c in o.children if c.name != 'P_Stylus']:
            start = len(vertices)
            vertices.extend([part.matrix_world @ v.co - pivot for v in part.data.vertices])
            faces.extend([[k+start for k in f.vertices] for f in part.data.polygons])
        floor = min(v.z for v in vertices)-.00015
        tree = BVHTree.FromPolygons(vertices,faces)
        key = (Vector((1.54,1.79,2.38))-pivot).normalized()
        emitter = [(key+.056*Vector((sin(k*2*pi/12),cos(k*2*pi/12),0))).normalized() for k in range(12)]
        tile = np.zeros((side,side,2),'f')
        for y in range(side):
            for x in range(side):
                p = Vector((((x+.5)/side-.5)*w,((y+.5)/side-.5)*h,floor))
                strength = 0
                for d in directions:
                    distance = tree.ray_cast(p,d,.095)[3]
                    if distance is not None:
                        strength += (1-distance/.095)**2
                tile[y,x,0] = strength/len(directions)
                tile[y,x,1] = sum(tree.ray_cast(p,d,.145)[0] is not None for d in emitter)/len(emitter)
        # Filter in linear space. Keep a gutter between objects for mipmaps.
        for _ in range(3):
            tile = (tile*4+np.roll(tile,1,0)+np.roll(tile,-1,0)+np.roll(tile,1,1)+np.roll(tile,-1,1))/8
        edge = np.minimum(np.arange(side),np.arange(side)[::-1])
        fade = np.minimum(1,edge/6)
        u,v = 6+170*(i%3),6+170*(i//3)
        atlas[v:v+side,u:u+side,:2] = tile*fade[:,None,None]*fade[None,:,None]
    bitmap('DeskVisibility',atlas)

