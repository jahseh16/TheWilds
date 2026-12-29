# Progreso `Island_Extension` (corte: 2026-12-28)
Unity 6000.3.29f1, URP, Android gama baja/media (Redmi 15, Adreno 610). Escena: `Assets/Scenes/Main.unity`. Rama: `main`. Último commit: `7f1175a`.

## Hecho y guardado en `Main`
- **Relieve y río (`e97fc38` / `7f1175a`):** `Island_Extension` (-700,-10,0), 700×230×700, 4 capas (`Floor_Pebbles`, `Floor_AlpineGrass`, `Floor_AlpineRock`, `Floor_WetGravel` en capa 3). Poza y río con `Water_River.mat`.
- **Luz, niebla y ciclo día/noche (3.3–3.4):** `TimeOfDay.cs` por fases (`DuskLook`/`DawnLook`), luna y exposición nocturna reajustadas en 3.7. `ForestMask_Island_Extension` es RG16 (verde = humedad).
- **Abetos alpinos (3.6, sin commit):** 2500 árboles nuevos (`Abeto_A/B/C/Brote`, 1408–24 tris, atlas 1024). Los 3116 de `Island` intactos. Herramienta: `Assets/Editor/AlpineSpruce.cs` (*Wilds/Abetos alpinos de Island_Extension*).

## Suelo, pasto y noche al estilo *The Forest* (3.7, aplicado y guardado en `Main`, sin commit)
- **Suelo:** capa 1 = `Floor_MeadowDirt` (Forrest Ground 01, tinte `0.88/1/0.98`), agujas bajo los abetos por máscara, claros de tierra y barro en la orilla.
- **Cobertura:** 98 649 plantas (90 496 de pasto), 24 troncos y 16 tocones con colisión (`Debris_Extension`). Tintes finales: oliva `0.82/0.85/0.82`, seco `0.74/0.77/0.76`, translucidez `0.32/0.30`.
- **Noche (las dos islas):** la del plan salía casi negra, se abrió un poco: luna `0.26`, −20° = exp `1.80`, contr `1.05`, sat `0.60`, relleno `1.20`. Queda a algo más de la mitad de brillo que la antigua. −8° como en el plan.
- **Comprobado en el editor:** 0 errores de C# y shader; el fragmento GLES3 del terreno lee **16 texturas** en las dos islas (declara 17: `_MainLightShadowmapTexture` no se lee); Depth Priming `Forced`; huellas intactas; 31–131 mil triángulos por vista en las capturas de `Island_Extension` (720p, Depth Priming desactivado).
- **Falta:** medir FPS y ver suelo y noche en el Redmi.
- Herramienta repetible: *Wilds → Suelo y pasto alpino (Island_Extension)*. En otra sesión de Unity respeta la pintura y rehace el resto. Se borraron `Alpine_grass_01/02/03.mat` (sin uso).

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