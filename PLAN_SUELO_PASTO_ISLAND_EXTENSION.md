# Plan: suelo, pasto y noche (`Island_Extension`)
**Estado: APLICADO y guardado en `Main` (2026-12-28).** Sin commit ni build. Resultado y valores finales: `PROGRESO_ISLAND_EXTENSION.md`, punto 3.7. Solo falta medir en el Redmi; lo de abajo queda como registro.

## 1. Hecho (no repetir)
- **Texturas y créditos:** `forrest_ground_01_{diff,nor}.jpg`, `forrest_ground_03_diff.jpg`, `AlpineGrassAtlas.png`, `Tools/suelo/make.py` y `CREDITS.md`.
- **Shaders (sin compilar):** `WildsTerrainLit.shader`, `WildsTerrainLitBase.shader`, `WildsTerrainLitPasses.hlsl` (bajado de 17 a **16 texturas GLES3**; pared leída de `_Splat2`; agujas en `_Mask1` con keyword `_WILDS_NEEDLES` solo en `TerrainExtension.mat`), `WildsVegetation.shader` (sombra de bosque y sin translucidez de noche).
- **C# (compila):** `CoverField.cs` (`farBlend`), `TimeOfDay.cs` (luna `0.18`; −20°: exp `1.40`, contr `1.08`, sat `0.60`, relleno `1.00`; −8°: `1.60/1.07/0.80/1.05`), `Assets/Editor/AlpineGround.cs` (nueva, sin ejecutar), apoyos en `IslandExtensionLife.cs`, `ValleyWetSoil.cs`, `AlpineSpruce.cs`.
- **Diseño aplicado en código:** 4 capas (`Floor_Pebbles`, `Forrest Ground 01`, `Floor_AlpineRock`, `Floor_WetGravel` + agujas por máscara); pasto tope 95k (3D ≤12 m, fundido 12–15 m, tarjeta ≤34 m); helechos 46 m, gencianas 130 grupos, amarillas 63, edelweiss >24 m, ~300 piedritas, 24 troncos y 16 tocones.
- **Sin tocar todavía:** `Main.unity`, pintura del terreno, `CoverExtension.asset`, rocas, árboles y materiales.

## 2. Qué falta (en este orden)
1. Abrir Unity **una vez** y confirmar 0 errores de C# y de shader.
2. Con `Main` abierta, ejecutar **Wilds → Suelo y pasto alpino (Island_Extension)** (`Wilds.EditorTools.AlpineGround.Apply()`) y leer el informe. **No** usar *Vida de Island_Extension*.
3. Comprobar:
   - Variante GLES3 del terreno: **≤ 16 texturas** en ambas islas.
   - Depth Priming en `Forced`; conteo de instancias y triángulos en vista.
   - Que coincidan los `sha256` de la sección 3.
4. Capturas de **día y de noche** (pradera, orilla, borde de bosque, vista media). Ajustar tintes/densidad si hace falta (repetible en la misma sesión; si se cierra Unity, `Temp/AlpineGround_weights.bytes` se borra y habría que restaurar `IslandExtensionTerrain.asset` desde git para repintar).
5. Borrar `Alpine_grass_01/02/03.mat` si nadie los usa.
6. Guardar `Main`, cerrar Unity y actualizar `PROGRESO_ISLAND_EXTENSION.md`. Sin commit ni build.

## 3. Huellas `sha256` (no deben cambiar)