# Les capacités dans le moteur

Les vingt capacités des dix fiches (`ExplorerRoster`, d'après `docs/regles.md`
§12) sont jouées. Ce document dit où chacune s'accroche : aux actions communes
(§1), à un ciblage (§2), ou dans une règle existante (§4). Le §5 décrit les
mécanismes un par un.

## 1. Où ça s'accroche : les actions communes

Chacune a déjà sa carte et son `GameCommand` :

| Action | PA | `GameCommand` | Carte / ciblage |
|---|---|---|---|
| Se déplacer | 1 | `Move(Direction)` | carte, case voisine connectée |
| Explorer | 1 | `Explore(Direction)` | carte, issue non connectée |
| Révéler | 1 | `Reveal(Direction)` | carte, issue non connectée |
| Courir | 2 | `Run(IReadOnlyList<Direction>)` | carte, jusqu'à 3 clics enchaînés |
| Creuser | 2 | `Dig(Cell)` | carte, sa case ou une voisine connectée |
| Soigner | 1 | `Heal(ExplorerId)` | carte, soi ou un Explorateur de sa tuile (voir §3) |
| Manier un objet | 1 | `PickUpItem` / `DropItem` | bouton, sans cible |
| Attaquer | 1 | `Attack` | bouton, sans cible |
| Se dépasser | — | `Overexert` | bouton, sans cible |

Une capacité qui *répète* une de ces actions (Sprinter, Excaver, Illuminer...)
n'a besoin d'aucun nouveau ciblage : elle appelle le même crochet une seconde
fois. Une capacité qui vise ailleurs que la case du joueur ou une voisine —
la plupart des capacités de Défenseur et d'Appui — a son propre ciblage (§2).

## 2. Les ciblages

La carte en main (`Hand`) demande au moteur où elle peut pointer et le rend dans
`Hand.Targets`. Au-delà de la case voisine et connectée, il y en a quatre :

- **Explorateur visible, à N cases ou moins** (Guérir, Ranimer). « Visible »
  au sens §6.4 des règles : ligne droite à travers des cases dégagées, bloquée
  par les murs et les Éboulis. `GameState.VisibleFrom(case, portée)` rend la
  case d'origine puis chaque ligne droite, de la plus proche à la plus
  lointaine ; un mur l'arrête, une brèche de Démolition la laisse passer, et une
  tuile sous Éboulis n'est ni vue ni traversée. La géométrie seule est dans
  `TempleBoard.VisibleFrom`.
- **Case visible en ligne droite, à N cases ou moins** (Lunette de visée, Tir
  de précision). Même ligne de vue, appliquée à une case.
- **Tuile adjacente et connectée, autre que la sienne** (Grenade).
- **N'importe quelle tuile du Temple** (Rechercher, Purifier). Pas de portée.

## 3. Soigner

`Heal(ExplorerId)` vise soi ou un Explorateur de sa tuile. **Guérir** et
**Ranimer** en sont la version à distance.

## 4. Les dix fiches

Ces tableaux sont les notes prises avant d'écrire les capacités : la colonne
« Accroche » dit ce qui était prévu, le §5 ce qui est en place.

Capacité passive = aucun coût en PA, toujours active, pas de carte : un
crochet dans le code qui gère déjà la règle qu'elle modifie. Capacité à PA =
une carte de plus dans le HUD, sur le modèle de celles déjà en place.

### Éclaireur

| Explorateur | Capacité | Type | Accroche |
|---|---|---|---|
| L'Archéologue | *Érudite* — piocher 2 tuiles, en garder 1 | passive | `TileBag` : la pioche de `Reveal`/`Explore` doit pouvoir en tirer 2 et en remettre 1, puis laisser choisir laquelle poser. Change la forme de la décision qui suit une révélation. |
| L'Archéologue | *Aventurière* — 1 ♥ pour relancer un dé | passive, illimitée | N'importe quel jet (dé de Péril, Attaquer, piège à pics...) doit pouvoir être proposé à la relance avant d'être résolu — un point d'accroche unique pour tous les jets vaut mieux qu'un par appelant. |
| Le Guide | *Agile* — ignore les Éboulis pour Se déplacer/Courir/Explorer | passive | Ces trois actions traitent aujourd'hui une case à Éboulis comme infranchissable ; le filtre doit savoir laisser passer cet Explorateur-là. |
| Le Guide | *Illuminer* — Révéler deux fois | 1 PA | Nouvelle carte. Rejoue `Reveal` deux fois de suite pour 1 PA au lieu de 2 — pas un nouveau `GameCommand`, une variante de coût sur celui qui existe. |
| Le Gredin | *Sprinter* — Se déplacer deux fois | 1 PA | Nouvelle carte, même remarque qu'Illuminer mais sur `Move`. |
| Le Gredin | *Vigilance* — lui et sa tuile ignorent les pièges | passive | Crochet dans la résolution des pièges à pics/fléchettes (entrée sur la tuile, face Péril *Déclencher un piège*) : exclure sa tuile de la casse tant qu'il y est. |

### Connecteur

| Explorateur | Capacité | Type | Accroche |
|---|---|---|---|
| L'Aristocrate | *Ordonner* — un autre Explorateur debout se déplace immédiatement | 1 PA | Nouveau `GameCommand` (cible : un autre Explorateur debout, sans doute par sa case plutôt que son id, puisqu'il faut ensuite lui faire jouer un `Move`). Premier cas de commande qui joue une action *pour* quelqu'un d'autre — vérifier que `Execute` s'y prête. |
| L'Aristocrate | *Rechercher* — poser un Journal contre une tuile du Temple, ×3 | 2 PA, 3 usages/partie | Nouveau `GameCommand`, ciblage « n'importe quelle tuile » (§2). Compteur d'usages à porter quelque part — sur `Explorer` ou sur l'état de partie, à trancher à l'implémentation. |
| Le Contremaître | *Excaver* — Creuser | 1 PA | Pas de nouveau ciblage : rejoue `Dig` pour 1 PA au lieu de 2. |
| Le Contremaître | *Consolider* — sa tuile devient Normale jusqu'à la fin de la partie, ×4 | 1 PA, 4 usages/partie | Nouveau `GameCommand`, sans cible (toujours sa propre tuile). Il faut qu'une tuile puisse changer de `TileKind` en cours de partie — aujourd'hui `TileDefinition` est posée une fois pour toutes. |

### Défenseur

| Explorateur | Capacité | Type | Accroche |
|---|---|---|---|
| La Tireuse d'élite | *Lunette de visée* — révéler une case visible à 3 tuiles ou moins | 1 PA | Nouveau `GameCommand`, ciblage « case visible, N ≤ 3 » (§2). Une révélation qui n'est *pas* depuis sa propre tuile — vérifier que `Reveal` le permette ou en écrire une variante. |
| La Tireuse d'élite | *Tir de précision* — éliminer un ennemi visible à 3 tuiles ou moins, pas sur sa case | 1 PA | Nouveau `GameCommand`, même ciblage que Lunette de visée mais sur un Gardien plutôt qu'une case. |
| Le Sapeur | *Grenade* — élimine tous les ennemis d'une tuile adjacente connectée (pas la sienne) ; les Explorateurs dessus perdent 1 ♥ | 1 PA | Nouveau `GameCommand`, ciblage « tuile adjacente connectée, pas la sienne » (§2). |
| Le Sapeur | *Démolir* — détruit un mur adjacent, ×3 | 1 PA, 3 usages/partie | Nouveau `GameCommand`, ciblage : un mur adjacent plutôt qu'une case — pas encore de représentation cliquable pour « ce mur-ci » (les murs ne sont aujourd'hui que des bits dans `Sides`). Le marqueur Démolition retire le mur pour le reste de la partie (cf. §6.5 des règles). |
| La Combattante chevronnée | *Anéantir* — élimine un ennemi de sa tuile | 1 PA | Nouveau `GameCommand`, sans cible autre que « un ennemi ici » — proche d'`Attack` mais sans jet de dé. |
| La Combattante chevronnée | *Se préparer* — ne perd plus de ♥ jusqu'à son prochain tour ; indisponible le tour suivant | 1 PA | Nouveau `GameCommand`, sans cible. Un état à durée (« bouclier actif », « capacité en recharge ») à porter sur `Explorer` — premier cas du genre dans le moteur. |

### Appui

| Explorateur | Capacité | Type | Accroche |
|---|---|---|---|
| La Guérisseuse | *Guérir* — un autre Explorateur visible à 2 tuiles ou moins regagne 2 ♥ | 1 PA | Variante à distance de `Heal` (§3) : visible, portée 2. **Faite.** |
| La Guérisseuse | *Survivante* — sur *Trébucher*, regagne 1 ♥ au lieu de l'effet habituel | passive | Crochet dans la résolution de la face *Trébucher* du dé de Péril. |
| Le Prêtre | *Ranimer* — un autre Explorateur récupère 1 ♥ à terre, 3 ♥ sinon | 3 PA | Variante de `Heal` à distance : un Explorateur visible, sans limite de portée. **Faite.** |
| Le Prêtre | *Purifier* — élimine tous les ennemis d'une tuile autre que la sienne | 3 PA | Nouveau `GameCommand`, ciblage « n'importe quelle tuile » (§2), sans les hommes. |

## 5. Un ordre qui évite de refaire le travail

1. ~~**Ligne de vue** (§2)~~ — faite (`GameState.VisibleFrom`). Elle
   débloque Lunette de visée, Tir de précision, Guérir, et Ranimer si sa
   portée s'avère limitée.
2. ~~**Soigner à distance** (§3) avec Guérir et Ranimer~~ — fait. Les
   capacités passent par une commande unique, `UseAbility(capacité, cible)`,
   dont le coût et la cible appartiennent à la capacité ; `AbilityIds` en
   porte les noms stables. Ranimer vise un Explorateur visible, sans limite de
   portée (tranché : la fiche n'en donne pas). Soigner vise enfin un autre
   Explorateur de sa tuile. À l'écran, les deux capacités de l'Explorateur
   dont c'est le tour sont les deux dernières colonnes de la carte Actions
   (touches `1` et `2`) ; une capacité pas encore jouée y reste grisée.
3. ~~**Les capacités passives** (Agile, Vigilance, Survivante,
   Aventurière)~~ — faites. Agile lève l'Éboulis dans `StepRejection`, donc
   pour Se déplacer, Courir et Explorer. Vigilance : une tuile où se tient le
   Gredin ne déclenche aucun piège — ni à l'entrée, ni sur la face Piège — et
   personne n'y perd de ♥ par un piège. Survivante remplace l'effet de
   Trébucher par +1 ♥. Aventurière passe par un point unique : tout dé
   (piège à pics, Attaquer, Effondrement, Péril) sort de `Roll`, qui, au tour
   de l'Archéologue et tant qu'elle tient debout, lui demande de garder ou de
   relancer pour 1 ♥ (`DecisionKind.Reroll`), autant de fois qu'elle veut.
4. ~~**Les répétitions d'action commune** (Illuminer, Sprinter, Excaver)~~ —
   faites, par un seul mécanisme : la capacité (1 PA) **offre** des actions
   communes — 2 Révéler, 2 Se déplacer, 1 Creuser — qu'on joue ensuite avec
   leurs commandes ordinaires, sans payer de PA (`GameState.Granted`). Elles
   se jouent sur-le-champ : toute autre commande acceptée, ou la fin du tour,
   les fait perdre. À l'écran, la carte offerte s'arme d'elle-même.
5. ~~**Anéantir, Se préparer, Consolider, Ordonner**~~ — faites.
   Anéantir retire un ennemi de sa tuile sans jet. Se préparer lève le
   Bouclier (`Explorer.IsShielded`) : aucun ♥ perdu jusqu'au début de son
   prochain tour, sauf ceux qu'elle paie (Se dépasser, relance), et ce tour-là
   ne peut pas le relever (`IsRecovering`). Consolider pose un marqueur sur
   `PlacedTile.Consolidated` : la tuile garde son dessin mais joue comme une
   Normale ; quatre usages par partie (`GameState.UsesLeft`). Ordonner fait
   faire un pas à un autre Explorateur debout ; `UseAbility` porte pour cela
   une direction.
6. ~~**Les ciblages à bâtir en dernier** et Érudite~~ — faits. Lunette de
   visée, Tir de précision, Grenade, Purifier, Démolir et Rechercher se visent
   en pointant une case : le moteur dit lesquelles (`AbilityCells`) et quelle
   commande un clic envoie (`AbilityAt`), l'écran ne fait que peindre et
   transmettre. Lunette suit chaque ligne de vue jusqu'à son bout et révèle
   le vide qui s'y ouvre à trois tuiles ou moins. Démolir vise la case de
   l'autre côté du mur ; une brèche se révèle et se traverse comme un côté
   ouvert. Rechercher pose, dans l'ordre, les trois tuiles Journal hors sac
   contre n'importe quelle issue du Temple. Érudite pioche deux tuiles et
   demande laquelle poser (`DecisionKind.TileChoice`), l'autre retourne au
   sac.

**Les vingt capacités sont jouées.** Côté dessin, trois marqueurs provisoires
en attendant les vrais modèles : un éboulis éclairé sur une brèche (la roche
taillée d'une pièce ne s'ouvre pas encore), un disque de pierre sur une tuile
consolidée, un anneau d'or autour de la Combattante derrière son Bouclier.

