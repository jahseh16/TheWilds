When building gameplay, feel, audio, shell, or live features, load the `craft-game-floors` skill; if it isn't installed, ask the user whether to run `unity skill install <client>` (ask: never run it without a yes).

## REGLA OBLIGATORIA DE INVESTIGACIÓN (PROHIBIDO INVENTAR)
- **SIEMPRE busca en internet (WebSearch / WebFetch)** documentación oficial de Unity URP, shaders, o referencias de juegos como *The Forest* / *Rust* / *Oxide* ANTES de escribir código o diseñar modelos/shaders.
- **PROHIBIDO improvisar** geometría procedural fea, sombras parpadeantes o soluciones inventadas cuando existe una técnica estándar en Unity.
- Antes de aplicar cualquier cambio visual o de rendimiento, **cita las fuentes o documentación web que consultaste** para justificar la solución.

## REGLA OBLIGATORIA DE SKILLS DE GAMEDEV (`gamedev-skills`)
Instaladas en `.claude/skills/` desde `gamedev-skills/awesome-gamedev-agent-skills` (versión fijada en `skills-lock.json`; actualizar con `npx skills update`).
- **SIEMPRE carga y aplica la skill que corresponda ANTES de empezar** (si dudas cuál, carga primero `router`):
  - Importar modelos, personajes, animales o texturas → `unity-build-size` (compresión, tamaño del APK) y `unity-animation` (rig, import de clips).
  - Configurar Animator, Avatar Humanoid/Generic, blend trees, root motion, retargeting → `unity-animation`.
  - IA de animales, patrullas, huida/persecución, NavMesh → `unity-navmesh`.
  - Rigidbody, colisiones, raycasts, CharacterController, árboles que caen → `unity-physics`.
  - Cualquier script C# nuevo o refactor (ciclo de vida, GC, pooling, eventos) → `unity-csharp-scripting`.
  - Datos de juego (objetos, recetas, stats de animales) → `unity-scriptableobjects`.
  - Controles táctiles / entrada → `unity-input-system`.
  - Compilar para Android (IL2CPP ARM64, APK) → `unity-build-pipeline` y `unity-build-size`.
- Las skills **no sustituyen** la regla de investigación: se combinan con la documentación oficial de Unity y se citan como fuente.
- Si una skill choca con una restricción del proyecto (Depth Priming forzado, hash del heightmap `038c2a0b…`, texturas CC0 reales, rendimiento en Adreno 610), **manda la restricción del proyecto** y se avisa al usuario.
## REGLA DE ARCHIVOS DE PROGRESO (AHORRO DE CONTEXTO)
- Mantén `PROGRESO_ISLAND_EXTENSION.md` en **máximo 40–50 líneas** (solo: estado actual, qué falta y reglas vigentes).
- Cada vez que termines una tarea y quede commiteada, **resúmela en 1 sola línea** bajo `Hecho` y **borra** los pasos viejos o planes ya ejecutados.
- No re-leas archivos completos que no vayas a modificar; lee solo la sección necesaria.