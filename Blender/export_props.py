"""Arrange the other props in millimetres, called from export_desk.py."""
from pathlib import Path
from math import radians, sin, cos, pi
import colorsys
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix

HERE = Path(__file__).resolve().parent
SRC = HERE / '房间设备'


def rot(axis, degrees):
    return Matrix.Rotation(radians(degrees), 4, axis)


def arrange(out, bitmap):
    materials = {}

    def palette(mesh, colors, name):
        # Replace constant corner colours with a mip-safe palette for Standard.
        cells, indices = np.unique(np.round(colors[:, :3], 2), axis=0, return_inverse=True)
        n = int(np.ceil(len(cells)**.5))
        img = np.ones((n*n, 4))
        img[:len(cells), :3] = cells
        uv = mesh.uv_layers.active or mesh.uv_layers.new()
        uv.data.foreach_set('uv', ((np.c_[indices % n, indices // n]+.5)/n).astype('f').ravel())
        bitmap(name, img.reshape(n,n,4).repeat(16,0).repeat(16,1))

    def place(name, mesh, xyz, yaw, limit, image=None, colors=None, material=None):
        key = material or name
        if key not in materials:
            materials[key] = bpy.data.materials.new(key)
            if colors is not None:
                palette(mesh, colors, key)
            elif image:
                if not image.size[0]:
                    raise ValueError(key)
                image.scale(*[max(1,round(v*min(1,1024/max(image.size)))) for v in image.size])
                image.save(filepath=str(out/(key+'.png')))
            else:
                bitmap(key, np.ones((16,16,4)))
        mesh.materials.clear()
        mesh.materials.append(materials[key])
        while len(mesh.uv_layers)>1:
            mesh.uv_layers.remove(mesh.uv_layers[-1])
        if not mesh.uv_layers:
            mesh.uv_layers.new()
        for a in list(mesh.color_attributes):
            mesh.color_attributes.remove(a)
        mesh.transform(rot('Z',yaw))
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        obj.location = Vector(xyz)*.001
        if len(mesh.loop_triangles) > limit:
            mod = obj.modifiers.new('Room LOD', 'DECIMATE')
            mod.ratio = limit/len(mesh.loop_triangles)
            bpy.context.view_layer.objects.active = obj
            bpy.ops.object.modifier_apply(modifier=mod.name, single_user=True)
        return obj

    def prop(prefix, name, x, y, z, yaw=90, limit=4000, pitch=0, material=None):
        directory = HERE if prefix.startswith('人台') else SRC
        path = directory / (prefix + '.blend')
        if not path.exists():
            path, = directory.glob(prefix + '*.blend')
        with bpy.data.libraries.load(str(path)) as (data, dst):
            dst.objects = data.objects
        src, = [o for o in dst.objects if o.type == 'MESH']
        bpy.context.collection.objects.link(src)
        bpy.context.view_layer.update()
        if src.data.shape_keys:
            mixed = [v.co.copy() for v in src.shape_key_add(from_mix=True).data]
            src.shape_key_clear()
            for v, pos in zip(src.data.vertices, mixed):
                v.co = pos
        mesh = src.data
        transform = src.matrix_world.copy()
        bpy.context.collection.objects.unlink(src)
        src.name = 'Source_'+name
        if name == 'Boom':
            for v in mesh.vertices:
                if v.co.z < .127:
                    # Open the clamp from 16.7 to 19 mm for the pine top.
                    v.co.z -= .0023
        if name == 'F15':
            pivot = Vector((0,.1186,.02125))
            group = src.vertex_groups['Display assembly'].index
            for v in mesh.vertices:
                if any(g.group == group for g in v.groups):
                    v.co = pivot + rot('X',105.5) @ (v.co-pivot)
        image = next(n.image for n in mesh.materials[0].node_tree.nodes if n.type=='TEX_IMAGE' and n.image)
        colors = None
        if name == 'Vinsetto':
            colors = np.empty((len(mesh.loops),4),'f')
            mesh.color_attributes['Color'].data.foreach_get('color_srgb',colors.ravel())
        if name == 'GameSir':
            mask = np.zeros((1024,1024,4),'f')
            mask[:,:,3] = 1
            mask[924:,600:700,:3] = 1
            bitmap('GameSirLED',mask)
        if len(mesh.materials)>1:
            # Omit the transparent bobbin walls and hidden LCD on the closed laptop.
            bm = bmesh.new()
            bm.from_mesh(mesh)
            bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index], context='FACES')
            bm.to_mesh(mesh)
            bm.free()
        mesh.transform(rot('Y',pitch) @ transform)
        return place('P_'+name if name!='GameSir' else name, mesh, (x,y,z),yaw,limit,image,colors,material)

    def print_part(name, xyz, yaw, tilt=0, material='P_Ivory'):
        bpy.ops.wm.stl_import(filepath=str(HERE.parent/'.work/prints'/(name+'.stl')))
        obj = bpy.context.object
        mesh = obj.data
        bpy.context.collection.objects.unlink(obj)
        mesh.transform(rot('X',tilt) @ Matrix.Scale(.001,4))
        return place('P_'+name,mesh,xyz,yaw,{'Gemini':2300,'Clicker':3600,'Swatches':3000}.get(name,4000),material=material)

    def shapes(name, xyz, yaw, parts, material=None):
        bm = bmesh.new()
        tints = {}
        for a,b,r,c in parts:
            start,end = Vector(a),Vector(b)
            axis = end-start
            matrix = Matrix.Translation((start+end)*.0005) @ axis.to_track_quat('Z','Y').to_matrix().to_4x4()
            if isinstance(r,tuple):
                result = bmesh.ops.create_cube(bm,size=.001,matrix=matrix @ Matrix.Diagonal((*r,axis.length,1)))
            else:
                result = bmesh.ops.create_cone(bm,segments=16,radius1=r*.001,radius2=r*.001,
                                               depth=axis.length*.001,cap_ends=True,matrix=matrix)
            for v in result['verts']:
                tints[v] = c
        # Build corner colours before conversion resets vertex indices.
        cols = [tints[v] for f in bm.faces for v in f.verts]
        mesh = bpy.data.meshes.new(name)
        bm.to_mesh(mesh)
        bm.free()
        place('P_'+name,mesh,xyz,yaw,5000,colors=np.array(cols),material=material)

    # IMG_8379, 8187. The chair back faces the wardrobe.
    prop('办公椅','Vinsetto',977,993,0,-13,12600)
    prop('路由器','Tenda',155,917,0,72)
    prop('主机_Dell','Dell',232,1790,0)
    # Closed portable monitor and compact keyboard from IMG_8270, approximate.
    charcoal = (.105,.11,.12)
    shapes('Portable',(221,1790,350),90,[
        ((0,0,0),(0,0,8),(202,278),charcoal),
        ((0,0,8),(0,0,11),(204,279),(.16,.16,.17))])
    keys = [((0,0,0),(0,0,10),(302,114),(.15,.15,.16))]
    for row in range(6):
        for col in range(17):
            if row==0 and 5<=col<=9:
                continue
            width = 103 if row==0 and col==4 else 15
            x = (col-8)*17.3 + (43 if width>15 else 0)
            y = (row-2.5)*18
            keys.append(((x,y,10),(x,y,15),(width,15),charcoal))
            keys.append(((x-3,y+3,15),(x-3,y+3,15.2),(3,2),(.55,.55,.55)))
    shapes('CompactKeys',(281,1793,361),83,keys)
    prop('鼠标_Razer*重建','TravelMouse',146,1829,361,68,2000)
    prop('人台_重建','DressForm',158,2046,0,85,6200)
    for i in range(4):
        prop('纸箱_Bambu耗材_重建','Refill'+str(i),172,2325,i*68.35,90+(-2,3,0,-7)[i],material='P_Refill')
    prop('笔记本','F15',516,2190,83,94,7000)
    shapes('NotebookBox',(516,2190,0),94,[
        ((0,0,0),(0,0,74),(399,302),(.76,.75,.71)),
        ((0,0,74),(0,0,83),(403,306),(.9,.89,.87)),
        ((0,-151.2,15),(0,-151.2,61),(198,1),(.87,.85,.81))])
    prop('纸箱_Bambu耗材','Carton',170,2324,273.4,87)
    prop('剥线','Stripper',397,2610,0,9)
    prop('端子','Crimper',293,2640,0,85)
    prop('红外','Infrared',98,2610,0,84)

    # IMG_8187 and 8255: two baskets, topped by the shallow bobbin tray.
    prop('缝纫机','Brother',158,2326,750,90,11000)
    print_part('SpoolMount',(113,2475,1048),90)
    prop('线轴_宜家','ThreadBin',204,2663,750,90,4900)
    prop('线轴_镂空篮子1','BasketLower',357,2446,750,90,9000)
    prop('线轴_镂空篮子2','BasketUpper',357,2446,820,90,9000)
    prop('线轴_梭','Bobbins',355,2446,890,90,5000)
    prop('布袋','Pouch',228,1999,750,85,4900)
    prop('说明书*法文','ManualFR',190,1725,750,90)
    prop('说明书*英文','ManualEN',187,1723,756.1,85)
    prop('万用表','Meter',180,1716,762.2,90,6000)
    prop('笔盒','MarkerBox',78,1440,750)
    prop('游标卡尺盒','Case',199,1444,750)
    prop('直角','Square',338,1575,750,90)
    prop('珠针','Pins',367,1821,750,90,3150)
    prop('剪刀','Scissors',368,2020,750,88)
    prop('镊子','Tweezers',305,1962,750,87)
    prop('手机架','Boom',379,1030,622.4,90,6400)

    # IMG_8340/41, 8337. Use the fitted cord and desk coordinates in the G7 model.
    prop('手柄_Game','GameSir',0,0,0,0,9800)
    # Rest the lower shell and face gasket on the bare desk, facing the seat.
    quest = prop('头显','Quest',1372,486,730,-90,6200)
    quest.data.transform(rot('Y',3.15))
    quest.data.transform(Matrix.Translation((0,0,-min(v.co.z for v in quest.data.vertices))))
    prop('游标卡尺_','Caliper',1115,283,829,180)
    print_part('Shell',(155,206,1198),147)
    print_part('Clicker',(1396,280,829),106)
    print_part('Swatches',(1379,234,754.6),0)
    parts=[]
    for i in range(80):
        a = i*pi/40
        c = colorsys.hsv_to_rgb((i*.138)%1,.28+.21*(i%4),.53+.15*(i%4))
        parts.append(((42*cos(a),42*sin(a),17),(65*cos(a),65*sin(a),17),(2,23),c))
    shapes('Chips',(1379,234,730),0,parts)
    tripod = (355,264,829)
    print_part('Gemini',(355,264,944),180,90,'P_Graphite')
    print_part('LensPlate',(355,264,944),180,90,'P_Glass')
    black,grey = (.08,.08,.09),(.28,.31,.34)
    legs = [((0,0,43),(0,0,103),10,black)]
    for i in range(3):
        a=(i*120+30)*pi/180
        legs.append(((0,0,50),(62*cos(a),62*sin(a),6),7,black))
    for x in [-25,-11,11,25]:
        legs.append(((x,-11,115),(x,-11.6,115),4.7,grey))
        legs.append(((x,-11.6,115),(x,-12,115),3.3,black))
    shapes('Tripod',tripod,180,legs)
    # IMG_8296: project the colour of the real print onto the STL relief.
    bpy.ops.wm.stl_import(filepath=str(HERE.parent/'.work/prints/Melon.stl'))
    model = bpy.context.object
    mesh = model.data
    bpy.context.collection.objects.unlink(model)
    # Recessed backing behind moving face, hidden inside the front outline.
    bm = bmesh.new()
    bm.from_mesh(mesh)
    for v in bm.verts:
        if v.co.z <= -4.99:
            v.co.x = (v.co.x - 48)*.8 + 49
            v.co.y *= .84
    bmesh.ops.create_cube(bm, size=1, matrix=Matrix.Translation((59,47,-3)) @ Matrix.Diagonal((43,39,1,1)))
    bm.to_mesh(mesh)
    bm.free()
    uv = mesh.uv_layers.new()
    H = np.array([[2.682565,-1.470269,315.455],[-.953814,-2.958748,469.808],
                  [.000554,-.001971,1.]])
    for loop in mesh.loops:
        x,y,z = mesh.vertices[loop.vertex_index].co
        u,v,w = H @ (x,y,1)
        uv.data[loop.index].uv = ((u/w-200)/400, (480-v/w)/480) if z > -5 else (.01,.01)
    photo = bpy.data.images.load(str(next((HERE.parent/'参考图片').glob('12*/IMG_8296.jpg'))))
    photo.scale(1600,1200)
    px = np.empty(1600*1200*4,'f')
    photo.pixels.foreach_get(px)
    cropped = px.reshape(1200,1600,4)[240:,400:1200].copy()
    cropped[:40,:40,:3] = .9
    bitmap('P_Melon', cropped)
    materials['P_Melon'] = bpy.data.materials.new('P_Melon')
    mesh.transform(rot('X',83) @ Matrix.Translation(Vector((-48,0,0))))
    mesh.transform(Matrix.Scale(.001,4))
    place('P_Melon',mesh,(161,381,1222),163,6700)

    # The user's local Wine Fox source. Discard prop anchors and lower both arms.
    bpy.ops.object.select_all(action='DESELECT')
    bpy.ops.import_scene.fbx(filepath=str(HERE.parents[1]/'vrc-wine-fox/Assets/酒狐合并.fbx'))
    fox, = [o for o in bpy.context.selected_objects if o.type=='MESH']
    fox.shape_key_clear()
    mesh = fox.data.copy()
    mesh.transform(fox.matrix_world)
    remove = set()
    for v in mesh.vertices:
        if not v.groups:
            continue
        group = max(v.groups,key=lambda g:g.weight).group
        if 35 <= group <= 44:
            remove.add(v.index)
        if 29 <= group <= 34:
            side = 1 if group >= 32 else -1
            pivot = Vector((.27*side,0,1.85))
            v.co = pivot + rot('Y',70*side) @ (v.co-pivot)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.index in remove],context='VERTS')
    bm.to_mesh(mesh)
    bm.free()
    for obj in list(bpy.context.selected_objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    mesh.transform(Matrix.Scale(.032,4))
    place('P_WineFox',mesh,(1296,299,828.8),-14,4200,material='P_Ivory')
