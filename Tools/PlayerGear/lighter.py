"""Blender --background --factory-startup --python Tools/PlayerGear/lighter.py"""
from pathlib import Path
import bpy, bmesh, os, sys, tempfile, zipfile
from mathutils import Matrix
import numpy as np

out = Path(__file__).resolve().parents[2] / 'Assets/Art/Weapons/Lighter'
textures = out / 'Textures'
textures.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
with tempfile.TemporaryDirectory() as tmp:
    with zipfile.ZipFile(Path.home() / 'Descargas/TOLLS/lighter.fbxz.zip') as archive:
        for entry in ['lighter.fbx', 'texture/albedo.jpg', 'texture/roughness.jpg', 'texture/metallic.jpg']:
            archive.extract(entry, tmp)
    bpy.ops.import_scene.fbx(filepath=str(Path(tmp)/'lighter.fbx'))
    lighter, = bpy.context.scene.objects
    lighter.name = 'Lighter'
    mesh = lighter.data
    assert len(mesh.loop_triangles) == 50000 and mesh.uv_layers
    # Open lid extends to the left. Centre the case at the fingers, not the complete bounds.
    mesh.transform(Matrix.Scale(.74, 4) @ Matrix.Translation((-.019, 0, .024)) @ lighter.matrix_world)
    lighter.matrix_world = Matrix.Identity(4)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.000001)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    bpy.context.view_layer.objects.active = lighter
    modifier = lighter.modifiers.new('Mobile', 'DECIMATE')
    modifier.ratio = 2200.5 / len(mesh.loop_triangles)
    modifier.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=modifier.name)
    mesh = lighter.data
    mesh.materials.clear()
    mesh.materials.append(bpy.data.materials.new('Lighter_URPLit'))
    for face in mesh.polygons:
        face.material_index = 0
        face.use_smooth = True
    wick = bpy.data.objects.new('Wick', None)
    bpy.context.collection.objects.link(wick)
    wick.parent = lighter
    wick.location = (.008, 0, .035)
    def image(name):
        im = bpy.data.images.load(str(Path(tmp)/'texture'/(name+'.jpg')))
        assert tuple(im.size) == (1024, 1024)
        return im
    albedo = image('albedo')
    albedo.filepath_raw = str(textures/'Lighter_Albedo.png')
    albedo.file_format = 'PNG'
    albedo.save()
    def linear(name):
        im = image(name)
        im.colorspace_settings.name = 'Non-Color'
        data = np.empty(1024*1024*4, dtype=np.float32)
        im.pixels.foreach_get(data)
        return data.reshape(-1, 4)[:, 0]
    packed = bpy.data.images.new('MetallicSmoothness', width=1024, height=1024, alpha=True)
    packed.colorspace_settings.name = 'Non-Color'
    packed.alpha_mode = 'CHANNEL_PACKED'
    m = linear('metallic')
    packed.pixels.foreach_set(np.stack((m, m, m, 1-linear('roughness')), axis=1).ravel())
    packed.filepath_raw = str(textures/'Lighter_MetallicSmoothness.png')
    packed.file_format = 'PNG'
    packed.save()
    bpy.ops.export_scene.fbx(filepath=str(out.parents[2]/'Resources/Equipment/Lighter.fbx'), object_types={'MESH','EMPTY'},
        apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', mesh_smooth_type='FACE',
        bake_anim=False, path_mode='RELATIVE', embed_textures=False)
    print(len(mesh.loop_triangles), 'triangles', lighter.dimensions, flush=True)
os._exit(0)
