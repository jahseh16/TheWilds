"""Read-only inventory of old survivor assets and serialized GUID references."""
from pathlib import Path
import re,json
roots=['Assets/Art/Generated/Avatar','Assets/Art/Imported/Avatar','Assets/Art/Imported/Characters/Survivor','Assets/Art/Generated/Characters/SurvivorClips']
paths=[p for root in roots for p in Path(root).rglob('*') if p.is_file() and p.suffix!='.meta']
paths += [Path(p) for p in ['Assets/Prefabs/Survivor.prefab','Assets/Prefabs/SurvivorHuman.prefab','Assets/Art/Generated/Characters/Survivor.controller','Assets/Art/Generated/Characters/SurvivorUpperBody.mask']]
paths += list(Path('Assets/Art/Materials').glob('Survivor*.mat'))
refs={}
for p in Path('Assets').rglob('*'):
 if p.suffix not in ['.unity','.prefab','.asset','.mat','.controller','.mask','.anim']:continue
 try:s=p.read_text()
 except (UnicodeError,IsADirectoryError):continue
 for guid in set(re.findall(r'guid: ([0-9a-f]{32})',s)):refs.setdefault(guid,[]).append(str(p))
if Path('Tools/CharacterMovement/legacy-audit.json').exists():
 raise SystemExit('La auditoría histórica ya existe. Consérvala para revisar los GUID retirados.')
rows=[]
for p in sorted(set(paths)):
 if not p.is_file():continue
 m=re.search(r'^guid: (\w+)',Path(str(p)+'.meta').read_text(),re.M)
 rows.append(dict(path=str(p),guid=m[1],references=sorted(refs.get(m[1],[]))))
report=Path('Tools/CharacterMovement/legacy-audit.json');report.write_text(json.dumps(rows,indent=2)+'\n')
lines=['# Personaje anterior pendiente de aprobación','', 'Revisión estática de los GUID, sin borrar archivos ni modificar Main.unity.','', '## Personaje actualmente usado','', '`Assets/Scenes/Main.unity` contiene `Player/SurvivorHuman`, instancia de `Assets/Prefabs/SurvivorHuman.prefab` con GUID `70dd64553e68fedb3932bf5bba561a45`, PrefabInstance fileID `1825107681`, Animator fileID `1825107683`. El cuerpo es `Superhero_Male_FullBody.fbx`, con el pelo `Hair_SimpleParted.fbx`.','', 'El prefab `Assets/Prefabs/Network/NetworkPlayer.prefab` también contiene el modelo anterior. Se debe conservar su raíz y sus componentes de red, salud, inventario e interacción. Solo se migraría el modelo y las referencias de animación.','', '## Inventario completo','', '| Archivo propuesto para retirar | Referencias serializadas actuales |','|---|---|']
for r in rows:lines.append('| `'+r['path']+'` | '+(', '.join('`'+p+'`' for p in r['references']) or 'Sin referencias por GUID en los assets de texto revisados')+' |')
lines += ['', 'Cada retirada incluye su `.meta` y, cuando quede vacía, la carpeta y su `.meta`.', '', '## Scripts que necesitan migración, no eliminación automática','', '- `Assets/Scripts/Runtime/AvatarAnimator.cs` controla movimiento, combate y sincronización de red. Se conserva y se adapta antes de desconectar el controlador anterior.', '- `Assets/Editor/Phase4Fauna.cs` genera el personaje anterior y fauna. Se conserva la parte de animales.', '- `Assets/Editor/CombatAnimSetup.cs`, `Assets/Editor/AvatarImporter.cs` y `Assets/Editor/WildsBuilder.cs` contienen rutas de generación antiguas. Hay que retirar o actualizar esas rutas para que no reconstruyan assets borrados.', '- `Assets/Editor/NetworkSetup.cs` mantiene la creación del jugador en red y debe apuntar al modelo nuevo.', '', '## Archivos protegidos','', '`Assets/Characters/` completo y los 28 `.anim` de `Assets/Animations/` se conservan. `Main.unity`, `NetworkPlayer.prefab`, scripts compartidos y materiales referenciados siguen intactos hasta aprobar la sustitución. Los shaders y PerfProbe quedan fuera de esta limpieza.', '', '## Orden de sustitución','', 'Primero aprobar esta lista. Después migrar el modelo visual de Player y NetworkPlayer, adaptar AvatarAnimator y las herramientas, guardar las referencias nuevas y comprobar movimiento y red. Solo entonces borrar los assets anteriores y volver a buscar sus GUID para confirmar que no queden referencias rotas.']
Path('Tools/CharacterMovement/LEGACY_CHARACTER_REVIEW.md').write_text('\n'.join(lines)+'\n')
print('Old asset candidates',len(rows))
for r in rows:
 if r['path'].endswith(('.prefab','.fbx','.controller')):print(r['path'],r['references'])
# Resolve the parent transform of the old model in Main.
s=Path('Assets/Scenes/Main.unity').read_text()
blocks={int(m[2]):(int(m[1]),m[3]) for m in re.finditer(r'^--- !u!(\d+) &(-?\d+)[^\n]*\n(.*?)(?=^--- !u!|\Z)',s,re.M|re.S)}
print('Parent transform of SurvivorHuman',blocks[1896924558])
