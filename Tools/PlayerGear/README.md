# Equipo del jugador

El encendedor está en la mochila desde el inicio. El botón izquierdo sobre el joystick o la tecla L lo saca y lo guarda. El botón contiguo alterna la postura igual que C. La lona equipa automáticamente el arma fabricada. Las cuatro casillas inferiores de la mochila permiten cambiar de arma y volver a tocar la seleccionada para guardarla.

La antorcha requiere un palo, tres hojas y un cordel. Equiparla con el encendedor activo o sacar el encendedor con la antorcha en mano inicia la combustión. El encendedor se puede guardar después. La antorcha se apaga al guardarla, nadar, morir o cargar troncos. Conserva su tiempo restante al guardarla y se consume al agotarse. El valor inicial de 180 s se divide en tres tramos iguales. El sistema reutiliza los tres prefabs humanos. El modelo del jefe queda intacto.

## Capturas de Play Mode

| Prueba | Capturas |
| --- | --- |
| Ch42 | [Manos](man-hands.png) · [HUD](man-ui.png) · [Lanza](man-spear.png) |
| Ch02 | [Manos](woman-hands.png) · [HUD](woman-ui.png) · [Lanza](woman-spear.png) · [Agachada](crouch.png) |
| Antorcha | [Limpia](torch-fresh.png) · [Usada](torch-used.png) · [Carbonizada](torch-charred.png) |
| Inventario | [Lona y equipo](pack.png) |

La escena temporal usa los prefabs del juego con PlayerHumanoid, una cámara de prueba e iluminación de revisión. En primera persona CameraRig sigue ocultando el cuerpo y los objetos se colocan respecto a la cámara. Las capturas muestran el agarre en tercera persona. Los FPS que aparecen son del Editor.

## Verificación

- Unity 6000.3.29f1 y 20 grupos de pruebas con `bash Assets/Scripts/Gameplay/Tests~/run.sh`.
- Los archivos C# de esta carpeta son fragmentos para Unity Pipeline fuera de Assets. En Play Mode en la escena temporal de `TorchVisualSetup.BeginReview`, ejecutar `review.cs` con Ch42 o sustituir Ch42 por Ch02 en una copia temporal. Ejecutar por separado `open.cs`, `craft.cs` y `lighter.cs`, anteponiendo a cada uno el contenido de `tap.cs`. Dejar que el Canvas se actualice entre llamadas. Los raycasts verifican el primer objeto alcanzado antes de enviar el clic.
- Se verificaron las dos posturas y los cambios del parámetro Crouch y la cápsula. La prueba de combate usó un caníbal estático en una instancia aislada del director en modo Solo. La lanza a 3 m restó 20 puntos y el hacha a 1,9 m restó 25. La lanza usa el disparador Punch del controlador con extensión del brazo por código.
- En cada fase se comprobó la posición de la llama respecto al FireSocket, cinco partículas y una sola luz activa sin sombras. Se adelantó el consumo para pasar de una fase a otra. El encendedor usa dos partículas. Los jugadores remotos reciben el estado visual sin luces adicionales.
- `markers.cs` monta una prueba separada con los dos TerrainData, las posiciones de árboles y el mapa de agua dulce. Hubo tres modelos por isla. La posición definitiva se calcula una vez al cargar el mapa, según terreno, árboles y colisiones. No hay patrullas fijas. Se buscan claros transitables con dos salidas a 150 m o más del inicio y separación mínima de 95 m.
- Quedan por validar el mapa completo con todos los obstáculos, una sala con dos dispositivos, la cámara en primera persona y el coste en el Redmi. La auditoría estática sigue indicando cuatro referencias anteriores en DefaultVolumeProfile.asset.

## Archivos del proyecto

Los FBX se cargan de `Assets/Resources/Equipment/`. Los materiales y mapas están en `Assets/Art/Weapons/<modelo>/`. Los scripts Blender de esta carpeta regeneran solo el encendedor y los agarres del hacha y la lanza con sus fuentes locales. Los tres elementos decorativos proceden de la salida preparada en `Tools/AssetPreparation/NUVAS_COSAS/ReadyForUnity/Weapons/`.

### Scripts modificados o añadidos

- `Assets/Scripts/Gameplay/Core/CraftingMat.cs`
- `Assets/Scripts/Gameplay/Core/Equipment.cs`
- `Assets/Scripts/Gameplay/Core/InventoryState.cs`
- `Assets/Scripts/Gameplay/Core/Items.cs`
- `Assets/Scripts/Gameplay/Core/StarterRules.cs`
- `Assets/Scripts/Gameplay/Tests~/GameplayTests.cs`
- `Assets/Scripts/Gameplay/World/CraftingPanel.cs`
- `Assets/Scripts/Gameplay/World/HandEffects.cs`
- `Assets/Scripts/Gameplay/World/HandFlame.cs`
- `Assets/Scripts/Gameplay/World/PatrolMarkers.cs`
- `Assets/Scripts/Gameplay/World/SiteIcon.cs`
- `Assets/Scripts/Gameplay/World/SurvivorGrip.cs`
- `Assets/Scripts/Gameplay/World/SurvivorHands.cs`
- `Assets/Scripts/Gameplay/World/TouchUI.Crafting.cs`
- `Assets/Scripts/Runtime/AvatarAnimator.cs`
- `Assets/Scripts/Runtime/Cannibals/CannibalDirector.cs`
- `Assets/Scripts/Runtime/InputBridge.cs`
- `Assets/Scripts/Runtime/Net/NetworkPlayer.cs`
- `Assets/Scripts/Runtime/PlayerActions.cs`
