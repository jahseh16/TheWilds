"""Collect delivery metrics and check staged Unity references and originals."""
from pathlib import Path
import json,hashlib,re,shutil
from PIL import Image
HERE=Path(__file__).resolve().parent
SRC=Path('/home/zerotwo/Descargas/TOLLS/NUVAS-COSAS')
ready=HERE/'ReadyForUnity'
rows=[]
meta_paths=list(ready.rglob('*.meta'))
guids={}
for p in meta_paths:
 g=re.search(r'^guid: (\w+)',p.read_text(),re.M)[1];assert g not in guids;guids[g]=p
for p in sorted(ready.rglob('metrics.json')):
 d=json.loads(p.read_text());v=json.loads((p.parent/'verification.json').read_text());assert v['result']=='PASS' and v['triangles']==d['triangles'] and v['bones']==d['bones']
 assert hashlib.sha256((SRC/d['source']).read_bytes()).hexdigest()==d['source_sha256']
 assert d['material_count']==1 and v['materials']==1 and len(d['textures'])<=3
 fbx=p.parent/(d['name']+'.fbx');assert fbx.stat().st_size==d['fbx_bytes']
 material=p.parent/(d['name']+'_URPLit.mat');s=material.read_text();assert 'Universal' in s and '_Metallic: 0' in s
 for g in re.findall(r'guid: (\w+)',s):
  if g in ('933532a4fcc9baf4fa0491de14d08ed7','d0353a89b1f911e48b9e16bdc9f2e058'):continue
  assert g in guids,(material,g)
 model_meta=fbx.with_suffix('.fbx.meta').read_text();assert 'materialImportMode: 1' in model_meta and 'name: '+d['name']+'_URPLit' in model_meta
 for key,t in d['textures'].items():
  path=p.parent/'Textures'/t['file'];im=Image.open(path);assert im.size==(1024,1024)
  meta=path.with_suffix('.png.meta').read_text();assert ('sRGBTexture: '+('1' if key=='Albedo' else '0')) in meta
  assert ('textureType: '+('1' if key=='Normal' else '0')) in meta
  assert 'buildTarget: Android' in meta and 'maxTextureSize: 1024' in meta
  t['bytes']=path.stat().st_size
  if key=='MetallicSmoothness':
   assert im.mode=='RGBA';assert all(c.getextrema()==(0,0) for c in im.split()[:3]);lo,hi=im.getchannel('A').getextrema();assert 18<=lo<=hi<=78
 d['package_bytes']=d['fbx_bytes']+d['texture_bytes'];d['verification']=v;rows.append(d)
assert len(rows)==8
(HERE/'Delivery.json').write_text(json.dumps({'blender':'5.3.1 background, 2 threads','unity_opened':False,'assets_imported':False,'models':rows},indent=2))
md='''# NUVAS-COSAS preparadas para Unity

Los ocho originales permanecen en /home/zerotwo/Descargas/TOLLS/NUVAS-COSAS.
Se procesaron con Blender 5.3.1 en background, con dos hilos y prioridad reducida.
No se abrió Unity ni se modificó Main.unity.

## Entrega

ReadyForUnity/Weapons contiene las siete entregas de armas y objetos.
ReadyForUnity/Wildlife/FallowDeer contiene el ciervo.
Cada carpeta contiene FBX, texturas PNG externas, un material URP Lit .mat y sus .meta.
Los .meta remapean el único material del FBX al .mat y configuran las imágenes a 1024 con mipmaps y compresión Android ETC2 explícita.
Al importar posteriormente, copiar cada carpeta completa con sus .meta. Los FBX no incrustan imágenes.
Solo el albedo usa sRGB. Normal y metallic/smoothness usan datos lineales.
Metallic es cero para madera, piedra, hueso y piel. La rugosidad original se convierte a smoothness en el canal A y se limita al intervalo 0,08–0,30.
Los modelos sin mapa de rugosidad usan smoothness 0,18.

| Modelo | Triángulos | Huesos | Texturas 1K | FBX KiB | FBX + PNG MiB |
|---|---:|---:|---:|---:|---:|
'''
for d in rows:md+=f"| {d['name']} | {d['triangles']:,} | {d['bones']} | {len(d['textures'])} | {d['fbx_bytes']/1024:.1f} | {d['package_bytes']/1048576:.2f} |\n"
md+='''
## Escala y agarres

Se eligieron longitudes nominales para preparar el montaje. Hacha 0,80 m, lanza 1,80 m, antorcha crafteable 0,85 m, antorchas del gigante 1,30 m, estaca 1,50 m, báculo jefe 1,80 m y variante 1,60 m.
La lanza tiene la punta orientada hacia arriba. Hacha y báculo jefe tienen el eje de agarre enderezado.
Los pivotes de los objetos portátiles se sitúan en el agarre. SkullStake conserva sus rocas y usa pivote a nivel del suelo.
SkullStaffVariant conserva su base decorativa del original. Se puede utilizar como objeto ceremonial colocado, separando la base en una futura variante portátil si se necesita.
La colocación final respecto a mano, cámara y animaciones se ajustará al integrar los prefabs.

## Antorchas

GiantTorch.fbx contiene tres variantes reales del original. Cada una es una malla independiente con pivote propio. Comparten una textura y un material por canal entre las tres y suman 4200 triángulos.
Para equipar una variante, usar GiantTorch_01, GiantTorch_02 o GiantTorch_03 y restablecer su posición local al punto de agarre. Las tres se exportan separadas lateralmente para poder revisarlas.
CraftTorch tiene FireSocket y LightSocket. Las tres variantes de GiantTorch tienen sockets equivalentes con sufijos _01, _02 y _03.
Los sockets están presentes en los FBX. No hay luces, partículas ni llama activa incorporadas.
SharedTorchEffect.recipe.json describe el presupuesto inicial del futuro efecto compartido. Es una receta de configuración, todavía no un prefab de Unity.

## Ciervo

FallowDeer conserva la pose de carrera del modelo original. El rig nuevo tiene 25 huesos en total, 24 deformantes. Hay cadenas para torso, cuello, cabeza, hocico, cola y cuatro segmentos por pata.
Cada vértice tiene como máximo tres influencias normalizadas. Las astas se mantienen rígidas respecto a la cabeza.
La animación deformation de 1,5 s y el rig original de 1025 huesos no se exportan. Queda listo para crear animaciones sobre el rig nuevo, no para reproducir la animación original.
La ponderación anatómica se comprobó con una flexión de cabeza y patas. La calidad de deformación bajo movimientos extremos y un ciclo completo de locomoción requiere revisión artística al animarlo.
Sources/FallowDeer.blend contiene el rig editable con las texturas vinculadas a ReadyForUnity.
El .meta propone rig Generic. Todavía no se ha importado ni comprobado en el Editor de Unity.

## Comprobaciones

Los ocho FBX se reimportaron en Blender. Se comprobaron conteos, UV finitas, un único material, imágenes externas presentes y resolución 1024×1024.
Se verificaron los pesos y una deformación evaluada del ciervo, además de los sockets y jerarquías de antorchas.
Delivery.json y verification.json guardan resultados medidos. Los SHA-256 verifican que los originales no cambiaron.
Review/Models.png es una vista de revisión de geometría con color muestreado, no una captura de URP ni una medición de rendimiento.
Quedan pendientes la primera importación en Unity, revisión con iluminación real y perfilado en Redmi 15.
No se hicieron commit, push ni APK.

## Reproducción

process_blender.py recibe el índice 0–7 después de -- y guarda un modelo por proceso. Ejecutar con el Blender instalado usando --background -noaudio --factory-startup --threads 2 --python-exit-code 1 --python y después -- índice.
prepare_unity_files.py genera materiales y metadatos a partir de las plantillas existentes del proyecto.
verify_blender.py reimporta un FBX, comprueba mallas y pesos y escribe verification.json.
finalize.py revisa la entrega y los originales y genera este informe.

Se usaron las técnicas documentadas en [Blender Decimate](https://docs.blender.org/manual/en/5.0/modeling/modifiers/generate/decimate.html), [Blender FBX export](https://docs.blender.org/api/dev/bpy.ops.export_scene.html) y [URP Lit](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/lit-shader.html).
'''
(HERE/'README.md').write_text(md)
(HERE/'SharedTorchEffect.recipe.json').write_text(json.dumps({'status':'socket preparation only; no active Unity effect','shared':True,'poolInstances':True,'particles':{'maxParticlesPerTorch':12,'simulationSpace':'Local','billboard':True,'softParticles':False,'collision':False,'castShadows':False},'light':{'maxActiveNearby':1,'rangeMetres':4,'shadows':'None','disableWhenFar':True},'requiresDepthTexture':False,'requiresOpaqueTexture':False},indent=2))
print('8 assets PASS. FBX + PNG total',round(sum(d['package_bytes'] for d in rows)/1048576,2),'MiB')
for d in rows:print(d['name'],d['triangles'],d['bones'],round(d['fbx_bytes']/1024,1),round(d['package_bytes']/1048576,2))
