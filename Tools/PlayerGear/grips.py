"""Fit the two wooden grips to a human hand. Inputs are the staged, unmodified FBXs."""
from pathlib import Path
import bpy, bmesh, sys, os
root = Path(__file__).resolve().parents[2]
for name, x, y, scale in [('StoneAxe', -.0205, .0055, .64), ('SimpleSpear', .0135, .030, .56)]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    src = root/'Tools/AssetPreparation/NUVAS_COSAS/ReadyForUnity/Weapons'/name/(name+'.fbx')
    bpy.ops.import_scene.fbx(filepath=str(src))
    obj, = bpy.context.scene.objects
    bpy.context.view_layer.objects.active = obj
    mesh = obj.data
    if mesh.has_custom_normals:
        bpy.ops.mesh.customdata_custom_splitnormals_clear()
    # Offset is the centre of the shaft's cross-section at the hand plane.
    for v in mesh.vertices:
        v.co.x = (v.co.x-x)*scale
        v.co.y = (v.co.y-y)*scale
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.00001)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    print(name, 'open edges', sum(e.is_boundary for e in bm.edges), 'volume', bm.calc_volume(signed=True))
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    print('tris', len(mesh.loop_triangles), 'material', mesh.materials[0].name)
    bpy.ops.export_scene.fbx(filepath=str(root/'Assets/Resources/Equipment'/src.name),
        object_types={'MESH'}, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
        mesh_smooth_type='FACE', bake_anim=False, path_mode='RELATIVE', embed_textures=False)
sys.stdout.flush()
os._exit(0)
