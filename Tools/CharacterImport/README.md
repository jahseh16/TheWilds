# Importación de personajes y animaciones de TOLLS

El proceso utiliza Unity 6000.3.29f1 en un proyecto temporal con URP instalado. No genera un jugador ni un APK y no cambia escenas del juego.

## Preparación

`prepare.py --source /ruta/TOLLS --staging /tmp/tolls-import-sources` genera un manifiesto con hashes SHA-256 para las 21 animaciones válidas de Ch11, los siete FBX del ZIP Demo y los cinco personajes activos. Los ZIP se leen sin modificar los originales.

Copiar `TollsCharacterImport.cs` a `Assets/Editor/` de un proyecto temporal. El personaje activo del jugador es Ch42. Los archivos históricos del informe original conservan la procedencia de la importación anterior. Ejecutar el Editor con `-batchmode -nographics -executeMethod TollsCharacterImport.Run --jobs /tmp/tolls-import-sources/jobs.json -logFile /tmp/tolls-character-import.log`.

El importador configura Humanoid, selecciona la toma `mixamo.com` de cada Ch11 y crea una copia nativa `.anim`. Omite la toma auxiliar `Take 001`. Cada fuente Ch11 se importa sin materiales, se procesa y se elimina del proyecto temporal. Nunca se copia al proyecto del juego.

Se conserva el root motion original. Las animaciones cíclicas se marcan con Loop Time. `Male_Crouch_Pose` es una pose de un fotograma. Los siete clips Demo llevan el prefijo `Demo_` para conservar ambas variantes de caminar, correr y saltar. `Being_Carried` corresponde a la persona transportada. No incluye las animaciones del portador.

Los cinco modelos se importan como Humanoid sin sus tomas auxiliares. Se extraen las texturas incrustadas y se crean materiales URP Lit con el mapa de color. Las texturas externas se limitan a 1024 en la importación y usan compresión. Las fuentes originales en Descargas conservan sus datos de origen. En las copias del juego, `externalize.py` retira únicamente las imágenes incrustadas después de verificar por SHA-256 que existen copias externas idénticas. Preserva los demás registros FBX. Después se ejecuta `TollsCharacterImport.Validate` en el proyecto temporal para reimportar y comprobar avatares, materiales externos y retargeting.

## Verificación

El importador exige avatares válidos Humanoid, clips Humanoid con duración positiva y ninguna dependencia externa para cada `.anim`. Después elimina todas las fuentes temporales de animación y muestrea cada clip al 25 % y al 75 % sobre cada uno de los cinco avatares mediante Playables, comprobando que el hueso de la mano tenga coordenadas finitas. Estas comprobaciones no sustituyen una revisión visual de pies, manos, root motion o sincronización de personajes.

Solo se transfieren `Assets/Animations/` y `Assets/Characters/`, con sus `.meta`, al juego. El informe de procedencia y resultados se conserva junto a este documento. Los scripts de importación permanecen fuera de `Assets/` para evitar ejecutarlos al trabajar normalmente en el proyecto.

Los originales válidos de Descargas se conservan. El único archivo de origen que se elimina por instrucción del usuario es `Ch11_nonPBR@Being Carried.fbx`, después de confirmar que tiene cero bytes.

## Resultado de esta importación

28 clips Humanoid independientes, cinco avatares Humanoid válidos y 140 combinaciones clip/personaje comprobadas al 25 % y 75 %. Las geometrías de los cinco modelos conservan las mismas firmas de vértices, índices, normales y UV, así como sus cantidades de huesos y deformadores de piel. No quedan imágenes incrustadas en los cinco FBX del juego. No se abrió ni modificó Main.unity. Falta revisión visual en escena y medición en el Redmi.
