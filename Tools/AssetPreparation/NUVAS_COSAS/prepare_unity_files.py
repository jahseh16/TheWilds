"""Generate staged URP materials and importer metadata without launching Unity."""
from pathlib import Path
import hashlib,json,re
HERE=Path(__file__).resolve().parent
ROOT=HERE.parents[2]

def guid(path):return hashlib.md5(('TheWilds/NUVAS_COSAS/'+path.relative_to(HERE).as_posix()).encode()).hexdigest()
def meta(path,kind):
 path.with_suffix(path.suffix+'.meta').write_text('fileFormatVersion: 2\nguid: '+guid(path)+'\n'+kind)

model_template=(ROOT/'Assets/Art/Imported/CC0/Campfire/campfire_cc0.fbx.meta').read_text()
mat_template=(ROOT/'Assets/Prefabs/Characters/TestFloor.mat').read_text()
tex_template=(ROOT/'Assets/Art/Water/Water_Fields.png.meta').read_text()
for info in sorted((HERE/'ReadyForUnity').rglob('metrics.json')):
 d=json.loads(info.read_text());folder=info.parent;name=d['name'];recipe=json.loads((folder/(name+'.material.json')).read_text())
 mat=folder/(name+'_URPLit.mat');fbx=folder/(name+'.fbx')
 s=mat_template.replace('m_Name: TestFloor','m_Name: '+name+'_URPLit')
 keywords=[]
 if 'Normal' in d['textures']:keywords.append('_NORMALMAP')
 if 'MetallicSmoothness' in d['textures']:keywords.append('_METALLICSPECGLOSSMAP')
 if keywords:s=s.replace('  m_ValidKeywords: []','  m_ValidKeywords:\n'+''.join('  - '+k+'\n' for k in keywords).rstrip())
 for slot,key in [('_BaseMap','Albedo'),('_MainTex','Albedo'),('_BumpMap','Normal'),('_MetallicGlossMap','MetallicSmoothness')]:
  if key not in d['textures']:continue
  path=folder/'Textures'/d['textures'][key]['file']
  s=s.replace(f'- {slot}:\n        m_Texture: {{fileID: 0}}',f'- {slot}:\n        m_Texture: {{fileID: 2800000, guid: {guid(path)}, type: 3}}')
 s=re.sub(r'(_BumpScale: )[^\n]+',r'\g<1>0.7',s)
 s=re.sub(r'(_Smoothness: )[^\n]+',r'\g<1>'+str(recipe['smoothness']),s)
 s=re.sub(r'(_BaseColor: | _Color: )\{[^\n]+',r'\g<1>{r: 1, g: 1, b: 1, a: 1}',s)
 mat.write_text(s)
 meta(mat,'NativeFormatImporter:\n  externalObjects: {}\n  mainObjectFileID: 2100000\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
 s=model_template.replace('materialImportMode: 0','materialImportMode: 1')
 s=re.sub('guid: [a-f0-9]{32}','guid: '+guid(fbx),s,count=1)
 start=s.index('  externalObjects:');end=s.index('  materials:',start)
 s=s[:start]+f'''  externalObjects:
  - first:
      type: UnityEngine:Material
      assembly: UnityEngine.CoreModule
      name: {name}_URPLit
    second: {{fileID: 2100000, guid: {guid(mat)}, type: 2}}
'''+s[end:]
 s=re.sub(r'(  animationType: )\d+',r'\g<1>'+('2' if d['bones'] else '0'),s)
 s=re.sub(r'(  avatarSetup: )\d+',r'\g<1>'+('1' if d['bones'] else '0'),s)
 s=re.sub(r'(  importAnimation: )\d+',r'\g<1>0',s)
 s=re.sub(r'(    importCameras: |    importLights: |    isReadable: )\d+',r'\g<1>0',s)
 s=re.sub(r'(    maxBonesPerVertex: )\d+',r'\g<1>4',s)
 s=re.sub(r'(    meshCompression: )\d+',r'\g<1>0',s)
 fbx.with_suffix('.fbx.meta').write_text(s)
 for key,value in d['textures'].items():
  path=folder/'Textures'/value['file'];s=tex_template
  s=re.sub(r'guid: [a-f0-9]{32}','guid: '+guid(path),s,count=1)
  s=s.replace('maxTextureSize: 512','maxTextureSize: 1024').replace('maxTextureSize: 2048','maxTextureSize: 1024')
  s=s.replace('sRGBTexture: 0','sRGBTexture: '+('1' if key=='Albedo' else '0'))
  s=s.replace('textureType: 0','textureType: '+('1' if key=='Normal' else '0'))
  s=s.replace('textureFormat: 47','textureFormat: -1').replace('textureFormat: 12','textureFormat: -1')
  s=s.replace('overridden: 1','overridden: 0')
  # Explicit GLES3-compatible ETC2. Alpha is needed for smoothness and normal packing.
  s=s.replace('buildTarget: Android\n    maxTextureSize: 1024','buildTarget: Android\n    maxTextureSize: 1024')
  pos=s.index('    buildTarget: Android');end=s.index('  spriteSheet:',pos)
  s=s[:pos]+s[pos:end].replace('overridden: 0','overridden: 1').replace('textureFormat: -1','textureFormat: '+('45' if key=='Albedo' else '47'))+s[end:]
  path.with_suffix('.png.meta').write_text(s)
 print(name,'material + FBX remap +',len(d['textures']),'texture import settings')
