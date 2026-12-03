# Arbre de compétences — handoff d’implémentation

Ce dossier est le kit visuel et de mise en page de l’écran d’arbre de compétences. La source de vérité des règles de progression est [`docs/europe/skill-tree.json`](../../docs/europe/skill-tree.json). Elle est au statut `proposition` : elle doit être lue au démarrage de l’implémentation, sans recopier ses coûts ou prérequis dans le code.

## Arbre retenu

L’arbre part de l’emblème `bubble-core` au centre et se sépare en quatre branches. Il contient **29 nœuds** pour **100 crédits** au total. À 3 crédits par première victoire, l’ensemble se débloque en 34 victoires, donc dans la cible fixée de 30 à 40.

| Branche | Pouvoirs | Couleur de ligne | Nœuds |
|---|---|---|---:|
| Mobilité | Conduction, Boost | cyan | 8 |
| Expansion | Coalescence, Propagation, Lasso | vert-aqua | 9 |
| Affrontement | Arc électrique, Héritage | or électrique | 8 |
| Protection | Bouclier | indigo | 4 |

Terre brûlée n’existe plus dans le JSON ni dans les assets de l’arbre.

## Assets

| Fichier | Rôle d’intégration |
|---|---|
| `background-portrait.png` | Fond plein écran sombre bleu nuit retenu pour l'implémentation. Recouvrir la zone utile, avec assombrissement UI optionnel. |
| `skill-tree-reference-v2.png` | Maquette de direction artistique antérieure, utile pour la construction des branches et la lisibilité ; ne pas en reprendre le fond clair. Ne pas y lire de texte ni de positions exactes. |
| `skill-tree-reference.png` | Première maquette, conservée seulement comme historique. |
| `central-medallion-conquest-hd.png` | Médaillon central retenu depuis le 2026-12-03 au nœud racine : le personnage rouge devant une île aux quatre terrains, entouré d'un tourbillon de feu. Dans le jeu : `Assets/Resources/SkillTree/Icons/central-medallion-conquest.png` (recadré, mis au carré, 1024 x 1024). |
| `Icons/core-four-biomes.png` | Ancien emblème central (les quatre biomes), remplacé le 2026-12-03, conservé comme historique. |
| `Icons/core.png` | Ancien emblème central, conservé comme historique. |
| `Icons/conduction.png` | Icône de la piste Conduction. |
| `Icons/boost.png` | Icône de la piste Boost. |
| `Icons/coalescence.png` | Icône de la piste Coalescence. |
| `Icons/propagation.png` | Icône de la piste Propagation. |
| `Icons/lasso.png` | Icône du nœud Lasso. |
| `Icons/arc-reach.png` | Icône de la piste Arc électrique. |
| `Icons/inheritance.png` | Icône de la piste Héritage. |
| `Icons/shield.png` | Icône de la piste Bouclier. |
| `Icons/selfcross.png` | Icône de **Croisement libre** : un ruban continu en boucle qui se croise sans rupture. Remplace le pictogramme provisoire dessiné par le code. |
| `Icons/killspeed.png` | Icône d'**Élan** : orbe et traînées de vitesse croissantes après une élimination. Remplace le pictogramme provisoire dessiné par le code. |
| `Icons/killshield.png` | Icône de **Sang-froid** : aura protectrice activée autour de l'orbe. Remplace le pictogramme provisoire dessiné par le code. |
| `Icons/credit.png` | Jeton de crédit de compétence ; à employer dans le compteur et le bouton « Acquérir ». |
| `Icons/node-frame.png` | Anneau blanc-argent neutre et transparent au centre. Le teinter selon la branche et le réutiliser pour les nœuds. |
| `Icons/lock.png` | Cadenas pour l'état verrouillé. |
| `Icons/link.png` | Ruban lumineux blanc-cyan répétable horizontalement (512 × 64) pour les connecteurs ; utiliser en tiled/sliced horizontal, avec une teinte de branche appliquée par-dessus si nécessaire. |
| `Icons/border-speed-1.png` | **Vitesse de frontière — palier 1** : orbe longeant la frontière avec une accélération modérée. Prévu pour le premier niveau (suggestion : x1,5). |
| `Icons/border-speed-2.png` | **Vitesse de frontière — palier 2** : même motif, traînée et énergie renforcées. Prévu pour le niveau intermédiaire (suggestion : x2). |
| `Icons/border-speed-3.png` | **Vitesse de frontière — palier 3** : accélération maximale avec traînées or-cyan. Prévu pour le dernier niveau (x3). |
| `node-states.svg` | Trois références prêtes à importer : verrouillé, achetable, acquis, de gauche à droite. |
| `skill-tree-layout.json` | Placement normalisé et états visuels. Associe les IDs de nœuds aux coordonnées et aux icônes. |

Les icônes sont livrées en PNG transparent : carré 512 × 512 (sauf `link.png`, 512 × 64), sujet centré et marges de sécurité. Les icônes de compétence doivent être rendues dans un masque circulaire : conserver leur ratio, avec `aspect fit`, puis appliquer la teinte de la branche aux anneaux et connecteurs plutôt qu’aux pixels de l’icône. `node-frame.png` et `link.png` sont des éléments de chrome UI et ne doivent pas être masqués.

## Règles d’écran

1. Charger `docs/europe/skill-tree.json`, puis `skill-tree-layout.json`.
2. Afficher un nœud pour chaque entrée `nodes` du JSON de compétences ; l’ID est la clé de jointure.
3. Un nœud est verrouillé si un `requires` manque, ou si aucun `requiresAny` n’est satisfait. Il est achetable si tous les prérequis sont remplis et que les crédits disponibles couvrent `cost`. Il est acquis s’il est dans la sauvegarde.
4. Le clic ouvre une fiche : label, description, effet (`changes`), coût et raison. L’achat ne modifie que les clés `changes` du nœud.
5. Les niveaux d’une même piste sont cumulatifs selon les prérequis : ne pas additionner les valeurs d’un même paramètre. Le dernier nœud acquis définit la valeur active du paramètre.
6. Mettre à jour immédiatement les connecteurs après un achat. Une ligne est lumineuse si son nœud parent est acquis, dorée si son enfant est acquis, et faible si elle est verrouillée.
7. L’écran est prévu pour panoramique + pincement ; la maquette est une référence portrait, les coordonnées restent proportionnelles et fonctionnent sur tous les formats.

## Notes de production

Le fond et les icônes ont été générés avec l’outil d’images intégré en mode transparent pour les icônes. La maquette retenue fixe le ton visuel : fond aqua-ivoire lumineux, ramifications organiques colorées, nœuds circulaires et états clairement séparés. Les libellés, coûts et détails doivent rester du texte Unity localisable ; ils ne doivent jamais être intégrés dans les bitmaps.
