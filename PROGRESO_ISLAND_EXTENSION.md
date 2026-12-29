# Progreso `Island_Extension` (corte: 2026-12-29)
Unity 6000.3.29f1, URP, Android gama baja/media (Redmi 15, Adreno 610). Escena: `Assets/Scenes/Main.unity`. Rama: `main`. Último commit: `5a60d36`.

## Hecho y guardado en `Main`
- **Relieve y río (`e97fc38` / `7f1175a`):** `Island_Extension` (-700,-10,0), 700×230×700, 4 capas (`Floor_Pebbles`, `Floor_AlpineGrass`, `Floor_AlpineRock`, `Floor_WetGravel` en capa 3). Poza y río con `Water_River.mat`.
- **Luz, niebla y ciclo día/noche (3.3–3.4):** `TimeOfDay.cs` por fases (`DuskLook`/`DawnLook`), luna y exposición nocturna reajustadas en 3.7. `ForestMask_Island_Extension` es RG16 (verde = humedad).
- **Abetos alpinos (3.6, `b530194`):** 2490 árboles (`Abeto_A/B/C/Brote`, 1408–24 tris, atlas 1024). Los 3116 de `Island` intactos. Herramienta: `Assets/Editor/AlpineSpruce.cs` (*Wilds/Abetos alpinos de Island_Extension*).

- **Suelo, pasto y noche (3.7, `b530194`):** `Floor_MeadowDirt` en capa 1, agujas bajo los abetos, troncos y tocones, luna `0.26` y exposición nocturna `1.80`; terreno en 16 texturas GLES3.
- **Río, arroyo y tierra (3.8, `7880e7d`):** río irregular de 7–18 m, `Arroyo_Valle`, 3179 juncos y claros de tierra. Diseño en `Tools/rio/make.py`.
- **Cascada (3.9, `5a60d36`):** `Water_Fall.mat`, 58 rocas mojadas y vegetación; quinta capa del terreno quitada. Herramienta `ValleyFall.cs`.

## Fauna, sonido y peces (4.0, guardado en `Main`, SIN commit)
- Herramienta repetible: *Wilds → Fauna, sonido y peces* (`Assets/Editor/LifeSetup.cs`).
- **Animales:** nodo `Visual` a 180° en los 5 prefabs. 78 territorios (`WildlifeSites.asset`, con mapa de agua dulce de 1 m): por isla 5 manadas de ciervos (3–4 + macho), 4 de cazadores (lobos 2–3 de noche, zorros 1–2) y 30 conejos. Se activan a < 90 m, tope 10.
- **Sonido:** `GameAudio.cs` (objeto `Audio`), 91 clips mono. Camas: viento (suena un tercio del tiempo), mar, río, cascada, fogata y vadeo. Volúmenes `GameAudio.Ambience` / `Effects`, aún sin menú. Aplicar solo el sonido: *Wilds → Solo sonido*.
- **Sonido, sin bucles (4.1):** pájaros y grillos en ráfagas de 1–4 desde puntos fijos y 5–25 s de silencio (`silence`); tala, crujido y caída con árbol joven o tronco grueso (`trunk`, corte en 0,34 m de radio); recogida de madera o piedra; ráfagas de viento cada 22–55 s; roce al andar entre pasto alto (`tallGrass`), helechos, arbustos y brotes. Originales WAV CC0 cortados con `Tools/audio_originals.py`.
- **Peces:** `FishField.cs` + `Wilds/SeaLife` (instanciado, sin sombras, cola Transparent-9: se dibuja tras el agua y no entra en la pasada de profundidad). Truchas 6+5+5 en 3 pozas; en el mar tortuga, manta, tiburón, delfines y ballena (solo se dibuja el sitio más cercano).
- **Comprobado en Play (editor):** 0 errores de C#/shader, 0 animales en agua o de espaldas, tope respetado, pasos/vadeo/tala suenan. Capturas en `ASSETS_DESCARGADOS_REVISION/FAUNA_PECES_CAPTURAS/`.
- **Falta:** FPS y escucha en el Redmi (también río, cascada y noche); poner los créditos CC BY (`Assets/Art/Imported/CREDITS.md`) en el juego antes de publicar; menú de volumen.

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