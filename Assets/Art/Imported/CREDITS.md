# Assets importados de The-Wilds (proyecto anterior del autor)

Con licencia CC0 documentada en el registro del proyecto anterior (CREDITS_CC0.md):
- Terrain/{forest_ground,rock,sand,trail}_{diff,nor}.jpg, Trees/pine_bark_{diff,nor}.jpg: Poly Haven (CC0), reducidos a 512 px.
  Autores: Rob Tuytel, Rico Cilliers, Dimitrios Savva. https://polyhaven.com/license
- Foliage/{fern_02,fern_03,nettle_01,brush_01}: tarjetas renderizadas de modelos de Poly Haven (CC0). Autores: Rob Tuytel, Rico Cilliers.
- Avatar/survivor.bytes: "Man" de Quaternius (Poly Pizza, CC0 1.0), recoloreado y con accesorios y animaciones horneadas
  por la herramienta del proyecto anterior (tools/avatar/build_avatar.py).

ORIGEN SIN REGISTRAR (el proyecto anterior no guarda de dónde salieron; parecen derivados de Poly Haven CC0, sin confirmar).
Importados por decisión expresa del autor; conviene confirmar su licencia antes de publicar el juego:
- Foliage/{grass_01,grass_02,grass_03,dandelion_01,fern_01,shrub_01,weed_01}.{obj,png}

Generado por código en este proyecto (sin assets de terceros): sotobosque y flores procedurales de la primera versión,
terreno de la isla, agua y cielo. (Los pinos y árboles jóvenes procedurales con texturas pintadas por código se retiraron en la
Fase 3B.)

## Fase 3A - suelo realista (descargado el 2026-11-30, todo CC0 1.0)

Carpeta `Assets/Art/Imported/CC0/`. Licencias: Poly Haven https://polyhaven.com/license y ambientCG https://docs.ambientcg.com/license/ (ambos CC0, sin atribución obligatoria; se registra igual).
Derivados hechos por nosotros (sin pintar nada a mano ni generar texturas): los mask maps de Terrain Lit se empaquetaron de los mapas
reales de cada set (R = 0, G = AO, B = desplazamiento normalizado, A = 1 - rugosidad); la hojarasca base se igualó en color (media y
desviación por canal) a la versión ya graduada del juego; el difuso de troncos/tocones lleva multiplicado su propio AO; los atlas de
pasto y hojas combinan el color con su mapa de opacidad.

| Uso | Archivos | Origen | Autor/es |
|---|---|---|---|
| Capa hojarasca oscura | `Terrain/forest_leaves_04_*` | [Poly Haven - Forest Leaves 04](https://polyhaven.com/a/forest_leaves_04) | Rob Tuytel |
| Capa musgo y hierba corta sobre tierra húmeda (reemplazó a la capa de barro "Mud Forest", ya eliminada) | `Terrain/ground037_*` (color regradado a verde bosque más oscuro) | [ambientCG - Ground 037](https://ambientcg.com/a/Ground037) | ambientCG |
| Capa roca con musgo | `Terrain/aerial_rocks_02_*` | [Poly Haven - Aerial Rocks 02](https://polyhaven.com/a/aerial_rocks_02) | Rob Tuytel |
| Capa arena de bosque/orilla | `Terrain/forrest_sand_01_*` | [Poly Haven - Forrest Sand 01](https://polyhaven.com/a/forrest_sand_01) | Rob Tuytel |
| Tronco caído fino | `Debris/dead_tree_trunk*` | [Poly Haven - Dead Tree Trunk](https://polyhaven.com/a/dead_tree_trunk) | Rob Tuytel |
| Tronco caído grueso | `Debris/dead_tree_trunk_02*` | [Poly Haven - Dead Tree Trunk 02](https://polyhaven.com/a/dead_tree_trunk_02) | Jenelle van Heerden (foto), Rico Cilliers (proceso) |
| Tocón 1 | `Debris/tree_stump_01*` | [Poly Haven - Tree Stump 01](https://polyhaven.com/a/tree_stump_01) | Rob Tuytel |
| Tocón 2 | `Debris/tree_stump_02*` | [Poly Haven - Tree Stump 02](https://polyhaven.com/a/tree_stump_02) | Rob Tuytel |
| Hojas de pasto (verde-oliva y seca) | `Foliage/GrassAtlas.png` (mitad superior) | [ambientCG - Foliage 005](https://ambientcg.com/a/Foliage005) | ambientCG |
| Espigas secas | `Foliage/GrassAtlas.png` (mitad inferior) | [ambientCG - Foliage 002](https://ambientcg.com/a/Foliage002) | ambientCG |
| Hojas de roble secas | `Foliage/LeafAtlas.png` (mitad superior) | [ambientCG - Leaf Set 012](https://ambientcg.com/a/LeafSet012) | ambientCG |
| Hojas marrones | `Foliage/LeafAtlas.png` (mitad inferior) | [ambientCG - Leaf Set 011](https://ambientcg.com/a/LeafSet011) | ambientCG |

Los troncos y tocones escaneados (40 000-155 000 triángulos) se reducen dentro de Unity con `MeshLodUtility` a ~1 200-1 800
triángulos conservando sus UV; las plantas procedurales (Hosta, Longleaf, Fireweed, Lavender, WhiteFlower) ya no se usan en el suelo.

## Fase 3B - árboles (descargado el 2026-11-30, todo CC0 1.0)

Las mallas de los árboles las genera `Assets/Editor/TreeGenerator.cs` (esqueleto ramificado: tronco, ramas, raíces, contrafuertes);
todas las texturas que llevan son fotos/escaneos CC0. Derivados hechos por nosotros: el difuso de corteza lleva multiplicado su propio
AO; los atlas de racimos (`Foliage/Tree_*.png`, 2x2 celdas) se armaron recortando hojas y ramitas reales de los sets de abajo y
montándolas sobre ramitas (como los atlas de SpeedTree), con relleno de color en los texeles transparentes para los mipmaps.
Los árboles escaneados de Poly Haven (1,7-7,8 millones de polígonos, hojas como geometría) no se usan como malla: al reducirlos a
3-4 k triángulos se pierden las hojas; de ellos solo se usan sus texturas.

| Uso | Archivos | Origen | Autor/es |
|---|---|---|---|
| Corteza de haya (gris, musgo) | `Trees/beech_bark_*` | [ambientCG - Bark 011](https://ambientcg.com/a/Bark011) | ambientCG |
| Corteza de pino (pardo rojiza) | `Trees/pine_bark2_*` | [ambientCG - Bark 014](https://ambientcg.com/a/Bark014) | ambientCG |
| Corteza de arbustos | `Trees/bush_bark_*` | [ambientCG - Bark 002](https://ambientcg.com/a/Bark002) | ambientCG |
| Corteza de abeto | `Trees/spruce_bark_*` | [Poly Haven - Fir Tree 01](https://polyhaven.com/a/fir_tree_01) (textura de corteza) | Rob Tuytel (foto), Rico Cilliers (modelado) |
| Ramitas de abeto/pino (ramas, penachos, masas) | `Foliage/Tree_ConiferTwigs.png` | [Poly Haven - Fir Tree 01](https://polyhaven.com/a/fir_tree_01) (atlas de ramitas) | Rob Tuytel, Rico Cilliers |
| Hojas de haya | `Foliage/Tree_BeechLeaves.png` | [ambientCG - Leaf Set 014](https://ambientcg.com/a/LeafSet014), [Leaf Set 024](https://ambientcg.com/a/LeafSet024) | ambientCG |
| Hojas de arce, roble y otra frondosa (arbustos y árboles jóvenes) | `Foliage/Tree_BushLeaves.png` | [ambientCG - Leaf Set 010](https://ambientcg.com/a/LeafSet010), [Leaf Set 016](https://ambientcg.com/a/LeafSet016), [Leaf Set 022](https://ambientcg.com/a/LeafSet022) | ambientCG |

## Troncos cortados (descargado el 2026-12-01, CC0 1.0)

| Uso | Archivos | Origen | Autor/es |
|---|---|---|---|
| Tapas de los troncos cortados (madera clara con anillos) | `CC0/Debris/log_end_{diff,nor}.jpg` (Color y NormalGL a 1K, sin modificar) | [ambientCG - Tree End 004](https://ambientcg.com/a/TreeEnd004) (CC0 1.0, https://docs.ambientcg.com/license/) | ambientCG |

Los lados del tronco cortado usan la corteza de pino ya registrada arriba (`Trees/pine_bark2_*`, ambientCG Bark 014). La malla del tronco
(cilindro con dos tapas) la genera `Assets/Editor/Phase3D.cs`; ninguna textura se genera por código.

## Fase 4 - superviviente y fauna (descargado el 2026-12-01; importado el 2026-12-02)

Originales sin modificar en `ASSETS_DESCARGADOS_REVISION/` (fuera de `Assets/`, no se sube al repositorio).
Ninguno exige atribución (CC0 1.0, https://creativecommons.org/publicdomain/zero/1.0/); se registran igual.
Cambios nuestros: pelo teñido por material, texturas a 1024 px, 13 clips extraídos a `.anim` (las librerías completas no se
incluyen), colores de material de los animales (y la textura de piel del conejo) horneados a colores de vértice, mallas
fusionadas (cornamenta del venado), pelaje de tarjetas del conejo descartado, escalas normalizadas.

| Uso | Archivos | Origen | Autor | Licencia |
|---|---|---|---|---|
| Cuerpo del superviviente y pelo | `Characters/Survivor/Superhero_Male_FullBody.fbx`, `Hair_SimpleParted.fbx`, `Textures/*` | [Universal Base Characters [Standard]](https://quaternius.com/packs/universalbasecharacters.html) | Quaternius | CC0 |
| Animaciones del superviviente | `Art/Generated/Characters/SurvivorClips/*.anim` | [Universal Animation Library 1 y 2 [Standard]](https://quaternius.com/packs/universalanimationlibrary.html) | Quaternius | CC0 |
| Ciervo, venado, zorro, lobo | `Animals/{Deer,Stag,Fox,Wolf}.fbx` | Ultimate Animated Animal Pack (espejo del autor en [Poly Pizza](https://poly.pizza/u/Quaternius)) | Quaternius | CC0 |
| Conejo | `Animals/rabbit.fbx`, `Animals/Textures/rabbit-skinn.png` | [OpenGameArt - Rabbit](https://opengameart.org/) (proyecto Kelgar, www.kelgar.org) | Čestmír Dammer (idea de Rick Hoppmann y Keppu) | CC0 |

## Isla 2 - plantilla "Pines" (descargado el 2026-12-02, todo CC0 1.0)

| Uso | Archivos | Fuente | Autor |
|---|---|---|---|
| Pinos, árboles, rocas, piedras y plantas low-poly (26 modelos, colores planos, sin texturas ni transparencias) | `Island2/KenneyNatureKit/*.fbx` (licencia en `Kenney_License.txt`) | [Kenney - Nature Kit 2.1](https://kenney.nl/assets/nature-kit) (copia descargada de [OpenGameArt](https://opengameart.org/content/nature-kit)) | Kenney (www.kenney.nl) |
| Capa "Pasto" del terreno | `CC0/Terrain/grass004_{diff,nor}.jpg` (Color y NormalGL a 1K, sin modificar) | [ambientCG - Grass 004](https://ambientcg.com/a/Grass004) | ambientCG |

Las capas "Tierra", "Arena" y "Roca" reutilizan texturas ya registradas arriba (`Terrain/forest_ground_*`, `CC0/Terrain/forrest_sand_01_*`,
`CC0/Terrain/aerial_rocks_02_*`). `Generated/Island2/Island2_Palette.png` solo contiene los 10 colores planos de los propios materiales de Kenney.

## Río de la extensión - tierra mojada (descargado el 2026-12-21, CC0 1.0)

Poly Haven, licencia CC0 (https://polyhaven.com/license). Texturas de 1k; el color se oscureció (y el de las piedras de río se desaturó hacia gris) en nuestra copia
para el aspecto mojado, y los mask maps se empaquetaron igual que en la Fase 3A (R = 0, G = AO, B = desplazamiento normalizado, A = 1 - rugosidad).

| Uso | Archivos | Origen | Autor/es |
|---|---|---|---|
| Capa piedra de río lisa y mojada (`Floor_RiverStone`) | `Terrain/river_small_rocks_*` | [Poly Haven - River Small Rocks](https://polyhaven.com/a/river_small_rocks) | Rob Tuytel (fotografía y proceso), Rico Cilliers (ajuste menor) |
| Capa grava y tierra lavada de orilla (`Floor_WetGravel`) | `Terrain/rocks_ground_02_*` | [Poly Haven - Rocks Ground 02](https://polyhaven.com/a/rocks_ground_02) | Rob Tuytel |

## Montañas nevadas del horizonte (2026-12-26, CC0)
Fotos reales de Wikimedia Commons, licencia CC0 1.0. Recortadas (cielo a transparente, laderas laterales perfiladas) y reducidas en `Assets/Art/Skyline/`.
- `Alps_Panorama.png`: "View of the Mont Blanc massif from Grande Épaule, Saint-Gervais-les-Bains, 2025", DimiTalen. https://commons.wikimedia.org/wiki/File:View_of_the_Mont_Blanc_massif_from_Grande_%C3%89paule,_Saint-Gervais-les-Bains,_2025.jpg
- `Alps_Peak_01.png` y `Alps_Peak_03.png`: "Zermatt, Switzerland (Unsplash FwD7A9EQJ2c)", Pawel Kilinski. Borrado el cable del helicóptero. https://commons.wikimedia.org/wiki/File:Zermatt,_Switzerland_(Unsplash_FwD7A9EQJ2c).jpg
- `Alps_Peak_02.png`: "Gornergrat ridge under patchy clouds (Unsplash)", Samuel Zeller. Tono y contraste igualados a los otros picos. https://commons.wikimedia.org/wiki/File:Gornergrat_ridge_under_patchy_clouds_(Unsplash).jpg

## Iconos del HUD (2026-12-26, MIT)
`Assets/Art/UI/Icons/*.png`: Tabler Icons 3.31.0, © Paweł Kuna, licencia MIT (`Assets/Art/UI/Icons/LICENSE-Tabler.txt`). https://tabler.io/icons
Pasados a PNG en blanco puro con trazo más fino (1.5–1.6 en vez de 2): axe, focus-2, arrow-big-up, hand-grab, hammer, sun, moon, eye y camera. `Icon_Log.png` es un dibujo propio en el mismo estilo.

## Agua (2026-12-26, propia)
- `Assets/Art/Water/Water_Waves.png` y `Water_Foam.png`: texturas teselables generadas por código para este proyecto (espectro de olas y ruido celular). Sin material de terceros.
- `Water_ShoreMap.png`: horneada desde el terreno con Wilds -> Agua -> Rehornear orillas.

## Nubes (2026-12-26, propia)
- `Assets/Art/Sky/Sky_Clouds.png`: generada por código (ruido Perlin-Worley repetible). Sin licencias de terceros.

## Estilo alpino (`Assets/Art/Imported/Alpine/`)

| Uso | Archivos | Fuente | Autor | Licencia |
|---|---|---|---|---|
| Rocas grises (7), reducidas a 384-512 / 128 triángulos; color desaturado | `Rocks/` | [Poly Haven - Rock Moss Set 02](https://polyhaven.com/a/rock_moss_set_02) | Kless Gyzen | CC0 |
| Cantos rodados de orilla, 1K; máscara G=AO, B=altura, A=1-rugosidad | `Pebbles/` | [Poly Haven - Ganges River Pebbles](https://polyhaven.com/a/ganges_river_pebbles) | Amal Kumar | CC0 |
| Tarjeta genciana: fotos recortadas y compuestas | `Flowers/` | [obs. 119645999](https://www.inaturalist.org/observations/119645999), [obs. 81872332](https://www.inaturalist.org/observations/81872332) | pieterhuy, rouk1_mal1 (iNaturalist) | CC0 |
| Tarjeta edelweiss: fotos recortadas y compuestas | `Flowers/` | [obs. 214780928](https://www.inaturalist.org/observations/214780928) | thierrya (iNaturalist) | CC0 |
| Tarjeta flor_amarilla (Trollius europaeus): fotos recortadas y compuestas | `Flowers/` | [obs. 166587297](https://www.inaturalist.org/observations/166587297), [obs. 65077656](https://www.inaturalist.org/observations/65077656), [obs. 163436771](https://www.inaturalist.org/observations/163436771) | denispeace, eliooblomoff, terolinjama (iNaturalist) | CC0 |
| Tarjeta helecho_montana: fotos recortadas y compuestas | `Flowers/` | [obs. 239416445](https://www.inaturalist.org/observations/239416445) | alexanderwieser (iNaturalist) | CC0 |
| Briznas de hierba al pie de las tarjetas | `Flowers/*.png` | ambientCG Foliage 005 (ya registrado arriba) | ambientCG | CC0 |

## Terreno alpino de las dos islas (2026-12-27, CC0)
Capas de `Island_Extension` en `Assets/Art/Imported/Alpine/Layers/`; `Island` usa `Generated/Floor/`. Los `_diff` de esta
lista están corregidos de color (menos saturados, grises fríos / verde oliva) a partir del original.

| Uso | Archivos | Fuente | Autor | Licencia |
|---|---|---|---|---|
| Roca de las dos islas (`Floor_MossyRock`, `Floor_AlpineRock`, pared proyectada y roca lejana). Sustituye a Aerial Rocks 02. El color lleva horneados AO y una luz desde arriba | `CC0/Terrain/rock023_*` | [ambientCG - Rock 023](https://ambientcg.com/a/Rock023) | ambientCG | CC0 |
| Derrubio y conos (`Floor_Scree`) | `CC0/Terrain/rock_ground_*` | [Poly Haven - Rock Ground](https://polyhaven.com/a/rock_ground) | Rob Tuytel | CC0 |
| Pradera (`Floor_AlpineGrass`); normal original | `CC0/Terrain/grass004_alpino_diff.jpg` | ambientCG Grass 004 (ya registrado) | ambientCG | CC0 |
| Cantos de orilla (`Floor_Pebbles`); normal y máscara originales | `Alpine/Pebbles/ganges_river_pebbles_gris_diff.jpg` | Poly Haven Ganges River Pebbles (ya registrado) | Amal Kumar | CC0 |

## Abetos alpinos de `Island_Extension` (descargado el 2026-12-28, CC0 1.0)

| Uso | Archivos | Origen | Autor/es | Licencia |
|---|---|---|---|---|
| Atlas de ramas, punta e impostores de los 3 abetos (ramitas recompuestas y oscurecidas con `Tools/abetos/make.py`; el trozo de corteza sale de `CC0/Trees/spruce_bark_diff.jpg`) | `Alpine/Spruce/Abeto_Atlas.png` | [Poly Haven - Fir Sapling Medium](https://polyhaven.com/a/fir_sapling_medium) (`twigs_diff` y `twigs_alpha` a 1K, https://polyhaven.com/license) | Rico Cilliers, Rob Tuytel | CC0 |

## Suelo y pasto de `Island_Extension` (descargado el 2026-12-28, CC0 1.0)
Generados con `Tools/suelo/make.py`. Color: AO incorporado, manchas grandes igualadas y tono oscurecido. Sin máscara: la altura
de la pradera sale del brillo de su color, en el shader.

| Uso | Archivos | Origen | Autor/es | Licencia |
|---|---|---|---|---|
| Pradera (`Floor_MeadowDirt`); normal original | `CC0/Terrain/forrest_ground_01_{diff,nor}.jpg` | [Poly Haven - Forrest Ground 01](https://polyhaven.com/a/forrest_ground_01) | Rob Tuytel | CC0 |
| Agujas bajo los abetos (mezcladas con la máscara de bosque) | `CC0/Terrain/forrest_ground_03_diff.jpg` | [Poly Haven - Forrest Ground 03](https://polyhaven.com/a/forrest_ground_03) | Rob Tuytel | CC0 |
| Atlas de pasto: `GrassAtlas` menos amarillo, más 4 tarjetas lejanas dibujadas desde las matas `Tuft_*` | `Alpine/Grass/AlpineGrassAtlas.png` | ambientCG Foliage 005 y 002 (ya registrados arriba) | ambientCG | CC0 |

## Fogatas (`CC0/Campfire/`, descargado el 2026-12-30, todo CC0 1.0)

| Uso | Archivo | Fuente | Autor |
|---|---|---|---|
| Piedras | `campfire_stone_*` | [Poly Haven - Stone Fire Pit](https://polyhaven.com/a/stone_fire_pit) | Sebastian Platen |
| Palos | `campfire_wood_*` | [Poly Haven - Dry Branches Medium 01](https://polyhaven.com/a/dry_branches_medium_01) | Rico Cilliers |
| Hojas | `campfire_litter_diff (izq.)` | [Poly Haven - Dry Decay Leaves](https://polyhaven.com/a/dry_decay_leaves) | Amal Kumar |
| Ceniza | `campfire_litter_diff (der.)` | [Poly Haven - Burned Ground 01](https://polyhaven.com/a/burned_ground_01) | Rob Tuytel |
| Llamas | `campfire_flame_15x4` | [Unity Labs - SmallFlame01](https://unity.com/blog/engine-platform/free-vfx-image-sequences-flipbooks) | Unity Labs Paris |

Reducidos y montados en `campfire_cc0.fbx` (Blender). `campfire_coals` y `campfire_spark` son propios. Prefabs: *Wilds → Fogatas realistas* (`CampfireSetup.cs`).

## Peces y fauna marina (descargado el 2026-12-29) - ATRIBUCIÓN OBLIGATORIA

Carpeta `Assets/Art/Imported/SeaLife/`. Reducidos con Blender (`Tools/sea_models.py`): una malla por especie, sin esqueleto.

- **Trucha** (`Trout.fbx`, `Trout.png`): "Rainbow Trout" by WeaponGuy, https://opengameart.org/content/rainbow-trout, **CC BY 3.0**
  (https://creativecommons.org/licenses/by/3.0/). Cambios: 796 a 480 triángulos, textura recortada a 512x192.
- **Tiburón, delfín, ballena, mantarraya y tortuga** (`Shark`, `Dolphin`, `Whale`, `Manta`, `Turtle`): "Sea Life" by vinish.dev
  (https://vinish.dev/free-3d-models/sea-life/), **CC BY 4.0** (https://creativecommons.org/licenses/by/4.0/).
  Cambios: piezas unidas, reducidas a 1.200-1.800 triángulos, colores oscurecidos y pasados a los vértices.

## Sonido (`Assets/Audio/Island2/`) - todo CC0 1.0

Preparado con `Tools/audio_prepare.sh` (mono, 32 kHz, bucles con fundido en la unión). Los de Freesound salen de la escucha previa pública.

| Archivo | Autor y título | Fuente |
|---|---|---|
| `AMBIENTE/cascada_loop` | Nox_Sound - Waterfall Ribeira dos Caldeirões | https://freesound.org/people/Nox_Sound/sounds/829633/ |
| `AMBIENTE/pajaro_01`..`05` | pauliuw - Forest bird sounds (1, 3, 5, 7, 9) | https://opengameart.org/content/forest-bird-sounds |
| `AMBIENTE/fogata_loop` | PagDev - Fireplace sound loop | https://opengameart.org/content/fireplace-sound-loop |
| `ANIMALES/conejo_hierba` | Montacue - The Rustle of a Bush | https://freesound.org/people/Montacue/sounds/178615/ |
| `JUGADOR/jugador_dano_01` | elynch0901 - Male Grunting In Pain | https://freesound.org/people/elynch0901/sounds/464486/ |
| `JUGADOR/jugador_dano_02` | MrFossy - Voice_AdultMale_PainGrunts_09 | https://freesound.org/people/MrFossy/sounds/547209/ |
| `LEJANOS/lejano_criatura` | qubodup - Wildlife Creature Warning Howl | https://freesound.org/people/qubodup/sounds/743078/ |
| `LEJANOS/lejano_lamento` | joelu2001 - Distant Sinister Moan | https://freesound.org/people/joelu2001/sounds/360593/ |
| `LEJANOS/lejano_rama` | kyles - branch break snap crunch nice | https://freesound.org/people/kyles/sounds/452109/ |
| `LEJANOS/lejano_colimbo` | pschrandt - loon | https://freesound.org/people/pschrandt/sounds/428077/ |

Los anteriores a esos (pasos en pasto, viento, río, mar, búho, zorro, golpe de tronco) son CC0 de Kenney, OpenGameArt y Freesound.

Cortados de los **WAV originales** con `Tools/audio_originals.py` (mono, 32 kHz). Colección de Craig Smith, USC Cinema y Sunset Editorial
en archive.org, **CC0 1.0** (https://creativecommons.org/publicdomain/zero/1.0/):

| Archivo | Grabación | Fuente |
|---|---|---|
| `TALA_Y_MADERA/hacha_grueso_*` | Red_Library_Tools (R15-11 Axe Thuds) | https://archive.org/details/Red_Library_Tools |
| `TALA_Y_MADERA/hacha_joven_*` | SSE_Library_WOOD (Two people chopping a tree with axes) | https://archive.org/details/SSE_Library_WOOD |
| `TALA_Y_MADERA/crujido_*` | Red_Library_Foley_Props_4 (R27-08 Snap and Break Large Stick or Limb) | https://archive.org/details/Red_Library_Foley_Props_4 |
| `TALA_Y_MADERA/crujido_joven_02` | Red_Library_Foley_Props_5 (R27-14 Break Sticks and Twigs) | https://archive.org/details/Red_Library_Foley_Props_5 |
| `TALA_Y_MADERA/crujido_*`, `caida_*` | Red_Library_Nature_Rain (R22-33, R22-44 Tree Falls and Hits Ground) | https://archive.org/details/Red_Library_Nature_Rain |
| `TALA_Y_MADERA/crujido_*`, `caida_*` | GOLD_TAPE_26_Crashes (G26-24 Tree Crashes) | https://archive.org/details/GOLD_TAPE_26_Crashes |
| `JUGADOR/recoger_madera_*`, `AMBIENTE/rama_cruje_*`, `VEGETACION/roce_pasto_*` | Red_Library_Foley_Props_2 (R22-29 Wood Sticks, R22-34 Light Wood Creaks, R18-06 Straw or Brush) | https://archive.org/details/Red_Library_Foley_Props_2 |
| `JUGADOR/recoger_hojas_*`, `VEGETACION/roce_arbusto_*` | Red_Library_Foley_Props_3 (R22-38 Crush Leaves and Twigs) | https://archive.org/details/Red_Library_Foley_Props_3 |
| `AMBIENTE/rafaga_ramas_*` | GOLD_TAPE_55_56_Weather-Wind (G55-03 Wind in Trees) | https://archive.org/details/GOLD_TAPE_55_56_Weather-Wind |
| `AMBIENTE/grillo_*` | Red_Library_Animals_Misc (R01-48, R28-15, R28-16, R28-17) | https://archive.org/details/Red_Library_Animals_Misc |
| `AMBIENTE/pajaro_06`..`13` | Red_Library_Animals_Birds (R30-35, R30-38, R01-32, R30-33, R04-34) | https://archive.org/details/Red_Library_Animals_Birds |

## Caníbales y voces (`Assets/Audio/{Canibales,Jugador,General,Tension}/`, importados el 2027-01-01)

Según el autor del proyecto: generados con ElevenLabs y/o descargados de librerías gratuitas sin copyright (Pixabay / Mixkit /
Freesound CC0). El origen de cada archivo no está registrado. Convertidos a OGG mono 32 kHz, silencios recortados y volumen ajustado.

| Archivo | Nombre original |
|---|---|
| `Canibales/canibal_grito_lejano_01` | Hombre-salvaje-lejano-grita-desde-un-oscuro-valle-brumoso.mp3 |
| `Canibales/canibal_grito_lejano_02` | grito-desde-el-bosque-HOM.mp3 |
| `Canibales/canibal_h_dano_01` | Caníbal-HOMBRE — Recibe un golpe.mp3 |
| `Canibales/canibal_m_dano_01` | Caníbal MUJER—Recibe-un-golpe:.mp3 |
| `Canibales/canibal_h_muerte_01` | Caníbal-HOMBRE — Muere-(último quejido).mp3 |
| `Canibales/canibal_m_muerte_01` | Caníbal-MUJER—Muere-(último-quejido).mp3 |
| `Canibales/canibal_pasos_01` | Caníbales-(un-solo-sonid- para-todos)CAMINANDO.mp3 |
| `Jugador/Hombre/hombre_dano_01` | Daño-al-ser-atacado-golpeado-Hombre.mp3 |
| `Jugador/Hombre/hombre_caida_01` | CAIDA-DE-HOMBRE.mp3 |
| `Jugador/Hombre/hombre_cansado_01` | Agitado(después-de-correr-HOMBRE).mp3 |
| `Jugador/Hombre/hombre_miedo_01` | Miedo(cuando-te-acechan-de-noche-o-te-rodean)HOMBRE.mp3 |
| `Jugador/Hombre/hombre_talar_01` | machetear-cansado-agitado-Hombre.mp3 |
| `Jugador/Mujer/mujer_dano_01` | daño-al-ser-golpeado-mujer.mp3 |
| `Jugador/Mujer/mujer_caida_01` | CAIDA-DE-MUJER.mp3 |
| `Jugador/Mujer/mujer_cansada_01` | Agitado(después-de-correr)MUJER.mp3 |
| `Jugador/Mujer/mujer_miedo_01` | Miedo(cuando-te-acechan-de-noche-o-te-rodean)MUJER.mp3 |
| `Jugador/Mujer/mujer_talar_01` | machetear-cansado-agitado-Mujer.mp3 |
| `Jugador/Mujer/mujer_llanto_cueva_01` | mujer-con-miedo-llorando-en-cuevas.mp3 |
| `Jugador/Comun/correr_rapido_01` | más-rápido-para-cuando-corren-HOMBRE-MUJER.mp3 |
| `Jugador/Comun/beber_agua_01` | TOMAR-AGUA-HOMBRE-MUJER.mp3 |
| `General/golpe_seco_01` | para-cuando-el-hacha-o-puño-conecta.mp3 |
| `General/machete_madera_01` | machete-contra-la-madera-el-impacto-al-árbol.mp3 |
| `General/pasos_bosque_01` | Jugadores-(Hombre-y-Mujer-usan-el-mismo)Paso-natural-en-bosque-pasto-tierra.mp3 |
| `General/charco_01` | Pisar-un-charco-agua-bajita-AUIDIO-PARA-TODOS.mp3 |
| `General/chapuzon_02` | Chapuzón-(cuando-entras-de-golpe-o-caes-al-agua)PARA-TODOS.mp3 |
| `Tension/suspenso_miedo_01` | suspenso-miedo.mp3 |
| `Tension/suspenso_susto_01` | suspenso-despues-de-ver-algo-atrrador.mp3 |

`Cortes/*`: pasos y esfuerzos sueltos, recortados de `pasos_bosque_01`, `correr_rapido_01`, `charco_01`, `hombre_talar_01` y
`mujer_talar_01` con `Tools/audio_cortes.py`.

## Animaciones de los caníbales (`Characters/Cannibals/Animations/*.anim`, CC0 1.0)

[Universal Animation Library 1 y 2 [Standard]](https://quaternius.com/packs/universalanimationlibrary.html), Quaternius.
