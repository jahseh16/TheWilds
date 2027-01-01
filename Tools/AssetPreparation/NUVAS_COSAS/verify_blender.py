"""Re-import the delivered FBX and verify geometry, weights and texture links."""
import bpy,json,sys,os,math,traceback,numpy as np
from pathlib import Path
HERE=Path(__file__).resolve().parent

def verify(path):
 bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath=str(path))
 d=json.loads((path.parent/'metrics.json').read_text());meshes=[o for o in bpy.context.scene.objects if o.type=='MESH'];assert len(meshes)==d.get('meshes',1)
 o=meshes[0];total=0;all_coords=[]
 for obj in meshes:
  obj.data.calc_loop_triangles();total+=len(obj.data.loop_triangles)
  assert len(obj.data.materials)==1
  assert obj.data.materials[0].name==d['name']+'_URPLit',obj.data.materials[0].name
  assert len(obj.data.uv_layers)==1
  uv=np.array([loop.uv[:] for loop in obj.data.uv_layers.active.data]);assert np.isfinite(uv).all()
  coords=np.array([obj.matrix_world@v.co for v in obj.data.vertices]);assert np.isfinite(coords).all();all_coords.append(coords)
 assert total==d['triangles'];coords=np.concatenate(all_coords)
 arms=[o for o in bpy.context.scene.objects if o.type=='ARMATURE'];assert sum(len(a.data.bones) for a in arms)==d['bones']
 socket_positions={}
 for name in d['sockets']:
  socket=bpy.data.objects.get(name);assert socket and socket.parent in meshes;socket_positions[name]=list(socket.matrix_world.translation)
 for tex in d['textures'].values():
  p=path.parent/'Textures'/tex['file'];im=bpy.data.images.load(str(p),check_existing=False);assert list(im.size)==[1024,1024]
 for m in o.data.materials:
  if not m.use_nodes:continue
  for node in m.node_tree.nodes:
   if node.type=='TEX_IMAGE' and node.image:assert Path(bpy.path.abspath(node.image.filepath)).exists(),node.image.filepath
 weight_error=0;max_influences=0;motion=0
 if arms:
  rig=arms[0]
  for v in o.data.vertices:
   weights=[g.weight for g in v.groups if o.vertex_groups[g.group].name in rig.data.bones]
   assert weights;max_influences=max(max_influences,len(weights));weight_error=max(weight_error,abs(sum(weights)-1))
  assert max_influences<=4 and weight_error<1e-5
  # Exercise one front leg and the head, evaluate actual skinned vertices, then restore.
  deps=bpy.context.evaluated_depsgraph_get();base=o.evaluated_get(deps).to_mesh();before=np.array([v.co for v in base.vertices]);o.evaluated_get(deps).to_mesh_clear()
  for name in ['Head','Front.L.Upper','Hind.R.Lower']:
   bone=rig.pose.bones[name];bone.rotation_mode='XYZ';bone.rotation_euler.x=.15
  bpy.context.view_layer.update();obj=o.evaluated_get(deps);test=obj.to_mesh();after=np.array([v.co for v in test.vertices]);obj.to_mesh_clear()
  assert np.isfinite(after).all();motion=float(np.max(np.linalg.norm(after-before,axis=1)));assert .005<motion<.5
  for bone in rig.pose.bones:bone.rotation_euler=(0,0,0)
  bpy.context.view_layer.update()
 # Geometry snapshots for silhouette review with the same camera and shader.
 vertices=[];faces=[];uvs=[];offset=0
 for obj in meshes:
  vertices.extend([obj.matrix_world@v.co for v in obj.data.vertices]);faces.extend([np.array(t.vertices)+offset for t in obj.data.loop_triangles]);uvs.extend([obj.data.uv_layers.active.data[t.loops[0]].uv[:] for t in obj.data.loop_triangles]);offset+=len(obj.data.vertices)
 np.savez(path.parent/'review_geometry.npz',v=np.array(vertices),f=np.array(faces),uv=np.array(uvs))
 r={'fbx':str(path.relative_to(HERE)),'triangles':total,'bones':d['bones'],'meshes':len(meshes),'materials':len(set(m for obj in meshes for m in obj.data.materials)),'textures_1K':True,'bounds_m':[coords.min(0).tolist(),coords.max(0).tolist()],'max_influences':max_influences,'weight_sum_error':weight_error,'skin_test_motion_m':motion,'sockets_world':socket_positions,'result':'PASS'}
 (path.parent/'verification.json').write_text(json.dumps(r,indent=2));print(json.dumps(r),flush=True)

try:
 verify(Path(sys.argv[-1]).resolve());sys.stdout.flush();sys.stderr.flush();os._exit(0)
except Exception:
 traceback.print_exc();sys.stdout.flush();sys.stderr.flush();os._exit(1)
