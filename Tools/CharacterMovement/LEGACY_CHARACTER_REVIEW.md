# Personaje anterior retirado con aprobación

El usuario aprobó esta lista y la migración antes del borrado. La limpieza se completó el 31-12-2026. Se retiraron los 43 assets enumerados y sus metadatos después de sustituir el visual de Player y NetworkPlayer por Survivalist. La tabla conserva las referencias históricas para revisión.

## Personaje identificado antes de migrar

`Assets/Scenes/Main.unity` contiene `Player/SurvivorHuman`, instancia de `Assets/Prefabs/SurvivorHuman.prefab` con GUID `70dd64553e68fedb3932bf5bba561a45`, PrefabInstance fileID `1825107681`, Animator fileID `1825107683`. El cuerpo es `Superhero_Male_FullBody.fbx`, con el pelo `Hair_SimpleParted.fbx`.

El prefab `Assets/Prefabs/Network/NetworkPlayer.prefab` también contiene el modelo anterior. Se debe conservar su raíz y sus componentes de red, salud, inventario e interacción. Solo se migraría el modelo y las referencias de animación.

## Inventario completo

| Archivo propuesto para retirar | Referencias serializadas actuales |
|---|---|
| `Assets/Art/Generated/Avatar/Survivor.mesh.asset` | `Assets/Prefabs/Survivor.prefab` |
| `Assets/Art/Generated/Avatar/chop.anim` | `Assets/Prefabs/Survivor.prefab` |
| `Assets/Art/Generated/Avatar/idle.anim` | `Assets/Prefabs/Survivor.prefab` |
| `Assets/Art/Generated/Avatar/jump.anim` | `Assets/Prefabs/Survivor.prefab` |
| `Assets/Art/Generated/Avatar/run.anim` | `Assets/Prefabs/Survivor.prefab` |
| `Assets/Art/Generated/Avatar/walk.anim` | `Assets/Prefabs/Survivor.prefab` |
| `Assets/Art/Generated/Characters/Survivor.controller` | `Assets/Prefabs/Network/NetworkPlayer.prefab`, `Assets/Prefabs/SurvivorHuman.prefab` |
| `Assets/Art/Generated/Characters/SurvivorClips/Death01.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Farm_Harvest.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Hit_Chest.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Hit_Head.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Idle_Loop.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Jog_Fwd_Loop.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Jump_Land.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Jump_Loop.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Jump_Start.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Pistol_Aim_Down.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Pistol_Aim_Neutral.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Pistol_Aim_Up.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Pistol_Reload.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Pistol_Shoot.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Punch_Jab.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Sprint_Loop.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Swim_Fwd_Loop.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Swim_Idle_Loop.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/TreeChopping_Loop.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Walk_Carry_Loop.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorClips/Walk_Loop.anim` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Generated/Characters/SurvivorUpperBody.mask` | `Assets/Art/Generated/Characters/Survivor.controller` |
| `Assets/Art/Imported/Avatar/survivor.bytes` | Sin referencias por GUID en los assets de texto revisados |
| `Assets/Art/Imported/Characters/Survivor/Hair_SimpleParted.fbx` | `Assets/Prefabs/Network/NetworkPlayer.prefab`, `Assets/Prefabs/SurvivorHuman.prefab` |
| `Assets/Art/Imported/Characters/Survivor/Superhero_Male_FullBody.fbx` | `Assets/Prefabs/Network/NetworkPlayer.prefab`, `Assets/Prefabs/SurvivorHuman.prefab` |
| `Assets/Art/Imported/Characters/Survivor/Textures/T_Eye_Brown.png` | `Assets/Art/Materials/SurvivorEyes.mat` |
| `Assets/Art/Imported/Characters/Survivor/Textures/T_Hair_1_BaseColor.png` | `Assets/Art/Materials/SurvivorHair.mat` |
| `Assets/Art/Imported/Characters/Survivor/Textures/T_Hair_1_Normal.png` | `Assets/Art/Materials/SurvivorHair.mat` |
| `Assets/Art/Imported/Characters/Survivor/Textures/T_Superhero_Male_Dark.png` | `Assets/Art/Materials/SurvivorSkin.mat` |
| `Assets/Art/Imported/Characters/Survivor/Textures/T_Superhero_Male_Normal.png` | `Assets/Art/Materials/SurvivorSkin.mat` |
| `Assets/Art/Materials/Survivor.mat` | `Assets/Prefabs/Survivor.prefab` |
| `Assets/Art/Materials/SurvivorEyes.mat` | Sin referencias por GUID en los assets de texto revisados |
| `Assets/Art/Materials/SurvivorHair.mat` | `Assets/Prefabs/Network/NetworkPlayer.prefab`, `Assets/Prefabs/SurvivorHuman.prefab` |
| `Assets/Art/Materials/SurvivorSkin.mat` | `Assets/Prefabs/Network/NetworkPlayer.prefab`, `Assets/Prefabs/SurvivorHuman.prefab` |
| `Assets/Prefabs/Survivor.prefab` | Sin referencias por GUID en los assets de texto revisados |
| `Assets/Prefabs/SurvivorHuman.prefab` | `Assets/Scenes/Main.unity` |

Cada retirada incluye su `.meta` y, cuando quede vacía, la carpeta y su `.meta`.

## Scripts que necesitan migración, no eliminación automática

- `Assets/Scripts/Runtime/AvatarAnimator.cs` controla movimiento, combate y sincronización de red. Se conserva y se adapta antes de desconectar el controlador anterior.
- `Assets/Editor/Phase4Fauna.cs` genera el personaje anterior y fauna. Se conserva la parte de animales.
- `Assets/Editor/CombatAnimSetup.cs`, `Assets/Editor/AvatarImporter.cs` y `Assets/Editor/WildsBuilder.cs` contienen rutas de generación antiguas. Hay que retirar o actualizar esas rutas para que no reconstruyan assets borrados.
- `Assets/Editor/NetworkSetup.cs` mantiene la creación del jugador en red y debe apuntar al modelo nuevo.

## Archivos protegidos

`Assets/Characters/` completo y los 28 `.anim` de `Assets/Animations/` se conservan. `Main.unity`, `NetworkPlayer.prefab`, scripts compartidos y materiales referenciados siguen intactos hasta aprobar la sustitución. Los shaders y PerfProbe quedan fuera de esta limpieza.

## Orden de sustitución ejecutado

Primero aprobar esta lista. Después migrar el modelo visual de Player y NetworkPlayer, adaptar AvatarAnimator y las herramientas, guardar las referencias nuevas y comprobar movimiento y red. Solo entonces borrar los assets anteriores y volver a buscar sus GUID para confirmar que no queden referencias rotas.

## Resultado verificado

No quedan referencias serializadas a los GUID retirados en los assets de texto de Assets. La raíz Player conserva su posición, componentes y referencias de juego. NetworkPlayer conserva su GUID y sus componentes de red. Los cinco personajes importados y los 28 clips originales se compararon por SHA-256 y permanecen idénticos. La nueva escena de prueba pasó 140 combinaciones clip/personaje, 280 muestreos de pose, movimiento táctil, salto/aterrizaje y selección de personaje/clip. La comprobación multijugador entre dispositivos y la medición en el Redmi quedan pendientes.
