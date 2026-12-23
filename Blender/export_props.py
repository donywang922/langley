"""Arrange the other props in millimetres, called from export_desk.py."""
from pathlib import Path
from math import radians
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix

HERE = Path(__file__).resolve().parent
SRC = HERE / '房间设备'
SHELL_POS = (155,206,1196.35)
MELON_POS = (161,350,1214.75)
CLICK_POS = (1263,287,829)


def rot(axis, degrees):
    return Matrix.Rotation(radians(degrees), 4, axis)


def room_props(prop):
    # IMG_8379, 8187. The chair back faces the wardrobe.
    prop('办公椅与空调毯','Vinsetto',977,993,0,-13,12600)
    prop('路由器','Tenda',155,917,0,72)
    # IMG_8270, IMG_8649–52. Closed_Folded measures 16.64 mm.
    prop('主机_Dell','Dell',232,1790,0)
    prop('显示器_便携屏','Portable',223,1789,350,90)
    prop('键盘_Dell KB216','CompactKeys',272,1774,366.64,86,11000)
    prop('鼠标_ASUS JM3','TravelMouse',147,1850,366.64,128,4000)
    prop('人台_重建','DressForm',158,2046,0,85,6200)
    for i in range(4):
        prop('纸箱_Bambu耗材_重建','Refill'+str(i),172,2325,i*68.35,90+(-2,3,0,-7)[i],material='P_Refill')
    prop('纸箱_Arturia MiniLab 3 Mint','NotebookBox',523,2190,0,94,9000)
    prop('笔记本','F15',523,2190,81,94,7000)
    prop('缝纫机踏板_Brother Model T','Pedal',751,2480,0,77,6500)
    prop('纸箱_衣柜旁大纸箱','CornerBox',1630,3220,0,-12,18000)
    prop('摄像头_Orbbec Gemini 335','Gemini',560,1887,0,94,14000)
    prop('靠垫_红色条纹','Cushion',1960,332,499.31,88,12000)
    # IMG_8187. Preserve all three independent pickup origins.
    prop('螺丝刀外壳_46合1','DriverCase',361,2209,750,80,7000)
    prop('螺丝刀支架_46合1','DriverTray',361,2209,766.1,80,12000)
    prop('螺丝刀_46合1','DriverHandle',361,2209,777.35,80,6000)
    prop('剥线','Stripper',380,2698,750,6)
    prop('端子','Crimper',210,2581,750,0)
    prop('红外','Infrared',575,405,0,178)

    # IMG_8187 and 8255: two baskets, topped by the shallow bobbin tray.
    prop('缝纫机_Brother HC3010','Brother',158,2326,750,90,11000)
    prop('旋转色卡座','Swatches',158,2768,907.16,205,18000)
    prop('线轴_宜家','ThreadBin',204,2727,750,90,4900)
    prop('线轴_镂空篮子1','BasketLower',357,2446,750,90,9000)
    prop('线轴_镂空篮子2','BasketUpper',357,2446,820,90,9000)
    prop('线轴_梭','Bobbins',355,2446,890,90,5000)
    prop('布袋','Pouch',258,1999,750,85,4900)
    prop('说明书*法文','ManualFR',184,1674,750,90)
    prop('说明书*英文','ManualEN',184,1674,756,89)
    prop('万用表','Meter',247,1710,762,270,6000)
    prop('笔盒','MarkerBox',78,1440,750)
    prop('游标卡尺盒','Case',178,1444,750)
    prop('直角','Square',355,1914,750,90)
    prop('珠针','Pins',345,2303,750,90,3150)
    prop('剪刀','Scissors',348,2046,750,90)
    prop('镊子','Tweezers',78,2590,750,90)
    prop('手机架','Boom',379,1030,622.4,90,6400)

    # IMG_8340/41, 8337. Use the fitted cord and desk coordinates in the G7 model.
    prop('手柄_Game','GameSir',0,0,0,0,9800)
    prop('头显','Quest',1372,486,730,-90,6200)
    prop('游标卡尺_','Caliper',178,1444,776,90)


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
        src, = [o for o in dst.objects if o.type == 'MESH'
                and (name != 'GameSir' or o.name.split('.')[0]=='GameSir')
                and (name != 'Vinsetto' or o.name.startswith('Vinsetto_Office_Chair'))]
        bpy.context.collection.objects.link(src)
        bpy.context.view_layer.update()
        if name == 'Portable':
            src.data.shape_keys.key_blocks['Closed_Folded'].value = 1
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
        if name == 'DriverTray':
            clear_driver_bore(mesh)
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
            # The GLB shares swatches across keys. Isolate only the LED cap
            # on the disposable export mesh, away from printed key legends.
            image = bpy.data.images.get('G7_BaseColor') or image
            uv = mesh.uv_layers.active
            led = src.vertex_groups['Indicator'].index
            ids = {v.index for v in mesh.vertices if any(g.group==led for g in v.groups)}
            caps = [f for f in mesh.polygons if all(v in ids for v in f.vertices)]
            assert caps
            for f in caps:
                for i in f.loop_indices:
                    uv.data[i].uv = (.125,.875)
            mask = np.zeros((1024,1024,4),'f')
            mask[:,:,3] = 1
            mask[884:908,116:140,:3] = 1
            bitmap('GameSirLED',mask)
            cord, = [o for o in dst.objects if o.name.startswith('GameSirCord')]
            cm = cord.data
            cm.transform(cord.matrix_basis)
            tex = next(n.image for n in cm.materials[0].node_tree.nodes if n.type=='TEX_IMAGE' and n.image)
            place('P_GameSirCord',cm,(x,y,z),yaw,4500,tex)
        if name == 'Portable':
            # Keep the display separate for the future Debian interaction.
            panel = mesh.copy()
            bm = bmesh.new()
            bm.from_mesh(panel)
            bmesh.ops.delete(bm, geom=[f for f in bm.faces if not f.material_index], context='FACES')
            for f in bm.faces:
                f.material_index = 0
            bm.to_mesh(panel)
            bm.free()
            panel.transform(transform)
            screen = next(n.image for n in mesh.materials[1].node_tree.nodes if n.type=='TEX_IMAGE' and n.image)
            place('P_PortableScreen',panel,(x,y,z),yaw,limit,screen)
        if len(mesh.materials)>1:
            # Omit the transparent bobbin walls and hidden LCD on the closed laptop.
            bm = bmesh.new()
            bm.from_mesh(mesh)
            bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index], context='FACES')
            bm.to_mesh(mesh)
            bm.free()
        mesh.transform(rot('Y',pitch) @ transform)
        obj = place('P_'+name if name!='GameSir' else name, mesh, (x,y,z),yaw,limit,image,colors,material)

        if name == 'Quest':
            obj.data.transform(rot('Y',3.15))
            obj.data.transform(Matrix.Translation((0,0,-min(v.co.z for v in obj.data.vertices))))
        return obj

    def print_part(name, xyz, yaw, tilt=0, material='P_Ivory'):
        bpy.ops.wm.stl_import(filepath=str(HERE.parent/'.work/prints'/(name+'.stl')))
        obj = bpy.context.object
        mesh = obj.data
        bpy.context.collection.objects.unlink(obj)
        mesh.transform(rot('X',tilt) @ Matrix.Scale(.001,4))
        obj = place('P_'+name,mesh,xyz,yaw,{'Gemini':2300,'Clicker':3600}.get(name,4000),material=material)

    room_props(prop)
    print_part('SpoolMount',(113,2475,1048.92),90)
    print_part('Shell',SHELL_POS,147)
    print_part('Clicker',CLICK_POS,106)
    mesh = melon_mesh(bitmap)
    materials['P_Melon'] = bpy.data.materials.new('P_Melon')
    place('P_Melon',mesh,MELON_POS,163,6700)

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


def desk_props(export_part):
    TOP, SHELF, PAD = .730, .829, .7332
    export_part('显示器_ASUS TUF VG279Q3A','VG279Q3A',(1.131,.184,SHELF),183)
    export_part('显示器_Acer SA240Y','SA240Y',(.548,.181,SHELF),174)
    export_part('主机_ASUS ROG Strix G16CH','Strix',(.155,.284,TOP))
    export_part('键盘_Razer Huntsman V3 Pro','Huntsman',(1.042,.498,TOP))
    export_part('鼠标垫_樱花玻璃','Sakura',(.680,.514,TOP))
    export_part('鼠标_Razer DeathAdder V3','DeathAdder',(.735,.523,PAD),164)
    export_part('数位板_Wacom Intuos S','Intuos',(1.209,.236,TOP))
    export_part('轨迹球_Kensington SlimBlade Pro','SlimBlade',(.988,.234,TOP))
    # The 260 mm glass pad clears the MiniLab. Both pairs of feet sit on the desk.
    export_part('MIDI键盘_Arturia MiniLab 3','MiniLab',(.581,.172,TOP),180,0)
    # 录音录像/耳机位置.jpg — headband rests across the bevel at the front glass corner.
    export_part('耳机_Logitech G432','G432',(.220,.469,1.14668),135,90)


def clear_driver_bore(mesh):
    """Open the hidden support block around the tray's existing 12 mm bore."""
    bm = bmesh.new()
    bm.from_mesh(mesh)
    corners = [v for v in bm.verts if abs(abs(v.co.x)-.01198)<1e-6 and v.co.z<.03]
    assert len(corners)==8
    uv = bm.loops.layers.uv.active
    sides = []
    for height in (.008,.0259):
        ring = sorted([v for v in corners if abs(v.co.z-height)<1e-6],
                      key=lambda v: np.arctan2(v.co.y,v.co.x))
        cap, = [f for f in ring[0].link_faces if set(f.verts)==set(ring)]
        tint = cap.loops[0][uv].uv.copy()
        bm.faces.remove(cap)
        # This clearance lies outside the cylindrical bore liner, inside the tray.
        inner = [bm.verts.new((.00606*np.sign(v.co.x),.00606*np.sign(v.co.y),height)) for v in ring]
        sides.append(inner)
        for i in range(4):
            vs = [ring[i-1],ring[i],inner[i],inner[i-1]]
            face = bm.faces.new(vs if height>.01 else vs[::-1])
            for loop in face.loops:
                loop[uv].uv = tint
    bottom,top = sides
    for i in range(4):
        face = bm.faces.new([bottom[i],bottom[i-1],top[i-1],top[i]])
        for loop in face.loops:
            loop[uv].uv = tint
    assert all(e.is_contiguous for ring in sides for v in ring for e in v.link_edges)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()


def melon_mesh(bitmap):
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
    mesh.transform(rot('X',83) @ Matrix.Translation(Vector((-48,0,0))))
    mesh.transform(Matrix.Scale(.001,4))
    return mesh
