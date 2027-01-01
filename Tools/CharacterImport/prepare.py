"""Prepare an isolated Unity import. Never place the Ch11 sources in the game."""
import argparse, hashlib, json, shutil, zipfile
from pathlib import Path
p=argparse.ArgumentParser()
p.add_argument('--source',type=Path,required=True)
p.add_argument('--staging',type=Path,required=True)
a=p.parse_args()
a.staging.mkdir(parents=True,exist_ok=True)
ch11={
'Administering Cpr':('Player/Social',False),'Being Carried(1)':('Carry/Carried',True),
'Convulsing':('Shared/Reactions',True),'Falling Back Death':('Shared/Death',False),
'Floating':('Player/Swimming',True),'Great Sword Slash':('Player/Combat',False),
'Jump':('Player/Locomotion',False),'Male Crouch Pose':('Player/Locomotion',False),
'Mutant Breathing Idle':('Cannibals/Idle',True),'Mutant Roaring':('Cannibals/Roars',False),
'Running':('Player/Locomotion',True),'Shove Reaction':('Shared/Reactions',False),
'Stable Sword Outward Slash':('Player/Combat',False),'Standard Run':('Player/Locomotion',True),
'Swimming To Edge':('Player/Swimming',False),'Swimming':('Player/Swimming',True),
'Walk To Stop':('Player/Locomotion',False),'Walk With Briefcase':('Player/Locomotion',True),
'Walking':('Player/Locomotion',True),'Zombie Idle':('Cannibals/Idle',True),
'Zombie Scream':('Cannibals/Roars',False)}
jobs=[]
files=sorted(a.source.rglob('Ch11_nonPBR@*.fbx'))
valid=[f for f in files if f.stat().st_size]
assert len(valid)==21
for f in valid:
 name=f.stem.split('@',1)[1];folder,loop=ch11[name]
 clean=name.replace('(1)','').strip().replace(' ','_')
 jobs.append(dict(source=str(f),output=f'Assets/Animations/{folder}/{clean}.anim',loop=loop,model=False))
with zipfile.ZipFile(a.source/'personaje-juego/Basic+Demo+Animations.zip') as z:
 for n in z.namelist():
  if not n.lower().endswith('.fbx'):continue
  file=a.staging/Path(n).name
  file.write_bytes(z.read(n))
  name=Path(n).stem
  folder='Shared/Death' if name=='Death' else 'Player/Social' if name=='Talk' else 'Player/Locomotion'
  jobs.append(dict(source=str(file),output=f'Assets/Animations/{folder}/Demo_{name}.anim',loop=name in ['Idle','Walk','Run','Crouch_Walk','Talk'],model=False))
for filename,folder in [('SK_Military_Survivalist.fbx','Player/Survivalist'),('Ch02_nonPBR.fbx','Humans/Ch02'),('Ch10_nonPBR.fbx','Humans/Ch10'),('Parasite L Starkie.fbx','Cannibals/Parasite'),('Zombiegirl W Kurniawan.fbx','Cannibals/ZombieGirl')]:
 file=next(a.source.rglob(filename))
 jobs.append(dict(source=str(file),output=f'Assets/Characters/{folder}/{filename}',loop=False,model=True))
for job in jobs:
 job['sha256']=hashlib.sha256(Path(job['source']).read_bytes()).hexdigest()
(a.staging/'jobs.json').write_text(json.dumps(dict(jobs=jobs),indent=2))
print(f'Prepared {len(jobs)} jobs, with {sum(not j["model"] for j in jobs)} independent animation clips')
