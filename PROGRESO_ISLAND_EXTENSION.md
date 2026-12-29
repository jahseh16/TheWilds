# Progreso `Island_Extension` (corte: 2026-12-28)
Unity 6000.3.29f1, URP, Android gama baja/media (Redmi 15, Adreno 610). Escena: `Assets/Scenes/Main.unity`. Rama: `main`. Último commit: `7880e7d`.

## Hecho y guardado en `Main`
- **Relieve y río (`e97fc38` / `7f1175a`):** `Island_Extension` (-700,-10,0), 700×230×700, 4 capas (`Floor_Pebbles`, `Floor_AlpineGrass`, `Floor_AlpineRock`, `Floor_WetGravel` en capa 3). Poza y río con `Water_River.mat`.
- **Luz, niebla y ciclo día/noche (3.3–3.4):** `TimeOfDay.cs` por fases (`DuskLook`/`DawnLook`), luna y exposición nocturna reajustadas en 3.7. `ForestMask_Island_Extension` es RG16 (verde = humedad).
- **Abetos alpinos (3.6, `b530194`):** 2490 árboles (`Abeto_A/B/C/Brote`, 1408–24 tris, atlas 1024). Los 3116 de `Island` intactos. Herramienta: `Assets/Editor/AlpineSpruce.cs` (*Wilds/Abetos alpinos de Island_Extension*).

- **Suelo, pasto y noche (3.7, `b530194`):** `Floor_MeadowDirt` en capa 1, agujas bajo los abetos, troncos y tocones, luna `0.26` y exposición nocturna `1.80`; terreno en 16 texturas GLES3.

## Río, arroyo y tierra (3.8, `7880e7d`)
- **Río:** ancho de 7 a 18 m sin regularidad, cauce desviado hasta ±5,6 m, 6 bancos de grava y 4 entrantes con rocas. Ya no hay agua en el aire en las orillas.
- **Arroyo (`Arroyo_Valle`):** 133 m, del barranco sur (`-322, 194`) al río (`-338, 320`), se une a 58°. Se quitaron 10 abetos del cauce.
- **Agua y juncos:** `Water_River.mat` oliva-marrón; 3179 juncos en grupos (`Reed_A/B`, con el atlas de pasto que ya había: 0 texturas nuevas).
- **Tierra:** claros en el 31 % de la pradera; mojado solo en orillas, arroyo y hondonadas.
- **Comprobado en el editor:** 0 errores; `Island` intacta; Depth Priming `Forced`; shader y 4 capas del terreno sin cambios (≤ 16 texturas); 93–127 mil triángulos por vista a pie de río.
- **Falta:** medir FPS y ver río, juncos y noche en el Redmi. Desde muy alto las orillas se ven dentadas por el LOD del terreno (`pixelError` 14).
- Herramientas: `Tools/rio/make.py` (diseño, sin Unity) → *Wilds → Río y arroyo del valle (Island_Extension)*. Capturas en `ASSETS_DESCARGADOS_REVISION/RIO_ARROYO_CAPTURAS/`.

## Cascada del valle (3.9, guardada en `Main`, sin commit)
- **Agua:** `Water_Fall.mat` (`WildsWaterLite` con `_FALLS`): hebras finas con el ruido de `Water_Waves.png` (0 texturas nuevas), espuma que se deshace en 12 m de poza y bruma baja. 2400 triángulos.
- **Bordes:** 58 rocas mojadas (`Rock_Alpine_Wet.mat`, 17 con colisión), 142 helechos/ortigas/matas y 54 juncos. Terrenos y abetos sin tocar.
- Herramienta: *Wilds → Cascada del valle (Island_Extension)* (`ValleyFall.cs`, repetible). Capturas en `ASSETS_DESCARGADOS_REVISION/CASCADA_CAPTURAS/`. **Falta** verla y medir FPS en el Redmi.

## Coordenadas de cámara (Play, fov 62)
- Entrada: `(-75, 1.7, 332; pitch -1, yaw 272)`
- Mitad: `(-268, 2.2, 364; pitch 1, yaw 262)`
- Río: `(-205, 2.0, 392; pitch 10, yaw 300)`
- Poza/cascada: `(-528, 4.0, 372; pitch -6, yaw 300)`
- Aérea (fov 50, sin niebla): `(150, 300, -80; pitch 27, yaw 300)`
- *Para capturar en editor:* desactivar `CameraRig` y `DynamicResolution`, `TimeOfDay.running=false`, poner Depth Priming en `Disabled` **solo en memoria** durante Play y restaurarlo a `Forced` al terminar.

## Reglas vigentes
- NO hacer commit ni build sin pedirlo. RAM justa (8 GB): abrir Unity **una sola vez** al final y cerrarlo.
- NO tocar geometría de `Island`, `CameraRig.cs`, `TouchControls.cs`, `WildsGrade.hlsl`, niebla ni assets de renderer/pipeline.
- Mantener Depth Priming en `Forced` y OpenGL ES3 (≤ 16 texturas). Sin Camera Depth Texture ni backups.
- NO ejecutar *Vida de Island_Extension* (`IslandExtensionLife.cs`) ni `Phase3B` (recolocan rocas/árboles).
- NO subir `ASSETS_DESCARGADOS_REVISION/`, `Assets/NewBrush*.brush`, `Packages/*`, `ProjectSettings/*`, `Assets/TutorialInfo/*`.