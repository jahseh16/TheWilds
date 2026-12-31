# TheWildsUnity · De la primera rama al primer campamento

**Documento de diseño para aprobación · 30 de diciembre de 2026**  
Proyecto Unity 6000.3.29f1, URP 17.3, Android GLES3. Primera entrega propuesta para un jugador. Sin implementación todavía.

## 1. Experiencia que queremos probar

Al llegar a la orilla, el jugador marca dónde pasará la noche. Recoge dos palos, corta un arbusto y vuelve a la silueta de una fogata. Ve aparecer la madera que entrega. Todavía faltan hojas. Tras reunirlas, enciende el fuego y marca un refugio. Desde allí puede salir a buscar piedra, fabricar un hacha y traer al hombro la madera de su primera cabaña.

**Decisión principal.** El campamento empieza con una intención visible en el mundo. La mochila sirve para fabricar objetos portátiles. Los planos sirven para construir en el lugar elegido. El progreso persiste entre viajes.

Estudiamos el primer *The Forest* de Endnight, versión de PC, como referencia de interacción. TheWilds tendrá modelos, iconos, composición de pantalla, nombres y balance propios. Las secciones de referencia describen lo que documentan guías y wikis. Las cifras de diseño, la distribución de recursos y la arquitectura siguientes son propuestas para TheWilds. No tenemos acceso a la implementación interna de Endnight.

## 2. Cómo funciona la referencia

### 2.1 Del libro a la obra

1. En PC, B abre la guía de supervivencia. Se elige una categoría y una estructura. La selección devuelve al mundo con una previsualización. R permite girarla y las piezas compatibles, como paredes, pueden conectarse. Hay estructuras prefijadas y otras cuyo trazado determina el coste. [Gamepressure, construcción](https://www.gamepressure.com/forest/introduction/z1651e) · [Corrosion Hour, guía inicial](https://www.corrosionhour.com/the-forest-beginners-guide/)
2. La silueta indica la posición antes de fijarla. Hay testimonios de blanco para una posición permitida y rojo para una inválida. Es evidencia comunitaria antigua. No se pudo confirmar un ángulo de giro universal, una pendiente máxima ni un algoritmo de ajuste al terreno. [Discusión de jugadores sobre colocación](https://steamcommunity.com/app/242760/discussions/0/613948093881769764/)
3. Tras confirmar queda un plano pendiente. Apuntar a la obra muestra los materiales que requiere. El HUD también agrega lo pendiente de varios proyectos. El jugador acerca recursos y usa la acción de construcción, E en PC, para aportarlos hasta completar la estructura. C permite cancelar el plano. No se presupone un porcentaje de reembolso ni que cada unidad active una malla independiente. [Controles de PC](https://tutorialtactic.com/blog/the-forest-shortcuts/) · [Guía de construcción](https://www.gamepressure.com/forest/introduction/z1651e)
4. Una estructura terminada habilita su uso. Por ejemplo, la fogata aporta calor, luz y cocina al encenderla. El refugio temporal permite guardar y se consume tras dormir una vez. La cabaña pequeña admite usos sucesivos. [Guía comunitaria de estructuras, sección II](https://steamcommunity.com/sharedfiles/filedetails/?id=2157165645)

| Estructura de referencia | Coste documentado | Matiz |
|---|---|---|
| Basic Fire | 2 palos y 7 hojas | La wiki japonesa indica 6 hojas. |
| Fire Pit | 4 palos, 7 hojas y 7 piedras | Es una estructura distinta de la fogata simple. |
| Temporary Shelter | 14 palos y 26 hojas | Guardar y dormir son acciones distintas. |
| Hunting Shelter | 7 palos, 6 piedras y 7 troncos | Alternativa permanente. |
| Small Cabin | 13 troncos | La cabaña grande tiene otra escala y costes variables. |
| Stick Fence | Palos según longitud | Una cerca de palos difiere de una pared de troncos. |

Las cifras de la tabla siguen la [guía comunitaria de Steam](https://steamcommunity.com/sharedfiles/filedetails/?id=2157165645). La [wiki japonesa de recetas](https://wikiwiki.jp/tfwiki/%E3%83%AC%E3%82%B7%E3%83%94) coincide en refugio y cabaña, pero también difiere en el brasero. No se verificó una tabla oficial por versión. Los contadores de ejemplo del encargo se tratan como ejemplos de interfaz.

### 2.2 Tala, transporte y recogida

| Fuente en el mundo | Comportamiento documentado | Grado de certeza |
|---|---|---|
| Árbol adulto | Se corta con golpes de hacha. Al caer produce troncos separados y queda un tocón. El jugador transporta hasta dos troncos al hombro fuera de la mochila. Puede dejarlos en el suelo o llevarlos a una obra. | [Gamepressure](https://www.gamepressure.com/forest/crafting-resources/ze651b) indica 2–5 según tamaño. [Jugadores en Steam](https://steamcommunity.com/app/242760/discussions/0/3394037847186072058/) citan 3–5. Evitar prometer una cantidad fija. |
| Árbol pequeño y arbusto | Cortar vegetación pequeña proporciona palos y recoge hojas automáticamente. También hay hojas que se pueden atrapar al caer. | [The Forest Map, materiales](https://theforestmap.com/crafting/materials/) y [Gamepressure](https://www.gamepressure.com/forest/crafting-resources/ze651b). No se verificó una entrega fija de hojas por adulto. |
| Savia | Se obtiene de árboles y de un recolector instalado en ellos. Sirve para mejoras y reparaciones. | [The Forest Map](https://theforestmap.com/crafting/materials/) y [Gamepressure](https://www.gamepressure.com/forest/crafting-resources/ze651b). Esta última guía cita 2–3 al talar. No se confirmó una probabilidad de savia por arbusto. |
| Suelo | Se recogen palos y rocas sueltas. La piedra de construcción se puede combinar con palo y cuerda para crear el hacha. Capacidad base documentada de cinco rocas. | [Recursos](https://www.gamepressure.com/forest/crafting-resources/ze651b) · [Roca y usos](https://theforestmap.com/crafting/materials/rock/). No hay evidencia pública suficiente sobre su distribución algorítmica o uso de instancing. |

### 2.3 Lona y necesidades

El inventario se abre con I. En PC, el clic secundario aporta materiales al centro en cualquier orden. El engranaje permite consultar combinaciones y requisitos. Completar la mezcla permite fabricar una unidad. La construcción de refugios y fogatas se hace desde la guía. [Gamepressure, fabricación](https://www.gamepressure.com/forest/crafting-items/z0651d) · [Corrosion Hour](https://www.corrosionhour.com/the-forest-beginners-guide/)

La lanza débil requiere dos palos. El hacha fabricada requiere palo, roca y cuerda. La cuerda puede obtenerse de siete telas. Las hojas alimentan el fuego y la savia sirve para mejoras. La supervivencia de referencia distingue salud, hambre, sed, resistencia y energía, además de protección. [Recetario](https://guided.news/en/guides/the-forest-crafting-recipes-guide/) · [Lanza](https://pindrop.gg/the-forest/crafting/weak-spear) · [Materiales](https://theforestmap.com/crafting/materials/) · [Indicadores](https://www.corrosionhour.com/the-forest-beginners-guide/)

## 3. Diseño propuesto para TheWilds

### 3.1 Controles y colocación

- **Construir** abre un catálogo horizontal de campamento y defensas. Cada tarjeta muestra silueta, función, coste total y existencias. Se puede elegir una receta con la mochila vacía. El pulgar izquierdo conserva el desplazamiento y el derecho dirige la vista.
- **Apuntar** sitúa la pieza a 2–4 m. Si el rayo de cámara no toca suelo dentro del alcance, se proyecta delante del jugador y se comprueba el terreno debajo. Fuera de ambas islas se invalida. Al colocar se vuelve a validar desde la posición actual.
- **Girar** avanza 15° por toque, con giro continuo al mantener. La orientación elegida se conserva al mover la cámara. Para muros, acercar el extremo a menos de 35 cm de un anclaje compatible propone una unión. Soltarla al superar 50 cm evita vibraciones. Un botón permite ignorar el ajuste.
- **Apoyo** comprueba centro, esquinas y desnivel. Mantener verticales cabañas y postes. Probar pendientes máximas de 12° para fuego y 18° para refugio, con desniveles máximos de 15 y 35 cm respectivamente. El muro toma altura en ambos extremos. Rechazar agua, obstáculos, parcelas reservadas y piezas que tapen una puerta. Usar la superficie real de río y mar al validar orillas.
- **Vista previa** usa una malla simplificada sin colisión, luz, partículas ni sombra. Mostrar contorno claro y marca de aceptación, o contorno rojizo con motivo concreto, por ejemplo «Una esquina queda sobre el agua». Si el material actual resulta caro, probar solo aristas. No modificar shaders en esta fase.
- **Marcar** reserva el espacio y crea la obra sin gastar recursos. **Volver** antes de marcar descarta únicamente la vista previa. Un plano pendiente permite cruzarlo, pero bloquea otras obras incompatibles.

### 3.2 Una entrega, un cambio visible

| Estado | Acción y resultado |
|---|---|
| Vista previa | Mover, girar, fijar o salir. No se guarda ni cobra. |
| Plano marcado | Apuntar desde un máximo de 2,6 m muestra entregado/requerido por material. Solo la obra enfocada despliega contadores. |
| Obra parcial | Tocar **Aportar** entrega una unidad. Mantener tras 0,35 s repite cada 0,20 s mientras siga el mismo objetivo. Priorizar tronco al hombro, después el material seleccionado. Soltar, salir de alcance o cambiar de objetivo detiene el aporte. |
| Última entrega | Validar espacio final, materiales y jugador fuera del volumen sólido. Si está ocupado, conservar el último recurso y avisar. Si está libre, descontar, registrar finalización una vez y activar malla, colisión e interacción definitiva. |
| Cancelación | Mantener **Desmontar plano** y confirmar si hay aportes. Devolver lo entregado hasta la capacidad disponible. Registrar excedentes y troncos en el suelo al lado de la obra. Una obra terminada tendrá otra acción de desmontaje, fuera del primer alcance. |

**Ejemplo de refugio.** Al marcar aparecen «Palos 0/8 · Hojas 0/12». Tras cinco entregas de madera y tres de follaje se ve el armazón parcial y «Palos 5/8 · Hojas 3/12». Quedan tres palos y nueve hojas. Al alejarse se conserva el avance. En la cabaña se podrá ver «Troncos 7/12». Un resumen opcional suma faltantes de las obras fijadas al HUD.

Cada aporte actualiza el contador y produce un golpe breve de audio. La geometría cambia por grupos predefinidos de postes, travesaños y cubierta. Las hojas pueden entregarse antes que los postes y aparecer como un atado hasta que tengan soporte. La transición final conserva posición, escala y orientación. La fogata completa comienza apagada.

### 3.3 Recursos y economía inicial

Todos los valores siguientes son hipótesis de balance. Se puede iniciar sin herramientas. El campamento debe ser viable en las dos islas.

| Recurso | Acción | Resultado propuesto |
|---|---|---|
| Ramas y rocas visibles | Tocar **Recoger** | Una unidad por toque. Capacidad inicial de 10 palos y 5 piedras. |
| Arbusto de hoja ancha | Arrancar a mano una vez | 1 palo y 3 hojas. Sin savia. |
| Brote leñoso | Dos acciones a mano o un golpe de hacha | 2 palos y 2 hojas. En coníferas, 25 % de obtener 1 savia. |
| Árbol adulto | 4–7 impactos válidos con hacha según tamaño | 3–5 troncos al aterrizar, 1 savia y 2 hojas al desprenderse la copa. |
| Follaje y savia | Recogida automática al cortar | Límites iniciales de 40 hojas y 10 savias. El excedente queda recogible agrupado. |

**Transporte.** Dos huecos visibles al hombro. Con carga se puede andar, soltar un tronco o aportarlo. Se bloquean ataque y carrera hasta liberar ambos huecos. Recordar la herramienta equipada. Al soltar, buscar apoyo delante sin atravesar paredes. Si falta espacio, conservar la carga. Un árbol talado solo genera su recompensa una vez, aunque se guarde durante la caída.

**Distribución.** Usar celdas de 16 m con semilla estable por mundo, isla, celda y candidato. Favorecer palos en bordes de bosque y piedras en grava y márgenes secos. Rechazar agua, pendientes pronunciadas y solapamientos. Distinguir las piedras recogibles por tamaño y silueta de las rocas decorativas. Verificar en cada inicio una ruta transitable con al menos 6 palos, 2 piedras y 10 arbustos a 40 m. Reservar recursos de inicio si la generación no cumple. En la primera versión, guardar lo recogido sin regeneración automática.

**Botón contextual.** Reutilizar el botón de recogida. Mostrar «Aportar tronco», «Recoger palo» o «Encender» con el objetivo resaltado. Priorizar un objetivo visible bajo la mira y después cercanía. Comprobar distancia, línea de visión y capacidad de nuevo al tocar. En caso de empate, mantener el objetivo anterior hasta salir del margen. Si se llena el inventario, el objeto permanece donde estaba.

### 3.4 Lona táctil y recetas

La mochila abre una superficie propia con inventario por categorías, zona central de mezcla y resultado a la derecha. Tocar una pila añade una unidad, tocar en el centro la retira. Mantener repite. Arrastrar es opcional. Las recetas compatibles muestran silueta y faltantes. **Fabricar** se activa solo para una combinación exacta, con espacio para el resultado después del consumo. Cerrar libera la selección. Un toque sobre la interfaz nunca se propaga al ataque o a la cámara.

| Orden | Elemento de TheWilds | Coste propuesto | Dónde y para qué |
|---|---|---|---|
| 1 | Lanza simple | 2 palos | Lona. Defensa de corto alcance. |
| 2 | Cordel vegetal | 4 hojas fibrosas del inventario común de hojas | Lona. Permite empezar sin encontrar tela ni talar árboles. |
| 3 | Hacha de piedra | 1 palo, 1 piedra y 1 cordel | Lona. Desbloquea tala adulta. |
| 4 | Fogata simple | 2 palos y 7 hojas | Plano. Calor, luz y cocción. |
| 5 | Cobertizo de hojas | 8 palos y 12 hojas | Plano. Guardado y descanso reutilizable para móvil. |
| 6 | Cerca de ramas | 4 palos por tramo de 2 m | Plano. Ensaya anclajes y bloqueo físico. |
| 7 | Cabaña compacta | 12 troncos | Plano. Seis viajes con carga completa. |
| 8 | Brasero de piedra | 4 palos, 8 piedras y 7 hojas | Plano. Mayor duración. Obliga a hacer entregas parciales. |
| 9 | Mango reforzado | 1 hacha, 1 savia y 1 cordel | Lona. Conserva la herramienta y reduce su coste de resistencia un 15 %. Una mejora por hacha. |

**Prueba de arranque.** Cuatro arbustos manuales dan 4 palos y 12 hojas. Con una piedra suelta alcanzan para cordel, hacha y fogata. Quedan un palo y una hoja. Esta ruta evita exigir savia procedente de árboles que solo se pueden talar con el hacha.

### 3.5 Primera noche

Primero probar fuego y descanso sin penalizaciones de hambre o sed. El jugador comienza con un encendedor reutilizable. Una fogata encendida dura inicialmente 120 segundos, una hoja añade 15 segundos hasta un máximo de 180. Al agotarse queda apagada. El primer encendido marca un hito y permite continuar jugando.

Después añadir resistencia de 0 a 100, gasto al correr y talar, recuperación en reposo y coste menor con el mango mejorado. Incorporar hambre y sed cuando existan comida y agua accesibles. Probar una ración inicial, carne cruda cocinable y un recipiente reutilizable para hervir agua de río. Mostrar avisos antes de aplicar daño. Dormir avanza el reloj y consume necesidades, con confirmación si hay riesgo. Guardar no consume tiempo. Evitar un segundo sistema de salud paralelo al existente.

## 4. Integración con el proyecto actual

| Componente observado | Consecuencia para el diseño |
|---|---|
| [BuildSystem](Assets/Scripts/Runtime/BuildSystem.cs) comprueba inventario durante la vista previa, clona el prefab, elimina componentes y cobra todo al confirmar. | Conservar la entrada del menú. Separar validez espacial, creación de obra y aportes. Preparar una vista ligera reutilizable. |
| [Inventory](Assets/Scripts/Runtime/Inventory.cs) solo distingue Log y Stone. Cualquier tipo diferente de Log termina sumando piedras. | Migrar antes de añadir tipos. Conservar los identificadores existentes y adaptar lectores antiguos de Logs y Stones. |
| [PlayerActions](Assets/Scripts/Runtime/PlayerActions.cs) busca por proximidad hasta 2,6 m, agrega al inventario y destruye el objeto. | Conservar gestos, prioridad de combate y eventos de animación. Enrutar la recogida al nuevo servicio y consumir cada pulsación una sola vez. |
| [TreeField](Assets/Scripts/Runtime/TreeField.cs) ya administra árboles por zonas, daño, caída y colisiones cercanas. Los arbustos y brotes sin nearPrefab quedan fuera de esa activación. | Reutilizar la caída adulta. Añadir selección de brotes por índice estable, sin crear miles de colisionadores. Reemplazar la emisión de troncos en Landed sin duplicarla. |
| [CoverField](Assets/Scripts/Runtime/CoverField.cs) dibuja cobertura decorativa por lotes. | Compartir técnicas de visibilidad. Mantener separados IDs de recursos y decoración. |
| [TouchUI](Assets/Scripts/Runtime/TouchUI.cs), [InputBridge](Assets/Scripts/Runtime/InputBridge.cs) y [NetworkPlayer](Assets/Scripts/Runtime/Net/NetworkPlayer.cs) conectan entrada y jugador local. | Mantener Input System 1.20.1. Separar exploración, colocación y lona. Atar las acciones al jugador local al reaparecer. |
| [GameLoop](Assets/Scripts/Runtime/GameLoop.cs) y [GameAudio](Assets/Scripts/Runtime/GameAudio.cs) escuchan Placed. La fogata dispara la victoria por nombre. | Distinguir plano marcado, obra completada y fuego encendido. Reservar Placed para finalización durante la migración. Sustituir el final por un hito basado en ID. |

### 4.1 Arquitectura propuesta bajo Assets/Scripts/Gameplay/

Los nombres indican responsabilidades futuras. Esta entrega no crea scripts ni carpetas.

| Área | Componentes | Responsabilidad |
|---|---|---|
| Definitions | ItemDefinition, RecipeDefinition, BlueprintDefinition, HarvestProfile, ResourceSpawnProfile | ScriptableObjects para ID estable, iconos, capacidades, costes, productos, anclajes, etapas visuales, herramientas, rendimiento y distribución. |
| Core | InventoryState, CarryState, ItemTransaction, RecipeMatcher | C# puro. Cantidades, hombros, operaciones indivisibles y recetas independientes del orden. |
| Building | BuildSiteState, BuildService, PlacementRules | C# puro. Reservas, progreso por material, cancelación y finalización única. Recibir muestras del terreno ya calculadas. |
| World | ResourceGrid, HarvestService, DropLedger | Posiciones y estados por celda, daño, recompensa única y restos pendientes de representar. |
| Survival | CampfireState, SurvivalState, SurvivalClock | Combustible, descanso y necesidades mediante tiempo transcurrido. |
| Integration | TerrainPlacementProbe, InteractionResolver, TreeHarvestAdapter, GameplayBootstrap | Puente con Unity, física, árbol existente y jugador local. |
| Presentation | BlueprintViewPool, ResourceRenderer, ShoulderView, CraftMatPresenter, BuildHudPresenter | Representación visual reutilizable y actualización por cambios. |
| Persistence | WorldSnapshot, SaveMigration | Versión de datos, semilla, inventario, carga, obras parciales, estructuras, combustible, árboles y recursos consumidos. |

Los [ScriptableObjects](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/ScriptableObject.html) contienen definiciones compartidas. Una partida guarda identificadores y cantidades en registros independientes. Dos planos de la misma cabaña nunca comparten progreso. Crear los assets con Unity al final de una fase autorizada. Antes, probar con datos de ejemplo en memoria.

**Consistencia.** Una sola operación valida origen, destino, cantidades y revisión de la obra. Si algo falla, nada cambia. Después del éxito se notifica a interfaz, sonido y guardado. Al suspender Android, guardar también cargas y recompensas pendientes. Al cargar, reconstruir vistas desde datos y resolver una caída pendiente sin repetir el botín. Validar IDs al cambiar la distribución del mapa. Para cooperativo futuro, la autoridad del servidor aceptará o rechazará cada operación con ID único. No habilitar inventarios compartidos provisionales.

### 4.2 Presupuesto para Adreno 610

- Con 35–40 FPS observados en Build 2, cada frame costaba 25–28,6 ms. El margen frente a 33,3 ms era de 4,7–8,3 ms. Volver a medir la versión actual antes de asignarlo a mecánicas.
- Objetivo inicial de incremento total de hasta 1,5 ms por fotograma en exploración y construcción frente a la misma ruta de control. Validar por separado CPU, GPU, tiempo total y percentil 95. No sumar tiempos de CPU y GPU como si fueran secuenciales.
- Dibujar palos y piedras visibles por celda, malla y material compartido con [RenderMeshInstanced](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Graphics.RenderMeshInstanced.html). Probar radios de 25 m para palos y 35 m para piedras. Descartar celdas fuera de cámara y limitar lotes según la plataforma. El recurso sigue existiendo al salir del radio.
- Mantener como datos los objetos de suelo. Consultar celdas vecinas a 8 Hz para la indicación y revalidar al toque. Para objetos físicos existentes, usar máscaras de capas y [OverlapSphereNonAlloc](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Physics.OverlapSphereNonAlloc.html) con búfer reutilizado. Detectar saturación y consultar por celda si se llena.
- Probar una única vista previa, ocho obras cercanas con detalle y doce troncos con física activa. Usar [ObjectPool](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Pool.ObjectPool_1.html) para vistas, caídas y efectos. Al agotarse el cupo, mantener registros estáticos y priorizar lo interactuable. Evitar Instantiate y Destroy masivos, búsquedas globales por frame y una rutina Update por rama.
- Mantener Depth Priming Forced y un máximo de 16 texturas por variante GLES3. Reutilizar materiales y atlas. Evitar capas transparentes superpuestas, luces por cada plano y sombras de recursos diminutos. Actualizar texto solo cuando cambien datos. Objetivo de 0 B de GC por frame en los bucles estables nuevos.

## 5. Fases y criterios de aprobación

| Fase | Entrega propuesta | Prueba de salida |
|---|---|---|
| 0 · Actual | Investigación y diseño | Aprobar alcance, costes y reglas. No se inicia programación todavía. |
| 1 · Datos y reglas | Inventario, hombros, recetas y estados de obra en C# puro | Probar receta en distinto orden, capacidad, falta de recursos, dos obras independientes, último aporte repetido y cancelación sin duplicados. |
| 2 · Primera fogata | Ramas, piedras, arbustos, botón contextual, plano y encendido | Desde inventario vacío, colocar, dejar una obra parcial, alejarse, regresar, terminar y encender sin activar victoria al marcar. |
| 3 · Lona y madera | Cordel, hacha, lanza, tala, dos troncos al hombro | Recorrer la ruta de arranque. El tercer tronco queda en el suelo. Cada árbol genera una sola recompensa. |
| 4 · Campamento persistente | Cobertizo, cerca, cabaña y guardado | Construir junto al agua y en pendientes. Reanudar tras suspender Android con una obra parcial, dos troncos y un fuego encendido. |
| 5 · Supervivencia y rendimiento | Descanso, comida, agua, brasero y mejora de herramienta | Completar una noche. Comparar en el Redmi entrada, bosque denso, orilla y campamento con varias obras. Presupuesto de 30+ FPS y p95 inferior a 33,3 ms en pruebas sostenidas. |

Cada fase empieza en archivos y terminal. Unity y MCP se reservan para verificaciones finales imprescindibles. Coordinar con Claude la validación en dispositivo, las pruebas gráficas y PerfProbe. Main.unity, shaders y PerfProbe requieren autorización explícita antes de editarse. Sin build, commit ni push sin aprobación.

## 6. Decisiones para aprobar

1. Empezar con un jugador y guardar las operaciones de forma que admitan autoridad de servidor más adelante.
2. Permitir marcar gratis y recuperar todos los materiales de planos incompletos.
3. Usar cordel vegetal, capacidad de dos troncos y cobertizo reutilizable. Dejar las cifras de balance editables.
4. Mantener la partida después de encender la primera fogata y aplazar hambre y sed hasta disponer de fuentes de alimento y agua.
5. Aprobar como primer incremento las fases 1 y 2. Reservar el resto para revisar el resultado jugable.
