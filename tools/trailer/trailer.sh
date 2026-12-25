#!/bin/bash
# Refait le trailer dans une copie du jeu ; le dépôt n'est jamais modifié. Voir README.md.
#   trailer.sh prepare            copie le jeu, y pose le réalisateur, compile
#   trailer.sh film 10 but marche tourne des plans (10 i/s : brouillon ; 60 : final)
#   trailer.sh film 60 tout       tous les plans du montage
#   trailer.sh planche 10 marche  une planche-contact par plan
#   trailer.sh monte sortie.mp4   musique, montage et mixage (plans à 60 i/s)
set -euo pipefail
ICI=$(cd "$(dirname "$0")" && pwd); DEPOT=$(cd "$ICI/../.." && pwd)
export W=${TRAILER_DIR:-$HOME/.cache/sub-terra-trailer}; mkdir -p "$W/out" "$W/data"
PLANS="lac but depart hud explo marche tuiles gardien pics cle2 cle3 interieur cle malediction eruption fuite engloutie sortie titre"

prepare() {
  rsync -a --delete --exclude .git --exclude build --exclude docs --exclude tools/trailer "$DEPOT/" "$W/game/"
  cp "$ICI/Trailer.cs.txt" "$W/game/scripts/App/Trailer.cs"; cp "$ICI/_trailer.tscn.txt" "$W/game/scenes/_trailer.tscn"; cp "$ICI/partie.txt" "$W/game/trailer_game.txt"
  cd "$W/game"
  sed -i '/^MCPRuntime=/d; s#^enabled=PackedStringArray.*#enabled=PackedStringArray()#; s/viewport_width=.*/viewport_width=1920/; s/viewport_height=.*/viewport_height=1080/' project.godot
  printf '\n[editor]\n\nmovie_writer/video_quality=0.97\nmovie_writer/speaker_mode=0\n' >> project.godot
  # Tant que le jeu n'est pas corrigé : une chute attend son moment dans l'animation.
  perl -0pi -e 's/(tween\.TweenInterval\(at\);\n\s+tween\.SetParallel\(\);\n\s+tween\.)Tween/$1Chain().Tween/g' scripts/Presentation/Choreographer.cs
  dotnet build SubTerra.csproj
}

film() {
  local fps=$1; shift; [ "$1" = tout ] && set -- $PLANS
  mkdir -p "$W/out/$fps"
  # Un écran virtuel, pour ne pas ouvrir de fenêtres sur le bureau.
  printf 'output HEADLESS-1 resolution 1920x1080\ndefault_border none\nxwayland disable\nfor_window [title=".*"] floating enable, border none, resize set 1920 1080, move position 0 0\nexec sh -c "echo $WAYLAND_DISPLAY > %s/ecran"\n' "$W" > "$W/sway.conf"
  rm -f "$W/ecran"
  env -u DISPLAY -u WAYLAND_DISPLAY -u SWAYSOCK WLR_BACKENDS=headless WLR_LIBINPUT_NO_DEVICES=1 sway --unsupported-gpu -c "$W/sway.conf" > "$W/sway.log" 2>&1 &
  SWAY=$!; trap 'kill $SWAY' EXIT
  for _ in $(seq 50); do [ -s "$W/ecran" ] && break; sleep 0.1; done
  export WAYLAND_DISPLAY=$(cat "$W/ecran") XDG_DATA_HOME="$W/data"; unset DISPLAY
  # Godot se bloque parfois en quittant : délai court, et un second essai.
  un() { local lim=$(( $1 > 30 ? 45 : 20 )) r=1; for _ in 1 2; do TRAILER_SHOT=$2 timeout -k 2 $lim godot-mono --path "$W/game" --display-driver wayland --resolution 1920x1080 --disable-vsync --fixed-fps $1 --write-movie "$W/out/$1/$2.avi" res://scenes/_trailer.tscn > "$W/out/$1/$2.log" 2>&1 && { r=0; break; }; done; echo "$2 : $([ $r = 0 ] && echo ok || echo ÉCHEC)"; return $r; }
  export -f un; printf '%s\n' "$@" | xargs -P 3 -I{} bash -c "un $fps {}"
}

planche() {
  local fps=$1; shift
  for p in "$@"; do ffmpeg -y -loglevel error -ss 1 -i "$W/out/$fps/$p.avi" -vf "fps=2,scale=480:-1,tile=4x4" -frames:v 1 "$W/out/$p.png"; echo "$W/out/$p.png"; done
}

monte() {
  python3 "$ICI/music.py" "$DEPOT/tools/audio" "$W/out/music.wav"
  python3 "$ICI/edit.py" "$W" "$1"
}

"$@"
