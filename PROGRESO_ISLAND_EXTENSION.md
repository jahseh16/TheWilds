# Progreso de `Island_Extension` (corte: 2026-12-28)

Unity 6000.3.29f1, URP, Android gama baja/media (Redmi 15, Adreno 610) y PC. Escena: `Assets/Scenes/Main.unity`.
Responder en español ("bro").

## 0. Dónde retomar (resumen)

**Tierra húmeda con piedritas (3.5): APLICADA, probada en el editor y guardada en `Main` (2026-12-28). Sin commit ni build.**
Falta que el usuario revise el río (capturas en `ASSETS_DESCARGADOS_REVISION/TIERRA_HUMEDA_ANTES_DESPUES/`) antes de
tocar árboles, pasto o cielo, y medir en Android.

Río, poza, árboles, rocas y cobertura de `Island_Extension` están generados y guardados en `Main`, y el plan de
**corteza, luz y niebla** ya está aplicado en las dos islas (ver 3.3). **Todo sin commit ni build.**
Después se rehizo el **ciclo día/noche** por fases (ver 3.4, manda sobre los valores de `TimeOfDay` de 3.3).
Capturas antes/después en `ASSETS_DESCARGADOS_REVISION/LUZ_NIEBLA_ANTES_DESPUES/` y `CICLO_DIA_NOCHE_ANTES_DESPUES/`. Falta: que el usuario las revise
y medir en Android.

## 1. Borrado y conservado (commit `2fc7206`)

**Borrado**
- `Island2_Pines` (escena), su agua (`Art/Generated/Island2/Water/*`, materiales de mar/lago/torrente), `Assets/Terrain/*`
  e `Island2_Layers`.
- Sistema de armas completo (`Scripts/Runtime/Weapons`, parte de `Combat`, `Data/Weapons`, `FX`). El usuario elegirá
  **un solo arma** más adelante, desde cero.
- Flores planas de Kenney (`flower_purpleA/redA/yellowA.fbx`).

**Conservado**
- `Assets/Art/Water/Lago_1_Lago.asset` (lago de `Island`, movido ahí).
- `Assets/Editor/RiverSplineTool.cs` ("Ríos por Puntos").
- Multijugador sin armas: `Scripts/Runtime/Net/` (`NetworkPlayer`, `NetworkMenu`, `NamePlate`); falta montarlo en `Main`.
- Las 4 matas: `Assets/Prefabs/Island2/Grass/I2_Grass_*` y `Assets/Art/Island2_Grass/`.
- `Assets/Prefabs/Island2/` (rocas `I2_*`, coníferas, cuevas, props, árboles listos).

## 2. Assets CC0 (créditos en `Assets/Art/Imported/CREDITS.md`)

| Qué | Ruta (bajo `Assets/Art/Imported/`) | Origen |
|---|---|---|
| Roca de las dos islas | `CC0/Terrain/rock023_{diff,mask,nor}` | ambientCG Rock023 |
| Derrubio | `CC0/Terrain/rock_ground_{diff,mask,nor}` | Poly Haven Rock Ground (Rob Tuytel) |
| Pasto oliva | `CC0/Terrain/grass004_alpino_diff.jpg` | ambientCG Grass004 |
| Cantos | `Alpine/Pebbles/ganges_river_pebbles_{gris_diff,mask,nor}` | Poly Haven (Amal Kumar) |
| 7 rocas grises (LOD0 384-512 / LOD1 128 tris) | `Alpine/Rocks/` | Poly Haven Rock Moss Set 02 |
| 4 flores en tarjeta (genciana, edelweiss, flor_amarilla, helecho) | `Alpine/Flowers/` | fotos CC0 de iNaturalist |
| Capas de terreno alpinas | `Alpine/Layers/`, `Alpine/Pebbles/Floor_Pebbles.terrainlayer` | — |

Las `aerial_rocks_02_*` antiguas siguen en el proyecto; solo las referencia `Assets/NewBrush 2.brush` (no commiteado).

## 3. Cambios aplicados

### 3.1 Ya commiteado y subido (`e97fc38`)
- **Relieve de `Island_Extension`** (valle glaciar): posición (-700,-10,0), 700×230×700, heightmap 1025, alphamap 1024,
  **Pixel Error 14**, máximo 157,5 m. Poza al oeste, río en S hacia el estrecho, conos de derrubio unidos a las paredes,
  sin las 3 rocas sueltas de la pradera. `Island` no se esculpió.
- **Pintado:** capas `Floor_Pebbles`, `Floor_AlpineGrass`, `Floor_AlpineRock`, `Floor_Scree`.
- **Materiales** `TerrainExtension.mat` (nuevo) y `TerrainForest.mat` (`Island`), los dos con `_WILDS_CLIFF`: roca con
  proyección lateral a dos escalas (14 y 53 m) y **nieve por altura y pendiente** (98 → 134 m), en
  `Shaders/Terrain/WildsTerrainLitPasses.hlsl`.
- **Look global:** roca Rock023, pasto oliva, cantos a **1,6 m**, derrubio Rock Ground (3,5 m).

### 3.2 Hecho en este chat, SIN commit y SIN verificar visualmente

**Río y poza** (`RiverSplineTool` apunta a `Island_Extension`; menú *Wilds → Río y poza del valle*)
- Cauce leído de `Art/Generated/Island_Extension_RiverPath.json` (752 m).
- En escena: `Island_Extension_Water/Poza_Valle` (centro (-614,408), radio 12, nivel 27,40) y `Rio_Valle`
  (171 secciones; anchos sacados del terreno; `rowStep` 1,5; `fallSlope` 0,8).
- Triángulos: río 6.180 + cascada 96 (7,7 m de caída) + poza 562.
- Material nuevo `Art/Water/Water_River.mat` (`Wilds/WaterLite`, `_VERTEXWATER`, turquesa, sin texturas). El agua de
  `Island` (`WildsWater` sobre `Sea`) no se tocó; `Main` no tiene `UnderwaterEffect`.
- Mallas en `Art/Generated/IslandExtension/River/`.

**Herramienta de colocación:** `Assets/Editor/IslandExtensionLife.cs`, menú *Wilds → Vida de Island_Extension*.
Idempotente, solo lee el terreno.

**Árboles** (añadidos a `TreeField.asset`; los 3.116 de `Island` intactos y primeros en la lista, comprobado)
- 2.320 en la extensión: 813 pinos, 1.087 abetos, 380 abetos jóvenes, 40 hayas jóvenes.
- Reglas: denso al pie de paredes y laderas, bosquetes en la pradera, orillas despejadas, nada sobre 82 m ni >37°.
- Triángulos por malla: LOD0 1.884-2.602, LOD1 388-1.212, LOD2 89-145. LOD 40 / 80 / 290 m.

**Rocas** (`Rocks_Extension`, CoverField propio, `RocksExtension.asset`)
- 837: 484 orillas y cauce, 48 poza, 260 conos, 45 pradera. 204 con `BoxCollider` (hijo `Colliders`).
- LOD1 desde 28 m, radio 170 m, sin sombra propia.

**Pasto y flores** (`GroundCover_Extension`, `CoverExtension.asset`, tarjetas de 10 tris)
- 43.016: grass_01 27.453, grass_02 4.498, grass_03 5.007, genciana 1.350, edelweiss 631, flor_amarilla 2.171,
  helecho 1.906. Radios 30-46 m.
- Materiales nuevos `Art/Materials/Alpine_grass_0{1,2,3}.mat` (tinte oliva sin probar).
- Las 4 matas **no** se usaron (155-622 tris cada una, sin desvanecido por distancia). Decírselo al usuario.

**Código tocado**
- `TreeField.cs`: oclusión con las alturas de los dos terrenos; límites de dibujo ampliados a x -700.
- `CoverField.cs`: `farMesh`/`farFrom` por tipo, límites ampliados, `CoverField.Island()` (lo usan `PerfProbe`,
  `Phase3A`, `Phase3C` para no coger el campo equivocado).
- `RiverSpline.cs`: campo `rowStep`.
- Recompiló sin errores.

**Aviso:** `Phase3B` reescribe `TreeField.asset` solo con `Island`; si se ejecuta, repetir *Vida de Island_Extension*.

### 3.3 Corteza, luz y niebla (aprobado y aplicado 2026-12-27, SIN commit)
- **Corteza** pino/abeto: tinte (0.80,0.70,0.62) / (0.86,0.83,0.79), `_SunScale` 0.65 y `_Wrap` 0.25 (propiedades
  nuevas de `Wilds/Vegetation`). Haya sin tocar. Mismos valores en `Phase3B.cs` (**no ejecutado**).
- **Luz** (`TimeOfDay`): trayectoria del sol girada 50°, sol de día 1.55/1.60, contraste 1.27, saturación 1.05,
  `dayAmbient` 0.65 con ambientales azulados (aclarados tras probar: los primeros dejaban los troncos negros).
- **Máscara de bosque:** `Editor/ForestMaskBaker.cs` (menú *Wilds → Máscara de bosque*) genera
  `Art/Generated/ForestMask_*.asset`; la lee el shader del terreno. Repetirlo si se recolocan árboles. Es estática.
- **Niebla:** densidad de día 0.0020, horizonte (0.60,0.71,0.82), `dayMist` 0.0015, `altitudeFogFactor` 0.5 y
  aclarado por altura también en árboles y agua. Filas de atardecer sin tocar. `Skyline`: `_HazeTop` 280, `_HazeMin` 0.12.
- Para capturar en el editor hay que poner el depth priming en `Disabled` **solo en memoria** durante Play y
  restaurarlo después; si no, la textura sale de un solo color.

**Observado en las capturas, sin corregir**
- (Corregido en 3.4) Atardecer muy oscuro y paredes en sombra azules.
- La vista aérea lejana sigue con bruma.
- La orilla del río se ve estirada en el talud y la poza/río tienen bordes rectos vistos de cerca.

### 3.4 Ciclo día/noche por fases (Opción A, aprobado y aplicado 2026-12-27, SIN commit)
Solo `Scripts/Runtime/TimeOfDay.cs`; ni `WildsGrade.hlsl` ni otros shaders. Opción B (niebla según la dirección del sol): no hecha.
- Tablas `DuskLook`/`DawnLook`: exposición, contraste, saturación, relleno y bruma por elevación del sol. Sustituyen a
  `dayExposure`, `dayContrast`, `dayAmbient`, `dayMist`, etc. (ya no están en el Inspector; `Main` conserva los valores
  viejos sin uso hasta que se vuelva a guardar).
- Niebla: amanecer 0.0026, día 0.0020, hora dorada 0.0022, atardecer 0.0022, anochecer 0.0028, medianoche 0.0025.
- Luz mínima a 12° (era 6°), también al amanecer; sombras al 60 % con sol bajo, mismo modo `Hard` (borde nítido).
- Día: ambiental casi neutro y horizonte (0.64,0.715,0.785); pared en sombra de RGB (82,109,124) a (97,112,112).
- Luna 0.40. Las filas de sol a -3° llevan más relleno para que el suelo no se vaya a negro entre atardecer y anochecer.

#### Investigación previa del cielo (por qué se eligió la Opción A)
- El cielo propio (`Wilds/GradientSky`) ya tiene sol, luna, estrellas, nubes y franja de crepúsculo: no conviene cambiarlo.
- Descartados (MIT, ninguno CC0): [PhysicallyBasedSkyURP](https://github.com/jiaozi158/UnityPhysicallyBasedSkyURP)
  (render feature y Volumes), [URP-Atmosphere](https://github.com/sinnwrig/URP-Atmosphere) (exige compute shaders),
  [MinimalAtmosphere](https://github.com/Fewes/MinimalAtmosphere) (referencia sin optimizar).
- Opción B pendiente, solo si el usuario la pide: [niebla según la dirección del sol](https://iquilezles.org/articles/fog/);
  obliga a tocar `WildsGrade.hlsl`, el cielo y casi todos los shaders.

### 3.5 Tierra húmeda con piedritas (pedido y aplicado 2026-12-28, SIN commit)

**Pedido:** recuperar la grava fina con tierra húmeda marrón de una captura del usuario; mezclarla con piedritas en cauce,
poza y orillas sin cortes rectos, en vez de las piedras grises grandes y secas; integrarla sutil en el resto
(humedad, derrubio, pie de la roca). Android gama baja. Sin commit ni build. Abrir Unity **una sola vez** para capturas
(orilla de cerca, fondo del río de cerca, poza, vista media), cerrarlo, guardar `Main` y actualizar este archivo.

**Investigado**
- La textura de la captura es `Art/Generated/Floor/Floor_WetGravel.terrainlayer` (Poly Haven *Rocks Ground 02*, ya en el
  proyecto y sin usar; en el commit `85de262` era la orilla mojada). Color medio (77,65,47).
- `Island_Extension` usa 4 capas: 0 `Floor_Pebbles` (104,111,117: gris azulado), 1 `Floor_AlpineGrass`,
  2 `Floor_AlpineRock`, 3 `Floor_Scree`.
- Una 5.ª capa añade otra pasada de terreno y desactiva la mezcla por altura
  ([Unity, TerrainLayer](https://docs.unity.com/en-us/engine/6000.3/manual/creating-environments/script-terrain/terrain-textures/class-terrain-layer)).
- Mezcla por altura activa (`_HeightTransition` 0.35). Altura media del mask: cantos 0.48, tierra 0.33: con pesos
  parecidos los cantos asoman entre la tierra.
- El suelo mojado se ve más oscuro ([Jensen et al. 1999](https://groups.csail.mit.edu/graphics/pubs/wet_materials_egwr99.pdf)).

**Diseño:** `Floor_WetGravel` sustituye a `Floor_Scree` (siguen 4 capas y las mismas lecturas de textura); humedad en el
canal verde de la máscara de bosque (misma lectura; la de la extensión pasa de R8 a RG16, unos 0,3 MB más).

**Hecho**
- `Editor/ValleyWetSoil.cs` (menú *Wilds → Tierra húmeda del valle*): pinta las capas desde las mallas de agua, reduce las
  rocas junto al agua y rehornea la máscara. Compila y se ejecutó.
- Capa 3 de `Island_Extension`: `Floor_Scree` → `Floor_WetGravel` (siguen 4 capas).
- Rocas a menos de 5 m del agua: 168 reducidas, 67 colisiones quitadas (quedan 137).
- `ForestMask_Island_Extension` ahora es RG16 (verde = humedad). La máscara de `Island` no cambió.
- Valores finales: mezcla en orillas ~56 % cantos / 44 % tierra (varía 14-90 % de tierra); bajo el agua menos tierra y
  menos oscurecido para que las piedras se vean; `Floor_WetGravel` mosaico 2.3 m y tinte (0.7, 0.76, 0.84);
  oscurecido por humedad en el shader (0.73, 0.74, 0.76); `Floor_Pebbles` mosaico 1.1 m y tinte (0.8, 0.73, 0.62).
- La primera pasada salió anaranjada y sin piedras bajo el agua; se corrigió con los valores de arriba.

**Comprobado en el editor:** sin errores de C# ni de shader; capturas antes/después (orilla, cauce, poza, vista media y
dos desde arriba); Depth Priming devuelto a `Forced`; sin cambios en árboles, cobertura, cielo, `TimeOfDay`,
`WildsGrade.hlsl` ni la máscara de `Island`.

**Se ve todavía**
- La orilla izquierda de la poza queda a la sombra del farallón y se ve casi negra (ya era oscura antes).
- A media distancia se nota la repetición de los cantos en las barras anchas (también se notaba antes).
- Desde muy arriba el borde del agua se ve en zigzag en un tramo (no se tocó la geometría).

**Para retocar el pintado:** se calcula sobre los pesos originales, así que con la capa ya puesta no repinta. Hay que
devolver `Art/Generated/IslandExtensionTerrain.asset` a la versión anterior al pintado (la de `e97fc38` mientras no se
commitee otra) y volver a ejecutar el menú.

- No volver a ejecutar *Vida de Island_Extension* sin revisar: usa la capa 3 como "derrubio" para las rocas de los conos
  y devolvería las rocas grandes junto al agua.

## 4. Pendientes y problemas conocidos

### 4.1 Verificar lo generado (primero)
- (Capturas ya tomadas; queda el conteo de triángulos en vista y las colisiones.) Capturas en Play que pidió el usuario: entrada a pie mirando al oeste, mitad del valle junto al río, vista aérea,
  más el conteo de triángulos/instancias **en vista** (aún no medido).
- Método: abrir Unity con GUI, entrar en Play, desactivar `CameraRig` y `DynamicResolution`, `TimeOfDay.running=false`,
  asignar `Camera.main.targetTexture` y leer la textura unos segundos después (`unity command script eval`).
- Cámaras (x, altura sobre suelo, z; pitch, yaw, fov 62): entrada (-75,1.7,332; -1,272); mitad (-268,2.2,364; 1,262);
  río (-205,2,392; 10,300); poza/cascada (-528,4,372; -6,300); aérea absoluta (150,300,-80; 27,300; fov 50, sin niebla).
- Revisar: cascada (la herramienta avisa de 29 puntos de orilla >30 cm sobre el suelo; por secciones solo falla la
  última, ya en el mar; se supone que el resto es la cortina), 2 vértices del borde de la poza sobre el suelo
  (bajar radio a ~11,5), color del pasto, rocas flotando o dentro del cauce, árboles en zonas raras, densidad,
  colisiones (cámara y jugador contra las 204 cajas).
- Edelweiss en el fondo del valle no es realista (crece mucho más alto); se puso en suelo pedregoso porque se pidió.

### 4.2 Aspecto (siguiente paso que anunció el usuario; no hacerlo sin que lo pida)
- Niebla, contraste y corteza: hechos (3.3).
- La grava se ve parda con la luz de la mañana (a mediodía es gris).
- Hojarasca, musgo y arena de `Island` siguen planos.
- La nieve casi no se ve desde el suelo en la extensión.

### 4.3 Rendimiento y varios
- **Sin medir en Android.** APK del commit `e97fc38`: build #3 **terminado en verde**,
  <https://github.com/jahseh16/TheWilds/actions/runs/52166201535> (artefacto `TheWilds-Main-3`, caduca ~2027-01-10).
  Ese APK **no** incluye el río ni la vegetación. Medirlo antes sirve de línea base.
- Árboles visibles solo hasta 290 m: desde lejos las laderas del fondo salen peladas.
- `ASSETS_DESCARGADOS_REVISION/` ya está en `.gitignore`.
- Más adelante: multijugador, arma única.

## 5. Estado de Git y de la escena

- Rama `main`. Último commit `e97fc38` (igual que `origin/main`).
- `Main` **guardada** (sin cambios pendientes en el editor, niebla de escena desactivada como estaba). Unity cerrada.
- Modificados sin commit: `Art/Generated/TreeField.asset`, `Editor/Phase3A.cs`, `Editor/Phase3C.cs`,
  `Editor/RiverSplineTool.cs`, `Scenes/Main.unity`, `Scripts/Runtime/{CoverField,PerfProbe,TreeField}.cs`,
  `Scripts/Runtime/Water/RiverSpline.cs`, `Art/Generated/IslandExtensionTerrain.asset`,
  `Shaders/Terrain/WildsTerrainLitPasses.hlsl`, `Floor_Pebbles.terrainlayer`, `Floor_WetGravel.terrainlayer`.
  La lista completa sale con `git status`.
- Nuevos sin seguimiento (con sus `.meta`): `Editor/IslandExtensionLife.cs`, `Art/Generated/CoverExtension.asset`,
  `Art/Generated/RocksExtension.asset`, `Art/Generated/IslandExtension/`, `Art/Materials/Alpine_grass_0{1,2,3}.mat`,
  `Art/Water/Water_River.mat`, `Editor/ValleyWetSoil.cs`.
- Este archivo (`PROGRESO_ISLAND_EXTENSION.md`) también está sin commit; el repo es público.

## 6. Reglas del usuario (siguen vigentes)

- No hacer commit ni build sin que lo pida.
- No tocar la geometría de `Island` (montaña, espiral, cuevas).
- Cerrados: `CameraRig.cs`, `TouchControls.cs`, valores de niebla/grade de `TimeOfDay`, `WildsGrade.hlsl`.
- Mantener Depth Priming y OpenGL ES3; sin Camera Depth Texture; no tocar assets de renderer/pipeline.
- No crear copias ni backups de archivos.
- No commitear: `ASSETS_DESCARGADOS_REVISION/`, `Assets/NewBrush*.brush`, `TerrainData_*` sueltos, `Packages/*`,
  `ProjectSettings/*`, `Assets/TutorialInfo/*`.
- `CLAUDE.md`: investigar en la web y citar fuentes antes de cambios visuales o de rendimiento; cargar las skills.
- RAM justa (8 GB): cerrar Unity al terminar.
