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

Generado por código en este proyecto (sin assets de terceros): pinos, árboles jóvenes, sotobosque y flores procedurales,
texturas de agujas y hojas, terreno de la isla, agua y cielo.

## Fase 3A - suelo realista (descargado el 2026-11-30, todo CC0 1.0)

Carpeta `Assets/Art/Imported/CC0/`. Licencias: Poly Haven https://polyhaven.com/license y ambientCG https://docs.ambientcg.com/license/ (ambos CC0, sin atribución obligatoria; se registra igual).
Derivados hechos por nosotros (sin pintar nada a mano ni generar texturas): los mask maps de Terrain Lit se empaquetaron de los mapas
reales de cada set (R = 0, G = AO, B = desplazamiento normalizado, A = 1 - rugosidad); la hojarasca base se igualó en color (media y
desviación por canal) a la versión ya graduada del juego; el difuso de troncos/tocones lleva multiplicado su propio AO; los atlas de
pasto y hojas combinan el color con su mapa de opacidad.

| Uso | Archivos | Origen | Autor/es |
|---|---|---|---|
| Capa hojarasca oscura | `Terrain/forest_leaves_04_*` | [Poly Haven - Forest Leaves 04](https://polyhaven.com/a/forest_leaves_04) | Rob Tuytel |
| Capa barro húmedo | `Terrain/mud_forest_*` | [Poly Haven - Mud Forest](https://polyhaven.com/a/mud_forest) | eye-candy.xyz |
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
