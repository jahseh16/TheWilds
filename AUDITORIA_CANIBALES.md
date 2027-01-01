# Auditoría: caníbales, personajes y audio (2027-01-01)

Solo lectura: no se modificó ninguna escena, script ni asset. Nada se escuchó: los audios se clasifican por su nombre y por mediciones (ffmpeg).
"Útil" = de primer a último sonido a menos de 30 dB del pico. LUFS = volumen percibido (más negativo = más bajo).

## 1. Audios nuevos (27 MP3 estéreo en `~/Descargas/TOLLS/AUDIO`, aún fuera del proyecto)

| Uso | Archivo | Total / útil (s) | LUFS | Nota |
|---|---|---|---|---|
| **Caníbal: grito lejano** | `Hombre-salvaje-lejano-grita-desde-un-oscuro-valle-brumoso.mp3` | 5,0 / 3,4 | -28 | |
| | `grito-desde-el-bosque-HOM.mp3` | 12,0 / 7,1 | -33 | silencio al final |
| **Caníbal: daño** | `Caníbal-HOMBRE — Recibe un golpe.mp3` | 2,0 / 0,3 | -14 | recortar |
| | `Caníbal MUJER—Recibe-un-golpe:.mp3` | 2,0 / 1,6 | -33 | `:` en el nombre |
| **Caníbal: muerte** | `Caníbal-HOMBRE — Muere-(último quejido).mp3` | 5,0 / 2,0 | -18 | |
| | `Caníbal-MUJER—Muere-(último-quejido).mp3` | 5,0 / 3,9 | -22 | |
| **Caníbal: pasos** | `Caníbales-(un-solo-sonid- para-todos)CAMINANDO.mp3` | 4,0 / 1,9 | -16 | |
| **Hombre: daño** | `Daño-al-ser-atacado-golpeado-Hombre.mp3` | 1,5 / 0,3 | -23 | |
| **Mujer: daño** | `daño-al-ser-golpeado-mujer.mp3` | 1,5 / 0,3 | -27 | |
| **Hombre: caída** | `CAIDA-DE-HOMBRE.mp3` | 3,0 / 2,5 | -16 | |
| **Mujer: caída** | `CAIDA-DE-MUJER.mp3` | 3,0 / 1,8 | -15 | |
| **Hombre: cansado** | `Agitado(después-de-correr-HOMBRE).mp3` | 8,0 / 8,0 | -40 | muy bajo |
| **Mujer: cansada** | `Agitado(después-de-correr)MUJER.mp3` | 8,0 / 8,0 | -42 | muy bajo |
| **Ambos: corriendo** | `más-rápido-para-cuando-corren-HOMBRE-MUJER.mp3` | 3,0 / 2,0 | -41 | ¿respiración o pasos? confirmar |
| **Hombre: miedo** | `Miedo(cuando-te-acechan-de-noche-o-te-rodean)HOMBRE.mp3` | 6,0 / 5,4 | -45 | casi inaudible sin normalizar |
| **Mujer: miedo** | `Miedo(cuando-te-acechan-de-noche-o-te-rodean)MUJER.mp3` | 6,0 / 5,7 | -45 | casi inaudible sin normalizar |
| **Mujer: llanto en cueva** | `mujer-con-miedo-llorando-en-cuevas.mp3` | 30,0 / 26,7 | -22 | 13 tramos; se puede partir |
| **Hombre: esfuerzo al talar** | `machetear-cansado-agitado-Hombre.mp3` | 1,5 / 0,9 | -25 | |
| **Mujer: esfuerzo al talar** | `machetear-cansado-agitado-Mujer.mp3` | 1,5 / 0,6 | -35 | muy bajo |
| **General: hacha en árbol** | `machete-contra-la-madera-el-impacto-al-árbol.mp3` | 1,5 / 0,1 | -22 | ya hay 10 golpes de hacha mejores |
| **General: golpe seco** | `para-cuando-el-hacha-o-puño-conecta.mp3` | 1,5 / 0,1 | -23 | útil para combate |
| **General: pasos** | ` Jugadores-(Hombre-y-Mujer-usan-el-mismo)Paso-natural-en-bosque-pasto-tierra.mp3` | 2,0 / 1,7 | -40 | empieza con espacio; ya hay 7 pasos de pasto/tierra |
| **General: charco** | `Pisar-un-charco-agua-bajita-AUIDIO-PARA-TODOS.mp3` | 2,0 / 0,9 | -31 | |
| **General: chapuzón** | `Chapuzón-(cuando-entras-de-golpe-o-caes-al-agua)PARA-TODOS.mp3` | 4,0 / 2,4 | -15 | ya existe `chapuzon.ogg` |
| **General: beber** | `TOMAR-AGUA-HOMBRE-MUJER.mp3` | 6,0 / 5,0 | -40 | el juego aún no tiene beber |
| **Tensión: miedo** | `suspenso-miedo.mp3` | 4,5 / 3,8 | -13 | |
| **Tensión: susto** | `suspenso-despues-de-ver-algo-atrrador.mp3` | 7,7 / 4,9 | -10 | pico 0 dB (puede saturar) |

### Falta
1. **Muerte del jugador** (hombre y mujer).
2. **Caníbal alerta/grito cercano** (hombre y mujer) y **gruñido de ataque** (hombre y mujer).
3. Deseable: grito de mando del líder, respiración o gruñido en reposo, silbido de golpe al aire.
4. La antorcha puede reutilizar `fogata_loop.ogg`.

### Para importarlos
Mono OGG 32 kHz como los 91 que ya hay, recortar silencios, igualar volumen (hoy van de -10 a -45 LUFS) y renombrar sin acentos, espacios, paréntesis ni `:`.
Falta anotar **de dónde salió cada uno y su licencia** en los créditos.

## 2. Animaciones (28 `.anim` Humanoid en `Assets/Animations`; los FBX de personajes solo aportan malla y esqueleto)

### Humanos (`PlayerHumanoid.controller`: Ch42, Ch02, Ch10)
| Acción | Clip en uso | Alternativas en el proyecto | Estado |
|---|---|---|---|
| Idle | `Demo_Idle` 2,7 s | | bien |
| Caminar | `Demo_Walk` | `Walking`, `Walk_With_Briefcase`, `Walk_To_Stop` | bien |
| Correr | `Demo_Run` | `Running`, `Standard_Run` | bien |
| Saltar | `Demo_Jump` | `Jump` | bien |
| Agacharse | `Demo_Crouch_Walk`, `Male_Crouch_Pose` | | hay clips; `PlayerController` no deja agacharse |
| Beber | ninguno | | falta |
| Talar | `Stable_Sword_Outward_Slash` | `Great_Sword_Slash` (estado Attack) | es un tajo de espada, no de talar |
| Recibir golpe | `Shove_Reaction` 3 s | | largo para combate |
| Morir | `Falling_Back_Death` | `Demo_Death` | bien |
| Puño, recoger, disparar, recargar, nadar, cargar | parámetros sin transiciones | `Swimming`, `Floating`, `Swimming_To_Edge`, `Being_Carried` | no se reproducen |
| Otros | | `Demo_Talk`, `Administering_Cpr`, `Convulsing` | sin uso aquí |

### Caníbales (`CannibalHumanoid.controller`: Parasite, ZombieGirl)
Solo **4 clips son propios**: `Zombie_Idle` (4 s), `Mutant_Breathing_Idle` (4 s), `Mutant_Roaring` (5,4 s), `Zombie_Scream` (2,8 s).
Caminar, correr, atacar, recibir golpe y morir usan clips humanos. Faltan: acechar, correr salvaje, zarpazo, golpe y muerte salvajes.

### Antorcha
- En `Assets` no hay animación, modelo ni prefab de antorcha.
- **Ya descargado (CC0):** Quaternius `Idle_Torch_Loop` e `Idle_Lantern_Loop`; además `Zombie_Walk_Fwd_Loop`, `Zombie_Scratch`, `Zombie_Idle_Loop`,
  `Hit_Knockback`, `Crouch_Fwd_Loop`, `Death01`, `TreeChopping_Loop` y `Consume`. Los nombres están verificados dentro de los ZIP; falta ver el retarget en Unity.
- **Recomendado:** capa de Animator con Avatar Mask solo en el brazo que sostiene la antorcha (se confirma al ver el clip; se puede espejar), así camina y corre con los clips normales.
- **Reutilizable:** `Llamas` y `Chispas` de `Campfire.prefab`, `FireFlicker.cs`, `fogata_loop.ogg`. El mango se hace con un cilindro y material de madera.
- **Ojo:** `FireFlicker` publica a los shaders un solo fuego (el más cercano a la cámara). Una antorcha iluminaría árboles y pasto, pero podría "apagar" en ellos la luz de una fogata más lejana. La antorcha debe tener menos prioridad que la fogata.

## 3. Lo que condiciona el diseño
- **Rendimiento:** último dato del Redmi: 34,55 ms a resolución 0,5; a 100 % ≈91 ms (11 FPS). Hoy no se llega a 30 FPS a 100 %, y los caníbales suman coste.
- **Modelos:** Parasite 10 856 tris / 69 huesos; ZombieGirl 7 448 / 63 (5 caníbales ≈ un Ch42 de 50 187). Texturas 2048: bajar a 512 en Android.
- **Sin NavMesh:** los árboles no son geometría normal y solo tienen colisión cerca del jugador. La fauna (`WildlifeField.cs`) ya esquiva troncos, agua y pendientes sin NavMesh.
- **Solo y multijugador usan host** (`StartSolo` llama a `StartHost`), así que la IA puede mandar siempre desde el host.
- **La hora no se sincroniza** entre celulares: hay que hacerlo antes de las manadas en multijugador.
- Ciclo de 20 min; noche (sol bajo -4°) ≈ 8,5 min.
- `PlayerHealth.ServerDamage` ya sirve para que un caníbal dañe. El jugador **no puede golpear caníbales**: `PlayerActions.DoHit` solo busca recursos.

## 4. IA propuesta
- `CannibalDirector` (solo host): manadas, horario, aparición y reciclado, tope de activos.
- `CannibalBrain`: FSM en C# puro, probable con tests; decide cada 0,2 s, repartido entre frames.
- `CannibalMotor`: movimiento cinemático sobre el terreno, con el mismo método que la fauna (copia propia; no se toca `WildlifeField`).
- `CannibalView` (todos): animación, voz 3D y antorcha a partir del estado sincronizado; la velocidad se calcula en cada celular.

| Estado | Entra cuando | Hace |
|---|---|---|
| Patrullar | por defecto | recorre rutas en senderos |
| Investigar | oye talar o correr | va al último sitio |
| Acechar | ve al jugador de lejos | observa desde un tronco; se retira si lo miran |
| Alertar | se acerca o lo descubren | grito 3D; avisa a la manada |
| Atacar / rodear | tras la alerta | máximo 1-2 atacan a la vez; el resto rodea |
| Dañado | recibe golpe | reacción corta, suelta su turno de ataque |
| Huir | poca vida, líder muerto o fuego de día | se aleja fuera de vista |
| Morir | vida 0 | animación, audio y retirada cuando no se mira |

- **Día:** 2-3 (Parasite y ZombieGirl), explorando y acechando; atacan si se acercan demasiado o los golpean.
- **Noche:** manada de 5 con líder y antorcha (4 si el Redmi no aguanta).
- **Aparición:** a 45 m o más y fuera de la vista; ninguna cerca del punto de inicio; primer día de gracia.
- **Fuego:** rodean las fogatas a distancia; de noche el fuego lejano los atrae.
- **Rendimiento:** culling de animación fuera de pantalla, 2 huesos por vértice, sombra de contacto en vez de sombra real a lo lejos, animator apagado más allá de 60 m.

## 5. Plan por pasos
1. **Audio:** convertir, recortar, igualar, renombrar e importar; créditos.
2. **Modelos y animaciones:** texturas a 512, importar clips CC0, controlador salvaje, antorcha.
3. **Prueba de coste en el Redmi** con 5 caníbales animados sin IA, activable por `PerfProbe` (requiere commit, push y APK). Decide cuántos caben.
4. **FSM** en C# puro con tests.
5. **Movimiento, percepción y director**; un caníbal, luego manada de día.
6. **Combate** en los dos sentidos (toca `PlayerActions.cs`, terreno de Codex: avisar).
7. **Noche:** manada completa, líder, antorcha y audio.
8. **Red:** hora y caníbales sincronizados; prueba con dos jugadores.
9. **Medición final** en el Redmi.

Aparte, después: selector Hombre/Mujer (Ch02 necesita apoyo de pies, sombra y cambiar el modelo de `NetworkPlayer`) y el sistema de voces del jugador.

## Decisiones pendientes
1. **Líder:** Parasite más grande, teñido y con antorcha (propuesta), o un tercer modelo de Mixamo.
2. **Animaciones salvajes:** empezar con las CC0 ya descargadas (propuesta), o bajar más de Mixamo.
3. **Audios que faltan:** los consigues tú, o se reutilizan los gritos lejanos de momento.

## Fuentes
- [The Forest: caníbales](https://www.gamepressure.com/forest/cannibals/z46518) y [foro de Steam](https://steamcommunity.com/app/242760/discussions/0/522728730156058304/?ctp=4) (observaciones de jugadores, no oficiales)
- [Capas de animación, Unity 6000.3](https://docs.unity3d.com/6000.3/Documentation/Manual/AnimationLayers.html) y [Avatar Mask](https://docs.unity3d.com/Manual/class-AvatarMask.html)
- [Rendimiento de Mecanim](https://docs.unity3d.com/Manual/MecanimPeformanceandOptimization.html)
- [NetworkAnimator](https://docs.unity3d.com/Packages/com.unity.netcode.gameobjects@2.8/manual/components/helper/networkanimator.html) y [NetworkTransform](https://docs.unity3d.com/Packages/com.unity.netcode.gameobjects@2.7/manual/components/helper/networktransform.html)
- [Turnos de ataque ("attack tokens")](https://www.strayspark.studio/blog/attack-token-system-ue5-group-combat-that-feels-fair) (blog, no estándar oficial)

## Anexo: audios que ya están en `Assets/Audio/Island2` (OGG mono 32 kHz)

| Carpeta | Archivo | Duración (s) |
|---|---|---|
| AMBIENTE | `buho.ogg` | 4,90 |
| AMBIENTE | `cascada_loop.ogg` | 17,50 |
| AMBIENTE | `fogata_loop.ogg` | 14,00 |
| AMBIENTE | `grillo_01.ogg` | 1,76 |
| AMBIENTE | `grillo_02.ogg` | 2,76 |
| AMBIENTE | `grillo_03.ogg` | 2,19 |
| AMBIENTE | `grillo_04.ogg` | 2,49 |
| AMBIENTE | `grillo_05.ogg` | 3,21 |
| AMBIENTE | `grillo_06.ogg` | 2,17 |
| AMBIENTE | `grillo_07.ogg` | 3,20 |
| AMBIENTE | `grillo_08.ogg` | 1,81 |
| AMBIENTE | `grillo_09.ogg` | 3,02 |
| AMBIENTE | `olas_mar_loop.ogg` | 19,50 |
| AMBIENTE | `pajaro_01.ogg` | 2,73 |
| AMBIENTE | `pajaro_02.ogg` | 2,38 |
| AMBIENTE | `pajaro_03.ogg` | 3,48 |
| AMBIENTE | `pajaro_04.ogg` | 2,42 |
| AMBIENTE | `pajaro_05.ogg` | 1,13 |
| AMBIENTE | `pajaro_06.ogg` | 2,32 |
| AMBIENTE | `pajaro_07.ogg` | 3,03 |
| AMBIENTE | `pajaro_08.ogg` | 1,91 |
| AMBIENTE | `pajaro_09.ogg` | 1,02 |
| AMBIENTE | `pajaro_10.ogg` | 2,10 |
| AMBIENTE | `pajaro_11.ogg` | 2,80 |
| AMBIENTE | `pajaro_12.ogg` | 1,80 |
| AMBIENTE | `pajaro_13.ogg` | 1,32 |
| AMBIENTE | `rafaga_ramas_01.ogg` | 7,40 |
| AMBIENTE | `rafaga_ramas_02.ogg` | 7,20 |
| AMBIENTE | `rafaga_ramas_03.ogg` | 7,30 |
| AMBIENTE | `rafaga_ramas_04.ogg` | 7,50 |
| AMBIENTE | `rama_cruje_01.ogg` | 1,70 |
| AMBIENTE | `rama_cruje_02.ogg` | 1,70 |
| AMBIENTE | `rio_loop.ogg` | 36,50 |
| AMBIENTE | `viento_pinos_loop.ogg` | 67,50 |
| ANIMALES | `ciervo_berrido.ogg` | 0,82 |
| ANIMALES | `ciervo_brama.ogg` | 8,00 |
| ANIMALES | `conejo_hierba.ogg` | 1,10 |
| ANIMALES | `lobo_aullido.ogg` | 9,50 |
| ANIMALES | `lobo_grunido.ogg` | 1,11 |
| ANIMALES | `zorro_grito.ogg` | 7,50 |
| JUGADOR | `chapuzon.ogg` | 2,30 |
| JUGADOR | `jugador_dano_01.ogg` | 0,57 |
| JUGADOR | `jugador_dano_02.ogg` | 0,32 |
| JUGADOR | `recoger_hojas_01.ogg` | 0,57 |
| JUGADOR | `recoger_hojas_02.ogg` | 0,69 |
| JUGADOR | `recoger_madera_01.ogg` | 0,58 |
| JUGADOR | `recoger_madera_02.ogg` | 0,69 |
| JUGADOR | `recoger_madera_03.ogg` | 0,56 |
| LEJANOS | `lejano_colimbo.ogg` | 3,70 |
| LEJANOS | `lejano_criatura.ogg` | 5,40 |
| LEJANOS | `lejano_lamento.ogg` | 8,00 |
| LEJANOS | `lejano_rama.ogg` | 2,40 |
| PASOS | `agua_pasos_loop.ogg` | 12,80 |
| PASOS | `pasto_01.ogg` | 0,78 |
| PASOS | `pasto_02.ogg` | 0,67 |
| PASOS | `pasto_03.ogg` | 0,69 |
| PASOS | `pasto_04.ogg` | 0,67 |
| PASOS | `roca_01.ogg` | 0,29 |
| PASOS | `roca_02.ogg` | 0,37 |
| PASOS | `roca_03.ogg` | 0,36 |
| PASOS | `tierra_01.ogg` | 0,26 |
| PASOS | `tierra_02.ogg` | 0,39 |
| PASOS | `tierra_03.ogg` | 0,47 |
| TALA_Y_MADERA | `caida_gruesa_01.ogg` | 2,56 |
| TALA_Y_MADERA | `caida_gruesa_02.ogg` | 2,50 |
| TALA_Y_MADERA | `caida_joven_01.ogg` | 1,00 |
| TALA_Y_MADERA | `caida_joven_02.ogg` | 1,14 |
| TALA_Y_MADERA | `crujido_grueso_01.ogg` | 2,65 |
| TALA_Y_MADERA | `crujido_grueso_02.ogg` | 2,57 |
| TALA_Y_MADERA | `crujido_joven_01.ogg` | 0,97 |
| TALA_Y_MADERA | `crujido_joven_02.ogg` | 0,93 |
| TALA_Y_MADERA | `hacha_grueso_01.ogg` | 0,59 |
| TALA_Y_MADERA | `hacha_grueso_02.ogg` | 0,59 |
| TALA_Y_MADERA | `hacha_grueso_03.ogg` | 0,59 |
| TALA_Y_MADERA | `hacha_grueso_04.ogg` | 0,59 |
| TALA_Y_MADERA | `hacha_grueso_05.ogg` | 0,59 |
| TALA_Y_MADERA | `hacha_joven_01.ogg` | 0,28 |
| TALA_Y_MADERA | `hacha_joven_02.ogg` | 0,28 |
| TALA_Y_MADERA | `hacha_joven_03.ogg` | 0,28 |
| TALA_Y_MADERA | `hacha_joven_04.ogg` | 0,28 |
| TALA_Y_MADERA | `hacha_joven_05.ogg` | 0,28 |
| TALA_Y_MADERA | `tronco_golpe_suelo.ogg` | 0,53 |
| VEGETACION | `roce_arbusto_01.ogg` | 0,86 |
| VEGETACION | `roce_arbusto_02.ogg` | 0,92 |
| VEGETACION | `roce_arbusto_03.ogg` | 0,79 |
| VEGETACION | `roce_arbusto_04.ogg` | 0,99 |
| VEGETACION | `roce_pasto_01.ogg` | 0,62 |
| VEGETACION | `roce_pasto_02.ogg` | 0,66 |
| VEGETACION | `roce_pasto_03.ogg` | 0,56 |
| VEGETACION | `roce_pasto_04.ogg` | 0,58 |
| VEGETACION | `roce_pasto_05.ogg` | 0,65 |
