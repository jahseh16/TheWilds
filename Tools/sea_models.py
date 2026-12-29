# Trout and Vinish sea animals -> one light mesh each (FBX), front +Z, up +Y, centred, metres; vertex colours for the sea animals.
import bpy,sys,os,math
import numpy as np
from mathutils import Matrix,Vector
name,src,out,tris,length=sys.argv[sys.argv.index('--')+1:]; tris=int(tris); length=float(length)
trout=name=='Trout'
if trout: pass
else:
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=src)
meshes=[o for o in bpy.data.objects if o.type=='MESH']
dg=bpy.context.evaluated_depsgraph_get()
bpy.ops.object.select_all(action='DESELECT')
for o in meshes:
    o.hide_set(False); o.hide_viewport=False; o.select_set(True)
bpy.context.view_layer.objects.active=meshes[0]
bpy.ops.object.make_single_user(object=True,obdata=True)
mats={o.name:o.matrix_world.copy() for o in meshes}
for o in meshes: o.animation_data_clear(); o.parent=None
for o in meshes:
    o.data.transform(mats[o.name]); o.matrix_world=Matrix()
    if o.data.uv_layers: o.data.uv_layers[0].name='UVMap'
if len(meshes)>1: bpy.ops.object.join()
o=bpy.context.view_layer.objects.active; o.parent=None; o.matrix_world=Matrix(); me=o.data
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.mesh.remove_doubles(threshold=1e-4 if trout else 1e-5)
if trout: bpy.ops.mesh.normals_make_consistent(inside=False)
bpy.ops.object.mode_set(mode='OBJECT')
me.calc_loop_triangles(); before=len(me.loop_triangles)
if before>tris:
    m=o.modifiers.new('d','DECIMATE'); m.ratio=tris/before; m.use_collapse_triangulate=True; bpy.ops.object.modifier_apply(modifier='d')
me=o.data
if trout: rot=Matrix(((0,1,0,0),(1,0,0,0),(0,0,1,0),(0,0,0,1)))  # head -X -> -Y
else: rot=Matrix()                                                # glTF +Z front is Blender -Y
if trout: rot=Matrix.Rotation(math.radians(90),4,'Z')
me.transform(rot); me.update()
co=np.array([v.co[:] for v in me.vertices]); lo,hi=co.min(0),co.max(0); k=length/(hi[1]-lo[1])
me.transform(Matrix.Scale(k,4)@Matrix.Translation(-Vector((lo+hi)/2))); me.update()
if trout:
    # keep only the fish of the drawing: crop box in pixels of the 500x301 picture
    x0,x1,y0,y1=[v for v in (34,460,46,202)]
    for u in me.uv_layers[0].data:
        u.uv.x=(u.uv.x*500-x0)/(x1-x0); u.uv.y=1-((1-u.uv.y)*301-y0)/(y1-y0)
else:
    col=me.color_attributes.new('Col','BYTE_COLOR','CORNER'); uvl=me.uv_layers[0].data if me.uv_layers else None; cache={}
    def lin(c): return np.where(c<=0.04045,c/12.92,((c+0.055)/1.055)**2.4)
    for p in me.polygons:
        m=me.materials[p.material_index] if me.materials else None
        if m not in cache:
            base=np.array([.5,.5,.5]); img=None
            if m and m.use_nodes:
                b=next((n for n in m.node_tree.nodes if n.type=='BSDF_PRINCIPLED'),None)
                if b:
                    s=b.inputs['Base Color']; base=np.array(s.default_value[:3])
                    todo=[s]; 
                    while todo:
                        q=todo.pop()
                        for l in q.links:
                            if l.from_node.type=='TEX_IMAGE' and l.from_node.image: img=l.from_node.image
                            else:
                                for i2 in l.from_node.inputs:
                                    if i2.is_linked: todo.append(i2)
                                    elif i2.type=='RGBA' and min(i2.default_value[:3])<0.999: base=np.array(i2.default_value[:3])
                    if img: 
                        if not s.links or s.links[0].from_node.type=='TEX_IMAGE': base=np.ones(3)
            a=None
            if img: a=np.array(img.pixels[:],dtype=np.float32).reshape(img.size[1],img.size[0],-1)[:,:,:3]
            cache[m]=(base,a)
        base,a=cache[m]
        for li in p.loop_indices:
            c=base
            if a is not None and uvl:
                h,w=a.shape[:2]; x=int((uvl[li].uv.x%1)*w)%w; y=int((uvl[li].uv.y%1)*h)%h; r=max(1,w//128)
                c=lin(a[max(0,y-r):y+r+1,max(0,x-r):x+r+1].mean((0,1)))*base
            l=float(c@np.array([.2126,.7152,.0722])); c=(l+(c-l)*0.55)*0.62      # greyer and darker: wet skin, not plastic
            col.data[li].color=(*np.clip(c,0,1),1)
me.materials.clear()
me.calc_loop_triangles()
for p in me.polygons: p.use_smooth=True
co=np.array([v.co[:] for v in me.vertices])
print('RESULT',name,'tris',before,'->',len(me.loop_triangles),'verts',len(me.vertices),'size x,y,z',np.round(co.max(0)-co.min(0),2))
o.name=me.name=name
bpy.ops.object.select_all(action='DESELECT'); o.select_set(True)
bpy.ops.export_scene.fbx(filepath=os.path.join(out,name+'.fbx'),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',bake_space_transform=True,apply_scale_options='FBX_SCALE_UNITS',mesh_smooth_type='OFF',bake_anim=False,colors_type='LINEAR',add_leaf_bones=False)
# preview
sc=bpy.context.scene; sc.render.engine='BLENDER_WORKBENCH'; sc.display.shading.light='STUDIO'; sc.display.shading.color_type='TEXTURE' if trout else 'VERTEX'
if trout:
    t=bpy.data.images.load(os.path.join(out,'Trout.png')); mt=bpy.data.materials.new('m'); mt.use_nodes=True; n=mt.node_tree.nodes.new('ShaderNodeTexImage'); n.image=t; mt.node_tree.nodes.active=n; me.materials.append(mt)
cam=bpy.data.cameras.new('c'); c=bpy.data.objects.new('c',cam); sc.collection.objects.link(c); sc.camera=c; cam.type='ORTHO'; cam.ortho_scale=length*1.35
d=Vector((1,-.55,.55)).normalized(); c.location=d*length*3; c.rotation_euler=(-d).to_track_quat('-Z','Y').to_euler(); cam.clip_end=1000
sc.render.resolution_x=480; sc.render.resolution_y=300; sc.render.filepath=os.path.join(out,name+'_prev.png'); bpy.ops.render.render(write_still=True)
