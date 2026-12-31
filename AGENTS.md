# TheWildsUnity — Reglas obligatorias para Codex

Estas reglas se aplican a todas las sesiones de Codex en este proyecto.

## 1. Ahorro de RAM y CPU (i3, 8 GB de RAM)

- Trabaja siempre en modo código puro primero. Diseña las mecánicas y edita archivos `.cs`, `.hlsl` y otros scripts autorizados sin abrir el Editor ni invocar Unity MCP.
- No mantengas Unity abierto mientras escribes código. Evita llamadas MCP innecesarias.
- Si puedes verificar algo leyendo archivos o desde la terminal, hazlo sin abrir Unity.
- Usa Unity MCP únicamente al final de la tarea y solo cuando sea necesario para verificar errores, actualizar la escena, entrar en Play Mode o tomar capturas. Si abriste el Editor para esas comprobaciones, ciérralo al terminar.

## 2. Coordinación con Claude

- Codex se encarga principalmente del diseño y las mecánicas de juego.
- Claude se encarga de las pruebas, los shaders y la optimización en `PerfProbe`.
- No edites `Main.unity`, archivos de shaders ni archivos de `PerfProbe` salvo que el usuario lo pida explícitamente.

## 3. Presupuesto del proyecto y control de versiones

- Mantén la compatibilidad con Android OpenGL ES 3 (GLES3), con un máximo de 16 texturas por variante de shader.
- Mantén Depth Priming en `Forced`.
- Mantén 30 FPS o más en el Redmi 15 (Adreno 610), con un presupuesto de 33,3 ms por fotograma.
- No hagas `commit` ni `push` sin la aprobación del usuario.
