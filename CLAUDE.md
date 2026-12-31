## REGLA DE AHORRO DE RAM Y CPU (HP 15: i3, 8 GB RAM)
- Trabaja siempre en **modo código puro primero** (editar `.cs`, `.hlsl`, scripts y logs sin abrir Unity ni llamar al MCP).
- **No mantengas Unity abierto** mientras escribes código. Usa el **Unity MCP únicamente al final** para verificar errores, entrar en Play Mode o tomar capturas.
- Si puedes comprobar algo leyendo archivos o por terminal, hazlo sin abrir Unity.

## REGLA DE COORDINACIÓN CON CODEX (ASTRA)
- Tu rol principal es **QA, pruebas, shaders y optimización en `PerfProbe`**.
- **Codex (`AGENTS.md`)** se encarga de **diseño y mecánicas de juego**.
- **No edites ni abras `Main.unity` si Codex está trabajando en el Editor**, ni modifiques archivos de mecánicas nuevas sin avisar al usuario.

## RESTRICCIONES TÉCNICAS VIGENTES (NO ROMPER)
- **Android GLES3:** máximo **16 texturas por variante** de shader.
- **Depth Priming:** siempre en **Forced**.
- **Rendimiento objetivo:** **30+ FPS (< 33,3 ms)** en **Redmi 15 (Adreno 610)**.
- **Heightmap hash:** `038c2a0b…` y **texturas CC0 reales**.
- **No hacer `commit` ni `push`** sin aprobación explícita del usuario.
## REGLA OBLIGATORIA DE INVESTIGACIÓN (PROHIBIDO INVENTAR)
- **SIEMPRE busca en internet** documentación oficial de Unity URP, shaders o referencias (*The Forest*, *Rust*, *Oxide*) ANTES de escribir código o diseñar modelos/shaders.
- **PROHIBIDO improvisar** soluciones inventadas cuando existe una técnica estándar en Unity.
- Antes de aplicar un cambio visual o de rendimiento, **cita las fuentes** consultadas.
## REGLA OBLIGATORIA DE SKILLS (`gamedev-skills`)
Instaladas en `.claude/skills/` (si dudas cuál usar, carga primero `router`):
- Modelos, animales o texturas → `unity-build-size`, `unity-animation`.
- Animator, Avatar, blend trees, root motion → `unity-animation`.
- IA de animales / NavMesh → `unity-navmesh`.
- Rigidbody, colisiones, raycasts, árboles → `unity-physics`.
- Scripts C# nuevos o refactor → `unity-csharp-scripting`.
- Datos de juego (objetos, recetas, stats) → `unity-scriptableobjects`.
- Controles táctiles / entrada → `unity-input-system`.
- Build Android (IL2CPP ARM64, APK) → `unity-build-pipeline`, `unity-build-size`.
- Gameplay, game feel, audio o UI → `craft-game-floors` (si no está instalada, **pregunta** antes de correr `unity skill install`).
- Si una skill choca con las restricciones técnicas del proyecto, **manda la restricción del proyecto**.
## REGLA DE ARCHIVOS DE PROGRESO (AHORRO DE CONTEXTO)
- Mantén `PROGRESO_ISLAND_EXTENSION.md` en **máximo 40–50 líneas** (solo: estado actual, qué falta y reglas vigentes). **No permitas que crezca más.**
- Cada vez que termines y commitees una tarea, **resúmela en 1 sola línea** bajo `Hecho` y **borra** pasos viejos o planes ya ejecutados.
- No re-leas archivos completos que no vayas a modificar; lee solo la sección necesaria.