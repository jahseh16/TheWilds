# NUVAS-COSAS preparadas para Unity

La asignación de uso se corrigió después de esta preparación. Las tres variantes de GiantTorch son para el humano a unos 0,85 m. La antorcha individual CraftTorch es para el caníbal jefe a unos 0,90 m. Las escalas de este informe describen los FBX de preparación. Los prefabs finales y las pruebas se documentan en ../../TorchReview/README.md.

Los ocho originales permanecen en /home/zerotwo/Descargas/TOLLS/NUVAS-COSAS.
Se procesaron con Blender 5.3.1 en background, con dos hilos y prioridad reducida.
No se abrió Unity ni se modificó Main.unity.

## Entrega

ReadyForUnity/Weapons contiene las siete entregas de armas y objetos.
ReadyForUnity/Wildlife/FallowDeer contiene el ciervo.
Cada carpeta contiene FBX, texturas PNG externas, un material URP Lit .mat y sus .meta.
Los .meta remapean el único material del FBX al .mat y configuran las imágenes a 1024 con mipmaps y compresión Android ETC2 explícita.
Al importar posteriormente, copiar cada carpeta completa con sus .meta. Los FBX no incrustan imágenes.
Solo el albedo usa sRGB. Normal y metallic/smoothness usan datos lineales.
Metallic es cero para madera, piedra, hueso y piel. La rugosidad original se convierte a smoothness en el canal A y se limita al intervalo 0,08–0,30.
Los modelos sin mapa de rugosidad usan smoothness 0,18.

| Modelo | Triángulos | Huesos | Texturas 1K | FBX KiB | FBX + PNG MiB |
|---|---:|---:|---:|---:|---:|
| ChiefStaff | 4,200 | 0 | 2 | 170.7 | 1.39 |
| CraftTorch | 3,200 | 0 | 3 | 142.4 | 3.47 |
| GiantTorch | 4,200 | 0 | 3 | 186.4 | 3.89 |
| SimpleSpear | 1,760 | 0 | 1 | 86.9 | 1.15 |
| SkullStaffVariant | 3,200 | 0 | 2 | 135.0 | 1.60 |
| SkullStake | 3,200 | 0 | 2 | 133.7 | 1.45 |
| StoneAxe | 3,206 | 0 | 1 | 136.6 | 1.50 |
| FallowDeer | 9,999 | 25 | 3 | 501.2 | 3.44 |

## Escala y agarres

Se eligieron longitudes nominales para preparar el montaje. Hacha 0,80 m, lanza 1,80 m, antorcha crafteable 0,85 m, antorchas del gigante 1,30 m, estaca 1,50 m, báculo jefe 1,80 m y variante 1,60 m.
La lanza tiene la punta orientada hacia arriba. Hacha y báculo jefe tienen el eje de agarre enderezado.
Los pivotes de los objetos portátiles se sitúan en el agarre. SkullStake conserva sus rocas y usa pivote a nivel del suelo.
SkullStaffVariant conserva su base decorativa del original. Se puede utilizar como objeto ceremonial colocado, separando la base en una futura variante portátil si se necesita.
La colocación final respecto a mano, cámara y animaciones se ajustará al integrar los prefabs.

## Antorchas

GiantTorch.fbx contiene tres variantes reales del original. Cada una es una malla independiente con pivote propio. Comparten una textura y un material por canal entre las tres y suman 4200 triángulos.
Para equipar una variante, usar GiantTorch_01, GiantTorch_02 o GiantTorch_03 y restablecer su posición local al punto de agarre. Las tres se exportan separadas lateralmente para poder revisarlas.
CraftTorch tiene FireSocket y LightSocket. Las tres variantes de GiantTorch tienen sockets equivalentes con sufijos _01, _02 y _03.
Los sockets están presentes en los FBX. No hay luces, partículas ni llama activa incorporadas.
SharedTorchEffect.recipe.json describe el presupuesto inicial del futuro efecto compartido. Es una receta de configuración, todavía no un prefab de Unity.

## Ciervo

FallowDeer conserva la pose de carrera del modelo original. El rig nuevo tiene 25 huesos en total, 24 deformantes. Hay cadenas para torso, cuello, cabeza, hocico, cola y cuatro segmentos por pata.
Cada vértice tiene como máximo tres influencias normalizadas. Las astas se mantienen rígidas respecto a la cabeza.
La animación deformation de 1,5 s y el rig original de 1025 huesos no se exportan. Queda listo para crear animaciones sobre el rig nuevo, no para reproducir la animación original.
La ponderación anatómica se comprobó con una flexión de cabeza y patas. La calidad de deformación bajo movimientos extremos y un ciclo completo de locomoción requiere revisión artística al animarlo.
Sources/FallowDeer.blend contiene el rig editable con las texturas vinculadas a ReadyForUnity.
El .meta propone rig Generic. Todavía no se ha importado ni comprobado en el Editor de Unity.

## Comprobaciones

Los ocho FBX se reimportaron en Blender. Se comprobaron conteos, UV finitas, un único material, imágenes externas presentes y resolución 1024×1024.
Se verificaron los pesos y una deformación evaluada del ciervo, además de los sockets y jerarquías de antorchas.
Delivery.json y verification.json guardan resultados medidos. Los SHA-256 verifican que los originales no cambiaron.
Review/Models.png es una vista de revisión de geometría con color muestreado, no una captura de URP ni una medición de rendimiento.
Quedan pendientes la primera importación en Unity, revisión con iluminación real y perfilado en Redmi 15.
No se hicieron commit, push ni APK.

## Reproducción

process_blender.py recibe el índice 0–7 después de -- y guarda un modelo por proceso. Ejecutar con el Blender instalado usando --background -noaudio --factory-startup --threads 2 --python-exit-code 1 --python y después -- índice.
prepare_unity_files.py genera materiales y metadatos a partir de las plantillas existentes del proyecto.
verify_blender.py reimporta un FBX, comprueba mallas y pesos y escribe verification.json.
finalize.py revisa la entrega y los originales y genera este informe.

Se usaron las técnicas documentadas en [Blender Decimate](https://docs.blender.org/manual/en/5.0/modeling/modifiers/generate/decimate.html), [Blender FBX export](https://docs.blender.org/api/dev/bpy.ops.export_scene.html) y [URP Lit](https://docs.unity3d.com/6000.3/Documentation/Manual/urp/lit-shader.html).
