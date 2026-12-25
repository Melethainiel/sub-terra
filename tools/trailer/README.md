# Le trailer

Rendu dans le moteur du jeu, à partir d'une vraie partie (`partie.txt`, graine 9769,
gagnée par un bot). Outils : godot-mono, sway, rsync, perl, ffmpeg, python avec numpy.

    tools/trailer/trailer.sh prepare
    tools/trailer/trailer.sh film 60 tout
    tools/trailer/trailer.sh monte ~/Videos/trailer.mp4

- `Trailer.cs.txt` : le réalisateur, une méthode par plan (caméra, commandes jouées,
  fiches d'objectif). En `.txt` pour ne pas être compilé dans le jeu.
- `edit.py` : l'ordre et la durée des plans. `music.py` : la musique, à 100 à la noire ;
  les coupes tombent sur des multiples de 2,4 s, donc les deux se modifient ensemble.
- `bot/` : le chercheur de parties. Pour s'en servir, retirer les `.txt` dans une copie et lancer
  `dotnet run -c Release -p:Depot=<dépôt> -- guide,combattante,tireuse,guerisseuse 20000 Beginner`.
- Si les règles ou les tuiles changent, `partie.txt` peut ne plus se rejouer : il faut
  chercher une autre partie, et revoir les numéros de commande de chaque plan.

## Choix retenus

- Le fil est la quête : entrer, explorer, trois Clés, Sanctuaire, Artefact, sortie.
- Aucun slogan. Seuls textes : les objectifs, sur les fiches en papier du jeu.

## À reprendre

- Deuxième Clé : la Guérisseuse est surexposée.
- La lave qui envahit les tuiles (`Fill`) n'existe que dans le trailer : le jeu ne montre
  rien quand une tuile est engloutie. À remplacer par l'effet du jeu s'il arrive.
- `Choreographer` : `SetParallel()` après `TweenInterval(at)` fait partir trop tôt la chute
  d'un Explorateur à terre et d'un Gardien éliminé. Contourné dans `trailer.sh prepare`.
- Diffusion privée seulement, voir `docs/distribution.md`.
