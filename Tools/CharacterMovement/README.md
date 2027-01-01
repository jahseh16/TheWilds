# Prueba de personajes Humanoid

Abrir `Assets/Scenes/CharacterMovementTest.unity` y entrar en Play Mode. También puede prepararse desde el menú `Wilds/Personajes/Preparar prueba de movimiento`. La herramienta crea una escena adicional y conserva la escena abierta y sus cambios sin guardar.

La escena permite seleccionar Ch42, Ch02, Ch10, Parasite o ZombieGirl. Solo uno está activo. El segundo selector ofrece los 28 clips nuevos y el modo de movimiento. Los controles son WASD o flechas, Shift para correr, Ctrl para agacharse, Espacio para saltar, Tab para cambiar personaje y Escape para volver a movimiento. Hay botones táctiles para desplazarse, alternar carrera y agachado, saltar y volver al punto inicial.

`PlayerHumanoid.controller` y `CannibalHumanoid.controller` están en `Assets/Animations/Controllers`. Ambos incluyen estados de inspección para los 28 clips. La locomoción del jugador usa Demo Idle/Walk/Run y la de enemigos Zombie Idle/Walking/Running. Se utiliza CharacterController y root motion desactivado. Los umbrales iniciales son 2,6 m/s al caminar y 5,6 m/s al correr, pendientes de ajustar visualmente para evitar deslizamiento de pies.

Los prefabs de visualización están en `Assets/Prefabs/Characters`. Normalizan la altura a 1,75 m y usan dos influencias de huesos por vértice. Ch42 es el personaje activo del jugador. Su prefab utiliza las seis mallas del modelo nuevo. Los otros cuatro personajes y los 28 clips permanecen sin modificación.

La escena de prueba no se añade automáticamente a Build Settings. No incluye IA de combate ni navegación. Las animaciones de espada se ofrecen para inspección y como ataque provisional, y Being Carried corresponde al personaje transportado. Faltan clips específicos de puñetazo, recogida, portador, apuntado, disparo y recarga. Los parámetros compatibles de esas acciones se conservan, sin reutilizar las animaciones antiguas.

## Limpieza aprobada

La lista previa de 43 assets y sus referencias está en `LEGACY_CHARACTER_REVIEW.md` y `legacy-audit.json`. El usuario aprobó expresamente migrar Player y NetworkPlayer y después eliminar esa lista y sus metadatos. `LegacyCharacterMigration.Migrate()` conserva la raíz del jugador, la raíz y GUID del prefab de red y sus componentes. Sustituye el modelo visual, reasigna Animator y reconstruye la información de transiciones de NetworkAnimator. Antes del borrado comprueba las dependencias de escena y prefab.

Las herramientas históricas de generación redirigen a los prefabs y controladores nuevos, para que no reconstruyan el personaje retirado. La parte de fauna de Phase4Fauna se conserva.

## Verificación

`verify_playmode.cs` se ejecuta mediante Unity Pipeline, con `unity command script eval --file Tools/CharacterMovement/verify_playmode.cs`, en Play Mode de la escena de prueba. Revisa los 28 estados en los cinco avatares y muestrea dos instantes de cada combinación. También prueba movimiento táctil, salto y aterrizaje, ambos selectores y regreso a locomoción. Guarda el resultado en `playmode-result.txt`.

Estas pruebas no sustituyen la revisión visual de root motion, pies, escalas y contactos, ni una sesión multijugador entre dispositivos. No se mide rendimiento del Redmi ni se genera APK.

## Sustitución del militar

El modelo militar fue sustituido por `Ch42_nonPBR.fbx`, suministrado en `TOLLS/nuevo-perzonaje`. El nuevo avatar está en `Assets/Characters/Player/Ch42` y su prefab en `Assets/Prefabs/Characters/Ch42.prefab`. Los materiales usan URP Lit y las texturas extraídas se importan a un máximo de 1024. La carpeta y el prefab de Survivalist se retiran después de comprobar que Main, NetworkPlayer y la prueba ya no dependen de ellos. No se cambia ninguno de los dos controladores ni de los 28 clips.
