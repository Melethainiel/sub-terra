# Architecture

## Stack

| | |
|---|---|
| Moteur | Godot 4.7.2 (.NET / mono) |
| Langage | C# — `net8.0` |
| Rendu | 3D, caméra en vue plongeante sur le temple |
| Réseau | Multiplayer haut niveau de Godot (ENet + RPC), **hôte autoritaire** |
| Tests | xUnit, sans dépendance à Godot |

## Découpage en projets

```
SubTerra.sln
├── SubTerra.csproj              projet Godot — scènes, rendu 3D, entrées, réseau
├── src/SubTerra.Core/           moteur de règles pur, aucune référence à Godot
└── tests/SubTerra.Core.Tests/   xUnit sur le moteur de règles
```

`SubTerra.Core` ne référence **jamais** `GodotSharp`. C'est ce qui garantit que
les règles restent testables en une seconde sans lancer le moteur, et
rejouables à l'identique. Le projet Godot le glob-exclut explicitement
(`<Compile Remove="src/**/*.cs" />`) et y accède par `ProjectReference`.

## Le moteur de règles

Trois principes, dont découle tout le reste :

**Déterminisme.** `GameState` + une commande + une graine de RNG donnent
toujours le même `GameState`. Aucun appel à `Random.Shared`, aucune horloge :
l'aléatoire passe par un `IDiceRoller` explicite porté par l'état. Une partie se
résume à sa graine et à sa liste de commandes.

**Commandes et événements.** Le joueur émet une `GameCommand` (`Move`,
`Reveal`, `UseAbility`…). Le moteur la valide, l'applique, et produit une liste
d'`GameEvent` décrivant ce qui s'est passé. La présentation ne lit pas l'état
pour deviner ce qui a changé : elle rejoue les événements en animations.

**Ignorance de Godot.** Aucun `Node`, `Vector3` ni `Resource` dans `Core`. Les
coordonnées sont des `Cell(int Column, int Row)` ; la conversion vers l'espace
3D appartient à la couche de présentation.

## Le moteur de règles, où il en est

`GameState` est le seul point de passage : une commande entre, des événements
sortent. Une partie se résume à sa graine et à sa liste de commandes, ce qui
rend le rejeu, la sauvegarde et l'hôte autoritaire identiques par construction.

Sont joués : le tour de joueur et ses points d'action, les actions de base, les
vingt **capacités** des Explorateurs (voir `docs/capacites.md`), les six faces du
dé de Péril, les Gardiens et leurs activations, les éboulis, la tuile Journal, le
Sanctuaire, l'Artefact, la malédiction, la piste d'Éruption, la coulée de lave et
les conditions de fin.

Le **Chef d'Expédition** est désigné au début et garde le médaillon toute la
partie ; chaque manche s'ouvre sur lui. C'est lui qui tranche, et il tranche pour
de bon : les ambiguïtés du livret sont devenues des questions posées.

Quand une conséquence rencontre une égalité — deux Explorateurs sur la tuile d'un
Gardien, deux chemins aussi courts, deux places pour le Sanctuaire — le moteur
**suspend le script en cours** et publie un `DecisionRequired`. Plus rien n'est
accepté qu'un `Decide(option)` ; la réponse relance les conséquences exactement où
elles s'étaient arrêtées. Une option unique n'est pas une question et se règle
seule. Le réveil d'un Gardien fait exception au Chef : le livret le confie au
joueur actif, et le moteur suit.

Techniquement, les conséquences d'une commande sont un `IEnumerable<GameEvent>`
paresseux tenu par un `IEnumerator` que `Pump()` déroule. `Ask()` publie la
question et rend la main ; `Decide` remplit la réponse et relance la pompe. Comme
l'arbitrage est une commande, une partie se rejoue toujours à partir de sa graine
et de sa liste de commandes.

Une **Révélation** ne nomme qu'une issue. La tuile sort du sac ensuite, et le sens
dans lequel on la pose est un arbitrage de plus (`TileOrientation`), adressé au
joueur actif : le livret laisse l'orientation libre pourvu qu'une connexion
s'établisse, et c'est donc au joueur de la tourner, pas au moteur d'en choisir
une. La commande ne porte plus de rotation du tout — on ne choisit pas le sens
d'une tuile qu'on n'a pas encore vue.

Le moteur n'offre que les poses **distinctes** : un couloir posé en travers se
raccorde pareil quel que soit le bout qui regarde la tuile d'où l'on vient, et un
croisement n'a qu'une façon d'être. Une tuile qui ne tient qu'un sens ne pose
donc aucune question, comme partout ailleurs.

L'issue, elle, est jugée **avant** que le sac ne soit touché : piocher une tuile
pour la remettre aurait quand même tourné le RNG, et un pair qui refuse la
commande sans piocher ne jouerait plus la même partie.

Deux écarts assumés, notés ici pour ne pas les oublier :

- L'**ordre d'activation** des Gardiens reste celui de leur apparition. Le livret
  laisse au Chef le soin de trancher quand il compte ; ce sera une question de
  plus le jour où ça se verra.
- Le nombre d'exemplaires des tuiles et leurs tracés viennent de
  `docs/tuiles.md`, dicté, et non du livret.

## Le réseau

Chaque machine fait tourner **la même partie**. Rien de l'état ne circule : le
lobby se met d'accord sur une graine, une difficulté et une expédition, et chaque
pair reconstruit le Temple de son côté. Ne voyage ensuite qu'une ligne de texte
par commande (`CommandCodec`), rejouée à l'identique partout. C'est le
déterminisme du moteur qui rend ça possible — c'est même sa raison d'être.

Tout ce protocole tient dans `SharedTable` (`SubTerra.Core.Seating`) : le bout de
table d'une machine, avec sa partie, qui est assis où et ce qu'on dit aux autres.
Elle ne connaît pas Godot. Elle envoie ses messages par un `ITableLink`, et reçoit
ceux d'en face par ses méthodes `On…` ; les tests en branchent plusieurs l'une sur
l'autre sans réseau. Une partie solo est la même table, sans lien. `AppRoot` porte
les RPC, chacun d'une ligne qui passe le message à la table, et `Net` ceux qui
doivent trouver un joueur où qu'il soit.

L'hôte reste l'autorité : un client **demande** (`Request`), l'hôte valide avec
son propre `GameState`, refuse en privé (`Refused`) ou diffuse la commande
(`Play`). Une **empreinte** de l'état accompagne chaque diffusion ; un pair qui
n'arrive pas sur le même nombre le dit tout de suite au lieu de dériver en
silence. Elle est calculée à la main en FNV-1a : `HashCode` tire une graine par
processus et ne serait jamais d'accord avec la machine d'à côté.

L'hôte demande à sa box, en UPnP, d'ouvrir le port UDP (`Net.Forward`) et
donne l'adresse publique à ses amis ; le port est rendu en quittant le jeu. Sans
UPnP, ou derrière le NAT de l'opérateur, il reste à ouvrir le port à la main.

Personne ne joue avant que tout le monde ait le Temple à l'écran : un client
frappe à la porte (`AtTheTable`) jusqu'à ce que l'hôte ouvre (`Begin`), sinon une
commande envoyée à un pair encore en chargement serait perdue — et une commande
perdue est une divergence.

Qui a le droit de jouer : le siège dont c'est le tour, ou celui du joueur à qui
un arbitrage est adressé (`PendingDecision.Chooser`, réunis dans
`SharedTable.Due`). L'UI grise ce qui n'est pas à vous pour le confort ; l'hôte le
refuse pour la correction. Un joueur qui décroche laisse ses Explorateurs à l'hôte
plutôt que de bloquer l'expédition.

Une partie tient tout entière dans un `GameRecord` : graine, difficulté, équipe, et
la liste des commandes réglées. C'est un texte lisible, versionné, que `Replay()`
reconstruit en la même partie. C'est à la fois la sauvegarde, et ce qu'on tend à un
joueur qui arrive en retard.

- **Sauvegarde.** La machine qui porte la partie (seule, ou hôte) écrit le record
  après chaque commande (`SaveGame`, `user://saves/autosave.sav`, par renommage d'un
  fichier temporaire). Une partie finie l'efface. L'accueil propose « Reprendre la
  partie » tant qu'un record se rejoue.
- **Arriver en cours de partie.** Un joueur qui se connecte à un hôte déjà attablé
  reçoit le record, le rejoue, puis s'assoit. Il reprend les sièges que l'hôte gardait
  pour un joueur parti (`SharedTable.PeerArrived`), sinon il regarde. Le message passe par
  l'autoload `Net`, présent en `/root/Net` sur chaque machine : un RPC trouve son
  nœud par son chemin, et le nouveau venu est encore dans le lobby quand l'hôte lui
  répond.
- **Rattraper.** En frappant à la porte (`AtTheTable`), un client annonce combien de
  commandes il a jouées. S'il en a manqué pendant son chargement, l'hôte lui retend
  le record au lieu de le laisser diverger. Une empreinte qui ne concorde plus
  déclenche la même resynchronisation.
- **Port.** Le port se choisit dans le lobby (`Session.Port`, 27015 par défaut).

`_net_shots.tscn` joue une partie réseau à deux instances, sans affichage : un hôte
qui joue, un client qui arrive en cours de route. Les deux impriment leur empreinte
à chaque commande. Avec `SUBTERRA_RUSH=1`, l'hôte joue pendant que le client charge,
et le client doit malgré tout finir sur la même empreinte. Les rôles `save` et
`resume` font l'aller-retour d'une sauvegarde, dans un dossier à part
(`SUBTERRA_SAVES`).

Pas encore : un hôte qui part emporte la partie. Les clients rentrent à l'accueil,
et l'hôte peut la reprendre seul depuis sa sauvegarde.

Les arbitrages sont des commandes (`Decide`) adressées à un joueur nommé
(`PendingDecision.Chooser`), et non des résolutions automatiques : l'hôte n'accepte
le `Decide` que de ce joueur-là.

## Le lobby

Le jeu s'ouvre sur `Home.tscn`, l'accueil : trois portes, Solo, Coopératif et
Réglages. Les Réglages (`Settings`, `SettingsScreen.tscn`) sauvegardent le plein
écran et la vue de départ de la table, et reprennent la carte des commandes.

L'accueil ouvre `Lobby.tscn` en disant par quelle porte on est entré
(`Session.RequestedMode`) : en solo la ligne Héberger/Rejoindre n'existe pas, en
coopératif on héberge ou on rejoint une adresse. Puis chacun prend ses Explorateurs parmi les dix — une carte prise
appartient à son joueur, une carte reprise est rendue. En solo on en prend trois,
qui est le minimum du livret. L'ordre de la liste est l'ordre du tour, et le
premier porte le médaillon.

`Session` est ce que le lobby transmet à la table : l'expédition (fiche + joueur
par siège, `Seat`), la graine, la difficulté, de quel côté du fil on se trouve, et
le `GameRecord` à reprendre s'il y en a un. On la remplit d'un geste : `Solo`,
`Online`, `PickUp` (une sauvegarde) ou `Join` (la partie que tend l'hôte). Une
fois la table ouverte, c'est `SharedTable` qui dit qui est assis où.

## L'écran

`AppRoot` détient la `SharedTable` de la machine et redessine tout après chaque
commande : `BoardView` pour les tuiles, `TokenView` pour les meeples, les Gardiens
et les objets, `HighlightView` pour ce qu'un clic ferait, `Hud` pour l'expédition,
les boutons d'action et les arbitrages. Les événements d'une commande sont
**rejoués** par `Choreographer` : un meeple marche case après case, une tuile
tombe à sa place, un Gardien sort du sol, avance ou s'enfonce, un Explorateur
s'effondre, les cœurs perdus ou regagnés s'envolent. Il n'anime que vers ce
qui est déjà dessiné, si bien qu'un redessin en pleine lecture pose chaque
pièce à sa place ; il signale au HUD le moment où tombe chaque dé et celui de
la fin de partie. Le journal écrit une ligne par commande — qui a fait quoi,
et ce qui en est sorti. `F1` ouvre un aide-mémoire des règles, et la plaque
Volcan suit la piste d'Éruption et la malédiction.

La carte en main est tenue par `Hand` (`SubTerra.Core.Game`), une par partie :
laquelle est armée, si elle est jouable, les cases qu'elle vise (`Targets`) et ce
qu'un clic en fait. Elle ne change jamais la partie : une carte (`Card`) pressée
ou une case cliquée lui rend un `HandResult`, une commande à envoyer ou une ligne
à dire. `AppRoot` vérifie que c'est à soi de jouer avant de la solliciter, répond
lui-même aux arbitrages, et redessine **avant** d'envoyer la commande : un
redessin après elle couperait sa lecture. `Hand.CatchUp` suit la partie à chaque
redessin : il met en main la carte qu'une capacité vient d'offrir, et repose celle
qui ne sert plus.

Trois bancs d'essai jouent la vraie interface sans joueur : `_table_shots.tscn`,
`_ability_shots.tscn`, qui imprime le journal et l'état après chaque étape, et
`_pad_shots.tscn`, qui va de l'accueil à la table avec les seuls boutons d'une
manette, vérifie ce que chacun fait et sort en erreur sinon. `BoardView` passe à chaque tuile
qui implémente `ITileEventListener` les événements qui nomment sa case — le piège
à pics donne son coup, les Ruines voient leurs éboulis tomber ou disparaître — et
une tuile `IRubbleAwareTile` se recale sur `GameState.Rubble` à chaque redessin.
Une case de `GameState.Flooded` est remplie de lave (`Temple.Flood`) ; le
`Choreographer` la fait monter à son moment, puis y enfonce qui s'y trouvait.

Deux vues, purement locales — chaque machine choisit la sienne, rien ne circule.
La **vue du dessus** cadre le temple entier ; la **vue à la première personne**
(`V`, `Échap` pour remonter) descend aux yeux de l'Explorateur dont c'est le tour,
la souris capturée tourne le regard, et le viseur au centre remplace le curseur :
c'est ce qu'il vise qu'un clic joue. Le regard se recentre sur la direction du
dernier pas quand la caméra change d'Explorateur, et la souris est rendue dès
qu'un arbitrage réclame un bouton du HUD.

Les deux tiennent dans `TableView` (`scripts/Presentation`), qui reçoit la caméra
et le soleil de `Main.tscn`. Il ne connaît aucune règle : `AppRoot` lui dit qui
suivre, où il se tient et quelles cases couvre le temple (`Frame`, qui rend la
case visée), de quel côté un Explorateur se tourne (`Faced`), et si le regard est
libre (`MayLook`). Il répond où un clic tombe (`CellAt`) et où lancer les dés
(`Throw`), et annonce un changement de visée (`Aimed`). Ses verbes — `Look`,
`Zoom`, `Pan`, `AimAt`, `Seek` — ne supposent pas de souris : `Handle` y traduit la
souris et le clavier, `AppRootPad.cs` la manette. `AppRoot` reste le seul à lire les entrées et lui passe à
son tour, après le menu, `V`, `F1` et `Échap`.

`AppRoot` place la caméra avant de lancer la lecture d'une commande : les dés
tombent devant les yeux de qui prend la main. À la reprise d'une partie, il
retrouve où chacun regarde en rejouant les commandes du record sur un
`GameState` à part.

Vu du dessus, le temple serait un couvercle de roche : chaque
grotte est donc en deux morceaux, `Walls` et `Vault`, et `BoardView.ShowVaults`
retire les voûtes pour qu'on regarde dans les galeries comme dans un plan. En vue FPS le toit revient. Et l'Explorateur dont on emprunte les yeux ne dessine plus son
meeple, ni ceux qui partagent sa case : 1,70 m de capsule à cinquante centimètres
de l'objectif ne laissaient rien voir d'autre.

Le survol allume les cases : vert on avance, ambre on pose une tuile, gris on
creuse, rouge c'est une réponse attendue. `HighlightView` ne connaît aucune règle :
il peint ce que vise la carte en main (`Hand.Targets`), ou les réponses à
l'arbitrage en cours. C'est un confort, jamais une autorité : toute commande est
revalidée à l'entrée.

Ce qu'on peut voir ne se choisit pas dans une liste : c'est **posé à l'essai sur le
plateau**, et on en fait le tour — molette, `R`, ou en survolant une ligne du
panneau — avant de trancher. Une tuile qui sort du sac tourne sur sa case ; un
Gardien qui s'éveille se dresse tour à tour dans chaque case Gardien candidate. Un
clic sur la case prend ce qu'on a sous les yeux, et le panneau badge la même
réponse d'un `▶`, pour que la liste et le temple ne racontent jamais deux choses
différentes. `BoardView.Render` prend pour cela une tuile en attente et
`TokenView.Render` un Gardien qui n'existe pas encore ; l'un comme l'autre
disparaissent quand la question tombe.

L'essai est **strictement local et privé au joueur interrogé** : rien n'en part sur
le fil, et les autres tables ne voient la tuile posée ou le Gardien debout qu'une
fois la réponse donnée, sans quoi elles regarderaient quelque chose qui n'existe
pas. La vue à la première personne en profite le plus : on tourne la tuile devant
soi, dans la galerie où l'on se tient.

Le HUD affiche l'expédition entière — cœurs, actions, objet porté, médaillon —
chaque ligne de la couleur de son meeple. Quand une question tombe, le panneau
d'arbitrage s'ouvre, les actions se grisent, et les cases concernées s'allument :
on répond au bouton ou directement sur le plateau.

Jouer se fait en deux temps : on prend une carte, au bouton ou au clavier, puis on
clique la case visée. Une carte qui ne vise rien est jouée aussitôt. `Échap` ou le
clic droit reposent la carte en main.

À la manette, il n'y a pas de pointeur : une carte de la main est toujours mise en
avant, et une case éclairée toujours visée. `LB`/`RB` passent les cartes, `A` prend
la carte puis joue sur la case, la croix ou le stick gauche saute d'une case éclairée
à la suivante dans le sens de l'écran (`Pointing`, dans `SubTerra.Core.Board`), `B`
repose. `Y` se maintient pour finir le tour. La sortie du Temple n'est jamais visée
d'office : on ne sort qu'en la choisissant. Une fois visé, tout passe par les
mêmes `PressCard` et `ClickOn` qu'à la souris.

`Pad` (autoload, `scripts/Presentation`) sait laquelle, de la manette ou de la souris
et du clavier, a servi en dernier ; tout ce qui nomme une commande écoute `Changed` et
change de signes. Un écran s'y présente avec `Pad.Offer` : ses boutons se parcourent
alors à la croix, et les siens seuls. En dehors de la manette, aucun bouton ne prend
le focus : Espace rejouerait le dernier cliqué au lieu de finir le tour. Les signes
des boutons sont dessinés par `PadGlyph` (Xbox, Steam Deck ou PlayStation), et
`NumberPad` écrit les adresses, les ports et les graines sans clavier.

Le clic ne passe par aucun collisionneur : on projette le rayon de la caméra sur
le plan de la table et on arrondit. Le plateau est une grille, pas une scène à
sonder.

## Le son

Tout est synthétisé par `tools/audio/synth.py` (numpy et ffmpeg) : rien n'est
enregistré ni téléchargé. Le script produit des bruits filtrés, des résonateurs
amortis, des sons additifs, et une caverne par convolution. Il écrit dans
`resources/audio/` des boucles d'ambiance, une musique et une trentaine d'effets,
certains en plusieurs variantes. Il dessine au besoin le spectrogramme de chaque son
(`--spectra`) : c'est ce qui a montré qu'un filtre FFT circulaire donnait à chaque son
un faux second impact.

Quatre bus (`default_bus_layout.tres`) : Général, Musique, Ambiance, Effets. Leurs
volumes sont réglables et sauvegardés (`Settings`).

`Audio` (autoload) garde la musique des menus d'un écran à l'autre, sert les effets
(une variante au hasard, légèrement désaccordée) et fait cliquer tout bouton créé dans
le jeu. À la table, `Soundscape` fait respirer le temple : l'air, l'eau, et le volcan
dessous, qui monte avec la piste d'Éruption. Il associe chaque événement à son son,
au moment où le `Choreographer` le montre : un pas quand le pion avance, un choc du dé
à chaque rebond.

Pour vérifier qu'on entend ce qu'on voit, au bon moment, on enregistre une partie
jouée par le banc d'essai, son compris, puis on lit le spectrogramme de la piste :

```
SUBTERRA_ONLY=animations SUBTERRA_SHOT=/tmp/r godot --path . \
    --write-movie /tmp/r.avi --fixed-fps 30 res://scenes/_ability_shots.tscn
```

## Arborescence Godot

```
scenes/app/      point d'entrée, menus, lobby réseau
scenes/board/    plateau 3D, tuiles, meeples, caméra
scenes/ui/       HUD, fiches d'Explorateur, plateau Volcan
scripts/App/     amorçage, cycle de vie de la partie
scripts/Net/     transport, RPC, synchronisation
scripts/Presentation/  lecture des GameEvent → animations
resources/       .tres de données (fiches, catalogue de tuiles)
assets/          modèles, textures, sons
```

## Les tuiles

Les effectifs par type viennent du livret ; **les tracés de couloirs sont les
nôtres**. Le livret ne les imprime pas — c'est de l'illustration — et ce portage
est une version 3D, pas un fac-similé. `TileShape` en définit quatre : croisement,
T, couloir, coude. `TileCatalog` les répartit sur les 30 tuiles avec un peu moins
de trois ouvertures par tuile en moyenne, de sorte que le temple se lise comme un
labyrinthe plutôt que comme une esplanade. Des tests verrouillent les effectifs
par type et cette densité d'ouvertures.

## Le rendu des tuiles

Chaque type de tuile est une scène de `scenes/board/` — `TileLava.tscn`,
`TileGuardian.tscn`… — qui assemble une grotte, un sol, un dessous et ses objets. Ce
dont chaque type est peint et éclairé vit dans `scripts/Presentation/Temple.cs`.

La roche est **sculptée** par `tools/blender/cave.py` : un bloc plein de 3 × 3 m, une
galerie voûtée creusée par côté ouvert, le tout exporté dans
`resources/models/temple/`. Régénérer une forme :

```
tools/blender/build.sh cave junction
```

Deux règles tiennent le raccord entre tuiles : toutes les galeries sont creusées
avec le **même profil d'arche**, et ce qui accidente la roche s'éteint en approchant
des bouches. Deux tuiles voisines, quelle que soit leur rotation, présentent donc
exactement la même ouverture.

`resources/shaders/stone.gdshader` peint murs, sols et falaises : un seul shader, un
jeu de couleurs par type de tuile. Il ouvre aussi les murs que le Sapeur démolit
(paramètre d'instance `breached`).

Une tuile taillée déclare les côtés qu'elle **mure** par un marqueur
`Rock/Wall_{côté}` : c'est ce que `BoardView.VerifyGeometry` compare au tracé que
le moteur a posé. Les tuiles encore en boîtes nomment leurs murs pareil, la boîte
faisant office de marqueur. La rotation, elle, est appliquée au nœud à la pose.

Une scène manquante déclenche un avertissement et un repli sur `TileNormal`
plutôt qu'un trou dans le temple.

Pour regarder toutes les tuiles sans lancer de partie, du dessus puis de l'intérieur :

```
SUBTERRA_VIEW=tiles SUBTERRA_SHOT=/tmp/tuiles godot --path . res://scenes/_style_board.tscn
```

Attention en ouvrant une tuile seule dans l'éditeur : la roche remplace
l'éclairage de Godot par sa propre fonction `light()`, donc sans lumière dans la
scène tout est noir. Les bascules « Preview Sun » et « Preview Environment » de
la vue 3D suffisent.
