cd "$1" || exit 1
A=$2; Q="-ac 1 -ar 32000 -c:a libvorbis -q:a 6"; F="ffmpeg -v error -nostdin -y"
# loop IN OUT START LEN HIGHPASS GAIN [FILTERS]: the 2 s after the end are cross-faded into the start, so the seam never clicks
loop(){ local e x=2; e=$(echo "$3+$4"|bc); $F -i "$1" -filter_complex "[0]aresample=32000,aformat=channel_layouts=mono,highpass=f=$5${7:+,$7},volume=$6dB,alimiter=limit=0.8:level=0,asplit[a][b];[a]atrim=$(echo "$3+$x"|bc):$e,asetpts=PTS-STARTPTS[m];[b]asplit[b1][b2];[b1]atrim=$e:$(echo "$e+$x"|bc),asetpts=PTS-STARTPTS,afade=t=out:st=0:d=$x:curve=qsin[t];[b2]atrim=$3:$(echo "$3+$x"|bc),asetpts=PTS-STARTPTS,afade=t=in:st=0:d=$x:curve=qsin[h];[t][h]amix=inputs=2:normalize=0[j];[j][m]concat=n=2:v=0:a=1" $Q "out/$2.ogg"; }
# one IN OUT START LEN HIGHPASS GAIN FILTERS FADEOUT
one(){ $F -ss "$3" -t "$4" -i "$1" -af "aresample=32000,aformat=channel_layouts=mono,highpass=f=$5${7:+,$7},volume=$6dB,alimiter=limit=0.89:level=0,afade=t=out:st=0$(echo "$4-$8"|bc):d=$8" $Q "out/$2.ogg"; }
dur(){ ffprobe -v error -show_entries format=duration -of csv=p=0 "$1"; }
B=$(dirname "$(find raw/birds -name 'Forest Birds 10.wav')")
(loop fs/829633.mp3 cascada_loop 0 17.5 40 0) &
(loop raw/fire.wav fogata_loop 2 14 80 20; loop "$A/AMBIENTE/viento_pinos_loop.ogg" viento_pinos_loop 0 67.5 50 15) &
(loop "$A/AMBIENTE/olas_mar_loop.ogg" olas_mar_loop 0 19.5 40 15; loop "$A/AMBIENTE/rio_loop.ogg" rio_loop 0 36.5 40 13) &
(n=1; for k in 1 3 5 7 9; do one "$B/Forest Birds $k.wav" pajaro_0$n 0 "$(dur "$B/Forest Birds $k.wav")" 300 -4 "" 0.05; n=$((n+1)); done) &
(one raw/splash1_0.wav chapuzon 0 2.3 60 2 "" 0.4; one fs/178615.mp3 conejo_hierba 0 1.1 200 22 "" 0.1; one fs/464486.mp3 jugador_dano_01 0 0.57 80 2 "" 0.05; one fs/547209.mp3 jugador_dano_02 0 0.34 80 0 "" 0.03) &
(one fs/743078.mp3 lejano_criatura 0 5.4 80 -2 "" 0.6; one fs/360593.mp3 lejano_lamento 4 8 60 -2 "afade=t=in:d=0.8" 1.5; one fs/452109.mp3 lejano_rama 0 2.4 80 0 "" 0.4; one fs/428077.mp3 lejano_colimbo 0 3.7 200 0 "" 0.2) &
(one "$A/AMBIENTE/buho.ogg" buho 0 4.9 180 37 "lowpass=f=2500,afftdn=nr=20:nf=-70" 0.2
 for k in 1 2 3; do f=$A/PASOS/tierra_0$k.ogg; g=$(ffmpeg -nostdin -hide_banner -i "$f" -af volumedetect -f null - 2>&1 | grep -oE 'max_volume: [-0-9.]*' | awk '{print -$2-2}'); one "$f" tierra_0$k 0 "$(dur "$f")" 60 "$g" "" 0.02; done) &
wait
