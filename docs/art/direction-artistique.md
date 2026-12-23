# Direction artistique

**Choix : B+, la figurine peinte à trait d'encre.** Les pièces de Sub Terra II sont
des figurines de jeu de plateau, peintes comme on peint une figurine Warhammer, et
posées sur socle. Un contour d'encre fin et des peintures un peu plus vives que
nature les détachent de la roche sombre.

Les planches qui ont servi à choisir, `planche-styles.png` (les pistes A et B) et
`planche-hybride.png` (B contre B+), sont gardées pour mémoire. L'état actuel se
regarde avec le studio, une scène de développement habillée par le code du jeu :

```
SUBTERRA_VIEW=cast SUBTERRA_SHOT=/tmp/x godot --path . res://scenes/_style_board.tscn
```

`SUBTERRA_VIEW` : `cast` (figurines), `pieces`, `dice`, `tiles` (toutes les tuiles, du
dessus puis de l'intérieur), `quality` (les trois qualités, chronométrées), `home`,
`lobby`, `settings`, et `portraits`, qui réécrit les bustes de `resources/ui/portraits/`.

## Le rendu

Tout le rendu vit dans le moteur : `scripts/Presentation/Miniature.cs`. Un modèle
n'apporte **aucun** aspect de lui-même.

- **Peinture** (`resources/shaders/styles/painted_mini.gdshader`) : la lumière tombe en
  aplats francs, avec un rehaut sur les arêtes et un lavis dans les creux, tous deux
  cuits par Blender dans les couleurs de sommet (R : ouverture, G : arête ou creux,
  B : ombre peinte).
- **Trait d'encre**, en deux passes : l'enveloppe gonflée du modèle
  (`ink_outline.gdshader`) pour la silhouette, et une passe plein écran
  (`ink_screen.gdshader`) pour les arêtes intérieures et le décor.
- **Pierre, lave, flammes** (`stone`, `lava`, `flame`) : même peinture, même encre.
  `scripts/Presentation/Temple.cs` dit de quoi chaque tuile est faite.
- **Lumière** (`scripts/Presentation/Atmosphere.cs`) : illumination globale SDFGI,
  occlusion et rebonds en espace écran, reflets, brouillard volumétrique. Les Réglages
  proposent trois qualités ; le dessin est le même, seule la lumière s'allège.

## Le socle et la couleur du joueur

Vue du dessus, une figurine ne fait que quelques pixels. Ce n'est pas elle qui dit
à qui elle appartient :

- **Socle rond** : bord noir verni, dessus terre, comme une vraie figurine.
  - Explorateur : 0,24 m de rayon.
  - Gardien : 0,32 m de rayon.
- **Dessus du socle à la couleur du siège**, légèrement lumineux.
- **Anneau au sol** autour du socle, à la couleur du siège, que la figurine ne
  peut pas masquer. Violet pour les Gardiens.
- **Manteau** (matériau `Coat`) repeint à la couleur du siège.

Un Explorateur à terre se couche sur le flanc, socle compris, comme une figurine
renversée sur la table.

## Conventions de modélisation

| | |
|---|---|
| Format | `.glb` (glTF binaire), un fichier par figurine |
| Emplacement | `resources/models/figures/` |
| Nom | l'identifiant de la fiche : `archeologue.glb`, `guide.glb`… ; `guardian.glb` |
| Axes | Y en haut, la figurine regarde vers +Z (Blender : Z en haut, regard vers −Y) |
| Origine | au sol, entre les pieds — le socle est ajouté par le moteur, pas modélisé |
| Échelle | 1 unité = 1 m ; Explorateur ≈ 1,70 m, Gardien ≈ 2,10 m hors armes |
| Budget | Explorateur ≤ 8 000 triangles, Gardien ≤ 10 000 |
| Normales | lissées : le trait d'encre suit les normales, une arête vive le déchire |

**Matériaux** : chaque pièce porte un matériau **nommé pour ce qu'elle est**, et
rien d'autre ne compte (couleurs, textures et réglages du fichier sont ignorés).
Les noms reconnus sont :

- `Skin`, `Hair`, `Cloth`, `Coat`, `Leather`, `Accent` ;
- `Metal`, `Wood`, `Flame` ;
- `Ash`, `Armor`, `Bone`, `Ember` ;
- `Gold`, `Obsidian`, `Glyph` (les pions, les dés, les jetons).

Un nom inconnu déclenche un avertissement. Une nouvelle matière s'ajoute d'abord à
`Miniature.Paints`.

**La distribution** : les dix Explorateurs et le Gardien sont sculptés par
`tools/blender/figure.py`, en volumes fondus (`sculpt.py`) plutôt qu'en pièces
posées. Un modèle venu d'ailleurs peut remplacer n'importe quel fichier s'il suit les
conventions ci-dessus. Il faut Blender 5 :

```
tools/blender/build.sh figure guide gredin   # quelques figurines
tools/blender/build.sh props                 # tous les objets
tools/blender/build.sh cave                  # la roche et les sols
```

## Les objets

`tools/blender/props.py` fabrique tout ce qui n'est pas une figurine, dans
`resources/models/props/`, en trois familles :

- **Les pions** (`key.glb`, `artefact.glb`) sont peints comme les figurines, B+
  compris, par les noms de leurs matériaux (`Gold`, `Ember`). Au sol, ils flottent
  et tournent lentement dans leur propre lumière ; sur un pilier du Sanctuaire, une
  Clé déposée se tient debout.
- **L'habillage des tuiles** est peint par les mêmes matériaux nommés.
  - Pont : planches et cordes au-dessus d'un gouffre de lave.
  - Pièges : fléchettes dans des têtes sculptées, pics sur une grille.
  - Case Gardien : cercle de runes.
  - Tuile Clé : serrure dans le mur.
  - Sanctuaire : piliers à serrure et autel.
  - Entrée : camp et escalier vers le jour.
- **Les maillages libres** (`rock_chunk_*.obj`, `spike.obj`) remplacent le maillage
  de nœuds que le jeu anime par leur nom (`Debris_*`, `Spike_*`) : leur taille est
  dans le maillage, jamais dans l'échelle du nœud, que l'animation remet à 1.

Rien de ce qui est dessiné ne devrait dépasser de beaucoup 1,15 m au-dessus du sol
d'une tuile, la hauteur à laquelle la vue du dessus ouvre les voûtes (`CUT` dans
`cave.py`, `Temple.WallTop` dans le jeu).

## L'interface

Tout est papier découpé et cerné à l'encre : `Paper.cs` (cartes, boutons, champs),
`InkedBox.cs` (le trait irrégulier), `ActionCard.cs` (la main). Titres en Londrina
Solid, texte en Alegreya Sans (licences OFL à côté des polices). Les icônes sortent
de `tools/ui/icons.py`, les portraits des modèles eux-mêmes.

## Limite connue

La vue du dessus cadre tout le temple. Plus il s'étend, plus les figurines
rapetissent. L'anneau de couleur dit toujours qui est où ; pour le détail, il faut
zoomer à la molette ou passer à la première personne.
