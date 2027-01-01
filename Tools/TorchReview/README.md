# Revisión de antorchas y crafteo

## Asignación vigente

La antorcha individual del archivo CraftTorch.fbx es para el caníbal jefe. Se usa a una longitud nominal de 0,90 m. Esta asignación sustituye la propuesta anterior de usar GiantTorch_02 a 1,55 m, que el usuario rechazó por tamaño y por pertenecer al humano.
Las tres piezas del archivo GiantTorch.fbx son para el jugador humano, a unos 0,85 m. Fresh, Used y Charred son nombres asignados por su aspecto visual, no nombres de fases animadas del autor. Son tres mallas estáticas con acabados limpio, usado y carbonizado.

## Antorcha del jefe

Assets/Prefabs/Cannibals/Torch.prefab conserva su GUID, objeto raíz y el montaje existente del Cannibal_Leader en mixamorig:LeftHand.
Se retiraron los cilindros Handle y Wrap y se añadió LeaderTorchVisual desde CraftTorch.
Las partículas originales Flames y Sparks, sus materiales Campfire_Flame y Campfire_Spark y la luz con FireFlicker se conservan. Máximo seis partículas por sistema, emisiones 5 y 2,5 por segundo, luz base 3,5 y radio 9 m sin sombras.
Solo se trasladaron las posiciones de esos efectos al nuevo punto de fuego. CannibalTorch.Settle ahora utiliza LightAnchor y mantiene el desplazamiento frontal existente para la luz. Conserva el punto antiguo como fallback para otros prefabs.
Cannibal.SetNight sigue encendiendo de noche y ocultando la antorcha de día o al morir. CannibalDirector decide noche por elevación solar inferior a -4 grados, y los cuerpos remotos usan el mismo prefab y SetNight.
CannibalSetup conserva la antorcha mejorada cuando se vuelve a ejecutar el generador antiguo.

## Prefabs humanos separados

- Assets/Prefabs/Weapons/PlayerTorch_Fresh.prefab utiliza GiantTorch_01.
- Assets/Prefabs/Weapons/PlayerTorch_Used.prefab utiliza GiantTorch_02.
- Assets/Prefabs/Weapons/PlayerTorch_Charred.prefab utiliza GiantTorch_03.

Cada prefab contiene una sola variante, un material compartido y sockets de fuego/luz. No hay luces o partículas activas en estos prefabs y aún no hay lógica para alternar sus estados al consumir combustible. La versión PlayerTorch_Craft creada durante la primera asignación se retiró al corregir la asignación del usuario.

## Crafteo y equipo actuales

El cordel requiere cuatro hojas. El hacha de piedra requiere un palo, una piedra y un cordel. La lanza requiere dos palos. El mango reforzado requiere hacha, savia y cordel.
Las recetas están en StarterRules, la lona usa CraftingMat y CraftingPanel, y el inventario guarda los resultados. InventoryState.CanChop habilita la tala con el hacha. AvatarAnimator puede reproducir el golpe correspondiente.
StoneAxe y SimpleSpear preparados siguen fuera de Assets, en Tools/AssetPreparation/NUVAS_COSAS/ReadyForUnity/Weapons. Todavía no están vinculados a un modelo en la mano, selección de equipo, daño o alcance de la lanza.
No existe ItemId de antorcha, receta, selección en lona, equipamiento ni combustible de antorchas. Los tres prefabs humanos están listos visualmente para una futura integración. No se añadieron recetas nuevas en esta revisión.
PlayerActions.FireOverride es el punto existente donde una herramienta o arma puede atender el botón de golpe. La selección visual y de equipo tendrá que replicarse para los jugadores remotos cuando se implemente.

## Verificación

Unity 6000.3.29f1, URP vigente, Depth Priming Forced y Rendering Layers desactivado. No se editaron shaders, PerfProbe ni Main.unity.
Se capturó el prefab real en una escena temporal ligera de Play Mode para evitar cargar toda la isla. Las imágenes no son capturas de Main.
La prueba de cuerpos locales y remotos ejecuta Appear con isRemote false y true, SetNight día/noche y comprobación de luz y partículas. No sustituye una sesión real de dos dispositivos.
Las 18 agrupaciones de pruebas existentes de Gameplay pasaron. La auditoría general encuentra cuatro referencias de scripts ausentes preexistentes en DefaultVolumeProfile.asset, fuera del alcance de esta tarea.
fire-preservation.json compara la configuración del efecto con el prefab original. Los únicos cambios en los efectos son sus transforms de colocación y la serialización explícita del valor por defecto silent = false.
El SHA-256 de Main.unity se conservó.
No se hicieron commit, push ni APK.
