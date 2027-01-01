# Progreso `Island_Extension` (corte: 2027-01-01)
Unity 6000.3.29f1, URP, Android gama baja/media (Redmi 15, Adreno 610). Escena: `Assets/Scenes/Main.unity`. Rama: `main`.

## Hecho y guardado en `Main`
- **IA de los caníbales (Fase 3, 01-01, sin commit):** `Assets/Scripts/Runtime/Cannibals/` (jefe, normal, mujer y chamán, que sustituye al flaco; máx. 5), vida en Solo (`SoloLife.cs`), agacharse sin botón (tecla C), hora compartida en sala, vela en el bastón. Menú *Wilds/Caníbales/Poner la IA en la escena*. `PerfProbe`: `cannibals` / `cannibalsN`. Probado en el Editor en Solo y con segundo cliente; falta medir en el Redmi
- **Personajes y animaciones (Fase 2, 01-01, sin commit):** hombre `Ch42` / mujer `Ch02` a elegir al iniciar, blur solo en los menús (`MenuBlurPass.cs`), animaciones de jugador y caníbales conectadas (*Wilds/Personajes/Conectar animaciones* y *Elección hombre-mujer*). Probado en el Editor en Solo y con un segundo cliente real; falta el Redmi. Sigue la Fase 3 (IA de caníbales), solo con aprobación.
- **Relieve y río (`e97fc38` / `7f1175a`):** `Island_Extension` (-700,-10,0), 700×230×700, 4 capas (`Floor_Pebbles`, `Floor_AlpineGrass`, `Floor_AlpineRock`, `Floor_WetGravel` en capa 3). Poza y río con `Water_River.mat`.
- **Luz, niebla y ciclo día/noche (3.3–3.4):** `TimeOfDay.cs` por fases (`DuskLook`/`DawnLook`), luna y exposición nocturna reajustadas en 3.7. `ForestMask_Island_Extension` es RG16 (verde = humedad).
- **Abetos alpinos (3.6, `b530194`):** 2490 árboles (`Abeto_A/B/C/Brote`, 1408–24 tris, atlas 1024). Los 3116 de `Island` intactos. Herramienta: `Assets/Editor/AlpineSpruce.cs` (*Wilds/Abetos alpinos de Island_Extension*).
- **Suelas y objetos al suelo en `Island` (31-12, sin commit):** `FootGrounding.cs` (pies por IK), `ContactShadow.cs`, sesgo propio de sombra en el sol; 96 troncos, 69 tocones y 8 arbustos bajados. Menús: *Wilds/Personajes/Apoyar suelas (Ch42)* y *Wilds/Objetos flotando en Island* (Revisar / Bajar al suelo). Falta ver en el Redmi; `Island_Extension` sin revisar.
- **Suelo, pasto y noche (3.7, `b530194`):** `Floor_MeadowDirt` en capa 1, agujas bajo los abetos, troncos y tocones, terreno en 16 texturas GLES3.
- **Río, arroyo y tierra (3.8, `7880e7d`):** río irregular de 7–18 m, `Arroyo_Valle`, 3179 juncos y claros de tierra. Diseño en `Tools/rio/make.py`.
- **Cascada (3.9, `5a60d36`):** `Water_Fall.mat`, 58 rocas mojadas y vegetación; quinta capa del terreno quitada. Herramienta `ValleyFall.cs`.
- **Fauna, sonido y peces (4.0–4.1, `b7a2ba9`):** 78 territorios de animales (tope 10 activos), 91 clips con camas y ráfagas, peces instanciados en pozas y mar. Herramienta: *Wilds → Fauna, sonido y peces* (`LifeSetup.cs`). Capturas en `ASSETS_DESCARGADOS_REVISION/FAUNA_PECES_CAPTURAS/`.
- **Rendimiento 5.0–5.1:** pasto de `Island` con malla de 6 triángulos desde 12 m. El shader de terreno con `textureGrad` en ramas (`a20e03b`) salió 2–3,5× más lento en el Redmi: revertido al de `b7a2ba9`, que sigue por defecto. `PerfProbe` para comparar: `nomask`, `flat`, `nomask+flat`, `basemap25`, `leaves0`, `terrain0`, `covfar0`, `debris0`, `at=x_z_yaw_pitch`, `home`, `dyn`.
- **Rendimiento 5.2:** `C+A` por defecto (`HighQuality.cs`, −2 a −16 ms); probe con `imp`, `zoom4`, `scope`, `flat0+basemap150`. Impostores horneados en `Assets/Resources/Impostors` (*Wilds → Impostores de los árboles lejanos*). La licencia local de Unity vence cada ~30 días: `unity auth login`.
- **Fogatas realistas (`283f143`):** `Campfire.prefab` y `CampfireStone.prefab` CC0 con `CampfireVisual`; el terreno ya recibe la luz del fuego. Herramienta `CampfireSetup.cs`.
- **Noche oscura y fuego ámbar (`bc4ef6b`):** luna `0.21`, exposición `1.60`, saturación `0.82`; la luz de fogata (`#FF8A2B`, 5.5, 13 m) ya va en lineal y cae con la distancia (`WildsFire.hlsl`).
- **Lona de crafteo (`bc4ef6b`) y fondo desenfocado:** foto fija a 1/8 al abrir la mochila (`CraftingBackdrop.cs`), se libera al cerrar. `PerfProbe` tiene `fires` (enciende ambas fogatas).
- **HUD y troncos (31-12):** aros del HUD como anillo de malla (`HudRing.cs`) y `lodBias` 0,5 (troncos y tocones). `PerfProbe`: `rimquad` y `lodbias1.4` para volver a lo anterior.
- **Menú y salas (31-12):** menú estilo *The Forest* (`NetworkMenu*.cs`, `MenuStyle.cs`, `MenuButton.cs`): INICIAR solo, CREAR SALA y UNIRSE con código de 6 números (`RoomCode.cs`, mismo Wi-Fi, puerto 7777, 2–4 jugadores). Con `PerfProbe` no aparece. Probado en el Editor con dos jugadores en el mismo proceso.

## Falta
- **Red:** probar en dos celulares. Aún no se comparten entre jugadores: árboles talados, objetos, fogatas, construcciones ni animales.
- **Crash al arrancar (resuelto 31-12 al reiniciar el Redmi):** error KGSL errno 35 + SIGSEGV. Antes `40c2e5f` 8/10 y `0eb9e3f` 2/7 (7 días encendido); tras reiniciar, 0/10 en ambas. Si vuelve, reiniciar antes de culpar al código.
- **Redmi en inicio de día (0.5, sin animales), `b79a48b`:** 34,55 ms (28,9 FPS); antes 36,15. `lodBias` 0,5 ≈ −1,5 ms; aros del HUD: nada medible. Faltan ≈1,2 ms para 33,3. Árboles ≈6,1 ms (medios 2,5, lejanos 2D 1,9, cercanos 1,1, sombras 0,6).
- **Aplicado (`a648353`):** resolución fija al 100 % (`DynamicResolution.minScale` 1) y árboles hasta 450 m. No bajar resolución (decisión del usuario); a 100 % el inicio midió ≈91 ms (11 FPS): falta recuperar rendimiento sin tocarla.
- **Vulkan primero (`a648353`):** Android `Vulkan,OpenGLES3`, Editor Linux `Vulkan,OpenGLCore`; `WildsTerrainLitPasses.hlsl:336` usa `sampler_Normal2` (sin eso Vulkan no dibuja el suelo). Editor 25 → 14-16 ms. Falta medir en el Redmi: el 02-12 Vulkan fue más lento allí. Al compilar hay que incluir `ProjectSettings.asset`.
- **Ambiente tipo *The Forest* (`a648353`):** `ForestMist.cs` (bruma cerrada con 8-30 árboles a 30 m, abierta en altura) y `TimeOfDay.Atmosphere()` (sombras frías, menos brillo; noche intacta); árboles lejanos con luz (`ImpLit_*`; los `Imp_*` viejos quedan para comparar, borrarlos al aprobar); pasto lejano a 120 m con el color del suelo (`CoverField.distant*`). `PerfProbe`: `impold`, `covdist0`, `atmos0`, `mist0`. PC: +0-0,5 ms (lago ≈55 FPS). Falta medir en el Redmi.
- **Build 2 sin medir:** `imp` por defecto (`TreeField.farImpostors`), `LookArea` sin dibujar, `zoom4` con basemap 100 m. Medir inicio, `ui0` y cascada con `zoom4`.
- Referencia Build 1 (0.5): inicio 39,3 ms; árboles ~8, terreno ~3,7, troncos/tocones ~3,4, UI ~3, pasto ~1,8. Si inicio no llega a 30 FPS: troncos y tocones.
- **Suelo lejano (sin medir en el Redmi):** basemap 40 m con fundido (Astra) y switches en `PerfProbe`: `anisoN`, `macro`/`macroN`/`macrokN`, `basemapN`, `bmres1024`, `ref`. En editor, ni 80 m ni 1024 cambian lo que se ve; medir `aniso2` y `macro` en el Redmi.
- Mira real sin hacer: árboles no se dibujan tras 450 m, animales tras 105 m, colisión de árbol solo a 12 m.
- Sin aprobar: LOD de troncos y tocones, que la resolución dinámica vuelva a subir, agua.
- Escucha y noche en el móvil; créditos CC BY (`Assets/Art/Imported/CREDITS.md`) en el juego antes de publicar; menú de volumen.

## Coordenadas de cámara (Play, fov 62)
- Entrada: `(-75, 1.7, 332; pitch -1, yaw 272)`
- Mitad: `(-268, 2.2, 364; pitch 1, yaw 262)`
- Río: `(-205, 2.0, 392; pitch 10, yaw 300)`
- Poza/cascada: `(-528, 4.0, 372; pitch -6, yaw 300)`
- Aérea (fov 50, sin niebla): `(150, 300, -80; pitch 27, yaw 300)`
- *Para capturar en editor:* desactivar `CameraRig` y `DynamicResolution`, `TimeOfDay.running=false`, poner Depth Priming en `Disabled` **solo en memoria** durante Play y restaurarlo a `Forced` al terminar.

## Reglas vigentes
- NO hacer commit ni build sin pedirlo. RAM justa (8 GB): abrir Unity **una sola vez** al final y cerrarlo.
- NO tocar geometría de `Island`, `CameraRig.cs`, `TouchControls.cs`, ni `WildsGrade.hlsl`/niebla (salvo el ambiente del 31-12) ni assets de renderer/pipeline.
- Mantener Depth Priming en `Forced` y OpenGL ES3 (≤ 16 texturas). Sin Camera Depth Texture ni backups.
- NO ejecutar *Vida de Island_Extension* (`IslandExtensionLife.cs`) ni `Phase3B` (recolocan rocas/árboles).
- NO subir `ASSETS_DESCARGADOS_REVISION/`, `Assets/NewBrush*.brush`, `Packages/*`, `ProjectSettings/*`, `Assets/TutorialInfo/*`.
