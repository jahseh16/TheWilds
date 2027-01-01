"""Offline preparation. Run each model in a separate Blender background process.
Original downloads are read-only. Output lives outside Assets until scene integration.
"""
import bpy, bmesh, json, sys, math, hashlib, zipfile
from pathlib import Path
from mathutils import Vector, Matrix
import numpy as np

ROOT = Path('/home/zerotwo/Descargas/TOLLS/NUVAS-COSAS')
HERE = Path(__file__).resolve().parent
OUT = HERE / 'ReadyForUnity'
CONFIG = [
 ('StoneAxe','acha-madera-piedra.glb',None,0.80,'Weapons',0.23),
 ('SimpleSpear','lanza-de-palos.glb',None,1.80,'Weapons',0.30),
 ('CraftTorch','pixellabs-torch-3796.glb',3200,0.85,'Weapons',0.25),
 ('GiantTorch','pixellabs-wooden-torch-5446.glb',4200,1.30,'Weapons',0.25),
 ('SkullStake','skull_on_stick.glb',3200,1.50,'Weapons',0.22),
 ('ChiefStaff','skull_staff.fbxz.zip',4200,1.80,'Weapons',0.25),
 ('SkullStaffVariant','skull_staff.fbxz(1).zip',3200,1.60,'Weapons',0.25),
 ('FallowDeer','animated.glb',10000,None,'Wildlife',0),
]

def active(o):
 bpy.ops.object.select_all(action='DESELECT');o.select_set(True);bpy.context.view_layer.objects.active=o

def triangles(o):
 o.data.calc_loop_triangles();return len(o.data.loop_triangles)

def outside_normals(o):
 bm=bmesh.new();bm.from_mesh(o.data);bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(o.data);bm.free();o.data.update()

def image_pixels(image, data=False):
 if data and image.colorspace_settings.name!='Non-Color':image.colorspace_settings.name='Non-Color'
 if max(image.size)>1024:image.scale(1024,1024)
 a=np.empty(image.size[0]*image.size[1]*4,dtype=np.float32);image.pixels.foreach_get(a)
 return a.reshape(image.size[1],image.size[0],4)

def save_image(image,path,data=False):
 if data and image.colorspace_settings.name!='Non-Color':image.colorspace_settings.name='Non-Color'
 if max(image.size)>1024:image.scale(1024,1024)
 image.filepath_raw=str(path);image.file_format='PNG';image.save()
 # External reference in the .blend and FBX, no duplicate embedded payload.
 if image.packed_file:image.unpack(method='REMOVE')
 image.filepath=str(path)
 return image

def texture_sources(source):
 if source.suffix=='.glb':
  import struct
  raw=source.read_bytes();n=struct.unpack_from('<I',raw,12)[0];g=json.loads(raw[20:20+n]);binary=raw[28+n:];mat=g['materials'][0];pbr=mat.get('pbrMetallicRoughness',{})
  slots={'Albedo':pbr.get('baseColorTexture'),'Normal':mat.get('normalTexture'),'MR':pbr.get('metallicRoughnessTexture')}
  found={}
  for key,slot in slots.items():
   if slot is None:continue
   texture=g['textures'][slot['index']];ix=texture.get('source')
   if ix is None:ix=texture['extensions']['EXT_texture_webp']['source']
   image=g['images'][ix];view=g['bufferViews'][image['bufferView']];start=view.get('byteOffset',0)
   scratch=HERE/'Work'/source.stem;scratch.mkdir(parents=True,exist_ok=True)
   p=scratch/(key+'.'+('webp' if image.get('mimeType')=='image/webp' else 'png'));p.write_bytes(binary[start:start+view['byteLength']])
   found[key]=bpy.data.images.load(str(p),check_existing=False)
  return found
 folder=HERE/'Work'/source.stem
 return {key:bpy.data.images.load(str(folder/'texture'/name),check_existing=False) for key,name in [('Albedo','albedo.jpg'),('Metallic','metallic.jpg'),('Roughness','roughness.jpg')]}

def material(source,folder,name):
 textures=folder/'Textures';textures.mkdir(exist_ok=True)
 src=texture_sources(source);maps={}
 maps['Albedo']=save_image(src['Albedo'],textures/(name+'_Albedo.png'))
 if 'Normal' in src:
  # Filter in linear data space, then restore unit-length tangent-space normals.
  n=src['Normal'];a=image_pixels(n,True);vec=a[:,:,:3]*2-1;vec/=np.maximum(np.linalg.norm(vec,axis=2,keepdims=True),1e-6);a[:,:,:3]=(vec+1)*.5;n.pixels.foreach_set(a.flatten());n.update()
  maps['Normal']=save_image(n,textures/(name+'_Normal.png'),True)
 if 'MR' in src or 'Roughness' in src:
  if 'MR' in src:rough=image_pixels(src['MR'],True)[:,:,1]
  else:rough=image_pixels(src['Roughness'],True)[:,:,0]
  rgba=np.zeros((1024,1024,4),np.float32)
  # All eight assets are wood, stone, bone or skin. Suppress the source's metallic defaults.
  rgba[:,:,3]=np.clip(1-rough,.08,.30)
  ms=bpy.data.images.new(name+'_MetallicSmoothness',1024,1024,alpha=True);ms.colorspace_settings.name='Non-Color';ms.alpha_mode='CHANNEL_PACKED';ms.pixels.foreach_set(rgba.flatten());ms.update()
  maps['MetallicSmoothness']=save_image(ms,textures/(name+'_MetallicSmoothness.png'),True)
 m=bpy.data.materials.new(name+'_URPLit');m.use_nodes=True
 nodes=m.node_tree.nodes;links=m.node_tree.links;bs=next(n for n in nodes if n.type=='BSDF_PRINCIPLED');bs.inputs['Metallic'].default_value=0;bs.inputs['Roughness'].default_value=.82;bs.inputs['Specular IOR Level'].default_value=.25
 tex=nodes.new('ShaderNodeTexImage');tex.image=maps['Albedo'];links.new(tex.outputs['Color'],bs.inputs['Base Color'])
 if 'Normal' in maps:
  tex=nodes.new('ShaderNodeTexImage');tex.image=maps['Normal'];normal=nodes.new('ShaderNodeNormalMap');links.new(tex.outputs['Color'],normal.inputs['Color']);links.new(normal.outputs['Normal'],bs.inputs['Normal'])
 # Blender preview uses the original roughness. FBX material is intentionally simple.
 # Unity's packed smoothness is assigned by the companion material recipe.
 manifest={'shader':'Universal Render Pipeline/Lit','surface':'Opaque','renderFace':'Front','metallic':0,'smoothness':1 if 'MetallicSmoothness' in maps else .18,'normalScale':.7,'textures':{k:'Textures/'+Path(v.filepath).name for k,v in maps.items()},'sRGB':{'Albedo':True,'Normal':False,'MetallicSmoothness':False},'android':{'maxTextureSize':1024,'format':'ETC2','mipmaps':True},'maxMaterialTextureSlots':len(maps)}
 (folder/(name+'.material.json')).write_text(json.dumps(manifest,indent=2))
 return m,maps

def rig_deer(o):
 # Source is a running pose. Joint landmarks match this pose, not an invented neutral stance.
 # Blender coordinates are Z-up and the muzzle points towards -Y.
 data=bpy.data.armatures.new('FallowDeer_Rig');rig=bpy.data.objects.new('FallowDeer_Rig',data);bpy.context.collection.objects.link(rig);active(rig);bpy.ops.object.mode_set(mode='EDIT')
 bones=[]
 def bone(name,head,tail,parent=None,deform=True):
  b=data.edit_bones.new(name);b.head=head;b.tail=tail;b.use_deform=deform
  if parent:b.parent=data.edit_bones[parent]
  bones.append((name,np.array(head),np.array(tail),deform));return name
 bone('Root',(0,0,0),(0,0,.16),deform=False)
 bone('Pelvis',(0,.57,.62),(0,.30,.63),'Root')
 bone('Spine',(0,.30,.63),(0,.02,.64),'Pelvis')
 bone('Chest',(0,.02,.64),(0,-.31,.68),'Spine')
 bone('Neck',(0,-.31,.68),(0,-.58,.88),'Chest')
 bone('Head',(0,-.58,.88),(0,-.78,.93),'Neck')
 bone('Muzzle',(0,-.78,.93),(0,-.92,.76),'Head')
 bone('Tail',(0,.67,.74),(0,.88,.72),'Pelvis')
 bone('TailTip',(0,.88,.72),(0,.98,.68),'Tail')
 legs=[('Front.L',.12,[(-.31,.62),(-.38,.36),(-.41,.15),(-.38,.055),(-.34,.055)],'Chest'),('Front.R',-.12,[(-.31,.62),(-.21,.31),(-.13,.20),(.07,.17),(.13,.16)],'Chest'),('Hind.L',.12,[(.56,.62),(.55,.35),(.72,.20),(.59,.025),(.54,.025)],'Pelvis'),('Hind.R',-.12,[(.57,.62),(.82,.39),(.85,.13),(.80,.015),(.75,.015)],'Pelvis')]
 for label,x,points,parent in legs:
  for k in range(4):parent=bone(label+'.'+['Upper','Lower','Pastern','Hoof'][k],(x,*points[k]),(x,*points[k+1]),parent)
 bpy.ops.object.mode_set(mode='OBJECT');active(o);o.vertex_groups.clear()
 defs=[b for b in bones if b[3]];groups={b[0]:o.vertex_groups.new(name=b[0]) for b in defs}
 for v in o.data.vertices:
  p=np.array(v.co);x,y,z=p
  if y<-.57 or z>1.0:candidates=[b for b in defs if b[0] in ('Head','Muzzle','Neck')]
  elif y<-.36 and z>.54:candidates=[b for b in defs if b[0] in ('Neck','Chest','Head')]
  elif y>.76 and z>.57:candidates=[b for b in defs if b[0] in ('Tail','TailTip','Pelvis')]
  elif z<.46 and (y<.22 or y>.42):
   limb=('Front' if y<.22 else 'Hind')+('.L' if x>=0 else '.R')
   candidates=[b for b in defs if b[0].startswith(limb)]
  else:candidates=[b for b in defs if b[0] in ('Pelvis','Spine','Chest','Neck') or (z<.60 and b[0].endswith('Upper'))]
  distances=[]
  for name,a,b,_ in candidates:
   ab=b-a;t=np.clip(np.dot(p-a,ab)/np.dot(ab,ab),0,1);d=np.linalg.norm(p-a-t*ab);distances.append((d,name))
  distances.sort();chosen=distances[:3];weights=np.array([(d+.035)**-4 for d,_ in chosen]);weights/=weights.sum()
  # Antlers travel rigidly with the head, keeping their thin branches intact.
  if z>1.02:chosen=[(0,'Head')];weights=[1]
  for (_,name),w in zip(chosen,weights):groups[name].add([v.index],float(w),'REPLACE')
 mod=o.modifiers.new('Lightweight skin','ARMATURE');mod.object=rig;o.parent=rig
 rig.show_in_front=True
 return rig

def run(index):
 name,file,target,height,kind,grip=CONFIG[index];source=ROOT/file;folder=OUT/kind/name;folder.mkdir(parents=True,exist_ok=True)
 bpy.ops.wm.read_factory_settings(use_empty=True);bpy.context.scene.unit_settings.system='METRIC';bpy.context.scene.unit_settings.scale_length=1
 if source.suffix=='.zip':
  work=HERE/'Work'/source.stem;work.mkdir(parents=True,exist_ok=True)
  with zipfile.ZipFile(source) as z:
   for f in z.infolist():
    if f.is_dir():continue
    dest=work/f.filename;assert dest.resolve().is_relative_to(work.resolve());dest.parent.mkdir(parents=True,exist_ok=True);dest.write_bytes(z.read(f))
  bpy.ops.import_scene.fbx(filepath=str(work/'skull_staff.fbx'))
 else:bpy.ops.import_scene.gltf(filepath=str(source))
 meshes=[o for o in bpy.context.scene.objects if o.type=='MESH' and len(o.data.polygons)>100];assert len(meshes)==1,[o.name for o in meshes];o=meshes[0];o.name=name;o.animation_data_clear()
 # Keep the undeformed source geometry. The synthetic 1025-bone rig is discarded.
 for mod in list(o.modifiers):o.modifiers.remove(mod)
 world=o.matrix_world.copy();o.parent=None;o.matrix_world=world
 for other in list(bpy.data.objects):
  if other!=o:bpy.data.objects.remove(other,do_unlink=True)
 active(o);bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
 original_triangles=triangles(o)
 if name in ('StoneAxe','SimpleSpear','ChiefStaff'):
  coords=np.array([v.co for v in o.data.vertices])
  if name=='SimpleSpear':shaft=coords
  else:shaft=coords[coords[:,2]<np.quantile(coords[:,2],.45)]
  _,_,vectors=np.linalg.svd(shaft-shaft.mean(0),full_matrices=False);axis=vectors[0]
  # The spear's pointed end is the negative original Z end after glTF axis conversion.
  if name=='SimpleSpear':
   if axis[2]>0:axis=-axis
  elif axis[2]<0:axis=-axis
  q=Vector(axis).rotation_difference(Vector((0,0,1)))
  o.data.transform(q.to_matrix().to_4x4())
  if name=='SimpleSpear':o.data.transform(Matrix.Rotation(math.pi,4,'X'))
 coords=np.array([v.co for v in o.data.vertices]);lo=coords.min(0);hi=coords.max(0)
 if name=='FallowDeer':shift=Vector((0,0,float(lo[2])));scale=1
 else:
  scale=height/(hi[2]-lo[2]);bottom=coords[coords[:,2]<lo[2]+.32*(hi[2]-lo[2])];xy=np.median(bottom[:,:2],axis=0);shift=Vector((float(xy[0]),float(xy[1]),float(lo[2]+grip*(hi[2]-lo[2]))))
  if name=='SkullStake':shift=Vector((float((lo[0]+hi[0])*.5),float((lo[1]+hi[1])*.5),float(lo[2])))
 o.data.transform(Matrix.Scale(float(scale),4)@Matrix.Translation(-shift));o.data.update()
 if target:
  # Weld coincident position copies without deleting UV loops, then reduce with UV interpolation.
  bm=bmesh.new();bm.from_mesh(o.data);bmesh.ops.remove_doubles(bm,verts=list(bm.verts),dist=1e-6);bm.to_mesh(o.data);bm.free()
  current=triangles(o);active(o)
  d=o.modifiers.new('Mobile reduction','DECIMATE');d.decimate_type='COLLAPSE';d.ratio=min(1,(target+.5)/current);d.use_collapse_triangulate=True
  bpy.ops.object.modifier_apply(modifier=d.name)
 outside_normals(o)
 for p in o.data.polygons:p.use_smooth=True
 mat,maps=material(source,folder,name);o.data.materials.clear();o.data.materials.append(mat)
 for p in o.data.polygons:p.material_index=0
 rig=rig_deer(o) if name=='FallowDeer' else None
 sockets=[]
 mesh_objects=[o]
 if name=='GiantTorch':
  # The original is a three-variant pack. Keep every triangle and every UV loop.
  xyz=np.array([v.co for v in o.data.vertices]);mn=xyz[:,0].min();mx=xyz[:,0].max();cuts=[mn+(mx-mn)/3,mn+2*(mx-mn)/3]
  root=bpy.data.objects.new('GiantTorch_Variants',None);bpy.context.collection.objects.link(root)
  mesh_objects=[]
  for i in range(3):
   mesh=o.data.copy();bm=bmesh.new();bm.from_mesh(mesh)
   remove=[f for f in bm.faces if int(np.searchsorted(cuts,float(f.calc_center_median().x)))!=i]
   bmesh.ops.delete(bm,geom=remove,context='FACES')
   bmesh.ops.delete(bm,geom=[v for v in bm.verts if not v.link_faces],context='VERTS')
   bm.to_mesh(mesh);bm.free();assert len(mesh.polygons)>100
   obj=bpy.data.objects.new('GiantTorch_'+str(i+1).zfill(2),mesh);bpy.context.collection.objects.link(obj);obj.parent=root
   points=np.array([v.co for v in mesh.vertices]);low=points[points[:,2]<np.quantile(points[:,2],.2)];pivot=np.median(low,axis=0);pivot[2]=0
   mesh.transform(Matrix.Translation(-Vector(pivot)));obj.location=pivot;mesh_objects.append(obj)
  bpy.data.objects.remove(o,do_unlink=True)
 for torch in mesh_objects if name in ('CraftTorch','GiantTorch') else []:
  coords=np.array([v.co for v in torch.data.vertices]);top=coords[coords[:,2]>np.quantile(coords[:,2],.95)];position=top.mean(0);position[2]=coords[:,2].max()+.025
  for label in ['FireSocket','LightSocket']:
   label=label if name=='CraftTorch' else label+'_'+torch.name[-2:]
   empty=bpy.data.objects.new(label,None);bpy.context.collection.objects.link(empty);empty.parent=torch;empty.location=position;empty.empty_display_size=.06;sockets.append(empty)
 for obj in bpy.context.scene.objects:obj.select_set(True)
 blend_dir=HERE/'Sources';blend_dir.mkdir(exist_ok=True)
 for image in bpy.data.images:
  if image.packed_file:image.unpack(method='REMOVE')
 # No original images or source skeletons are retained in the editable .blend.
 for image in list(bpy.data.images):
  if image not in maps.values():bpy.data.images.remove(image)
 for m in list(bpy.data.materials):
  if m!=mat:bpy.data.materials.remove(m)
 bpy.context.preferences.filepaths.save_version=0
 bpy.ops.wm.save_as_mainfile(filepath=str(blend_dir/(name+'.blend')),check_existing=False)
 fbx=folder/(name+'.fbx')
 bpy.ops.export_scene.fbx(filepath=str(fbx),check_existing=False,use_selection=True,object_types={'MESH','ARMATURE','EMPTY'},apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',bake_space_transform=False,use_mesh_modifiers=True,mesh_smooth_type='FACE',use_tspace=False,add_leaf_bones=False,use_armature_deform_only=False,bake_anim=False,path_mode='RELATIVE',embed_textures=False,use_custom_props=False)
 result={'name':name,'source':file,'source_sha256':hashlib.sha256(source.read_bytes()).hexdigest(),'input_triangles':original_triangles,'triangles':sum(triangles(x) for x in mesh_objects),'vertices':sum(len(x.data.vertices) for x in mesh_objects),'meshes':len(mesh_objects),'bones':len(rig.data.bones) if rig else 0,'weighted_bones':sum(b.use_deform for b in rig.data.bones) if rig else 0,'material_count':len(set(m for x in mesh_objects for m in x.data.materials)),'fbx':str(fbx.relative_to(HERE)),'fbx_bytes':fbx.stat().st_size,'texture_bytes':sum(Path(bpy.path.abspath(v.filepath)).stat().st_size for v in maps.values()),'textures':{k:{'resolution':list(v.size),'file':Path(v.filepath).name} for k,v in maps.items()},'sockets':[x.name for x in sockets],'animations':[],'notes':'Rig weighted in source running pose. Original deformation not retained. Ready to animate.' if rig else 'Grip at origin. Nominal length %.2f m.'%height}
 (folder/'metrics.json').write_text(json.dumps(result,indent=2));print('RESULT '+json.dumps(result),flush=True)

if __name__=='__main__':
 import os,traceback
 try:
  run(int(sys.argv[-1]));sys.stdout.flush();sys.stderr.flush();os._exit(0)
 except Exception:
  traceback.print_exc();sys.stdout.flush();sys.stderr.flush();os._exit(1)

