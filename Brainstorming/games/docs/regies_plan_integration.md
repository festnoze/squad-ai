# Régies publicitaires : plan d'intégration et répartition des tâches

Date : 2026-12-03. Jeux concernés : Out of Sight (`games/out_of_sight`) et Painter.io (`games/painter_io`).

Ce document répond à trois questions : quelles régies peut-on installer, lesquelles je conseille, et pour chacune quelles
étapes sont à toi et lesquelles je peux faire. Il ne refait pas l'étude de marché : les chiffres, les sources et les
réserves sont dans [regies_publicitaires.md](regies_publicitaires.md) (2026-12-01), cité ici sous le nom "document de
décision". Aucune nouvelle recherche web n'a été faite aujourd'hui.

Guides détaillés :

- [regies_guide_admob.md](regies_guide_admob.md) : le pas à pas complet de l'étape 1 (les deux jeux).
- [regies_guide_applovin_max.md](regies_guide_applovin_max.md) : l'étape 2, pour Out of Sight seulement, plus tard.

Vocabulaire minimal (le lexique complet est dans le document de décision, section 1) :

- **Régie** : société qui vend l'espace publicitaire du jeu à des annonceurs et te reverse une part.
- **Médiation** : couche qui met plusieurs régies en concurrence pour chaque affichage. Il en existe trois grandes :
  AdMob (Google), MAX (AppLovin), LevelPlay (Unity).
- **SDK** : la bibliothèque de la régie qu'on installe dans le jeu.
- **Adaptateur** : dans nos deux jeux, la petite classe qui relie le jeu à un SDK. Le jeu ne connaît que l'interface
  `IAdProvider` ; changer de régie revient à changer d'adaptateur et une ligne de `ads.json`.
- **Interstitiel** : pub plein écran à une transition. **Rewarded** : vidéo que le joueur choisit de regarder contre un bonus.
- **UMP** : la fenêtre de consentement RGPD gratuite de Google.

---

## 1. Le conseil en bref

1. **Une seule régie pour commencer, la même dans les deux jeux : Google AdMob.** Un seul compte, un seul SDK à
   apprendre, un seul paiement (en euros, seuil de 70 €).
2. **Painter.io n'a pas le choix** : le jeu est déclaré tous âges, donc soumis à la politique Familles de Google Play,
   et AppLovin MAX y est interdit. AdMob est autorisé.
3. **Out of Sight peut passer à AppLovin MAX plus tard**, quand il y aura assez de joueurs pour que l'écart se mesure
   (repère : plus de 1 000 à 2 000 joueurs actifs par jour). L'adaptateur MAX reste dans le projet, en attente.
4. **Rien d'autre pour l'instant** : ni Unity LevelPlay, ni régies secondaires. Elles ajoutent des comptes, des seuils de
   paiement et des pannes possibles, pour un gain invisible à faible trafic.
5. **Commencer par Painter.io pour la partie technique** (son adaptateur AdMob est déjà écrit), puis reporter le même
   travail sur Out of Sight.

Ce conseil remplace celui de l'étude d'Out of Sight du 24 novembre, qui recommandait MAX tout de suite. Les arguments
pour MAX restent vrais (meilleurs prix sur les pubs plein écran, annonceurs AppLovin). Ce qui change la conclusion :

- MAX exige de toute façon un compte AdMob, l'app enregistrée dans AdMob et le message RGPD publié dans AdMob. AdMob
  seul est donc une partie du même travail, pas un détour.
- Il y a maintenant deux jeux, et l'un des deux ne peut pas utiliser MAX. Deux régies différentes dès le départ, c'est
  deux apprentissages.
- À faible trafic, l'écart de revenu entre médiations ne se mesure pas. Le revenu dépend d'abord du nombre de joueurs
  et de leur fidélité.

---

## 2. Où en sont les deux jeux

| | Out of Sight | Painter.io |
|---|---|---|
| Identifiant Android | `com.outofsight.game` | `com.painterio.game` |
| Couche pub dans le jeu | Complète, avec une fausse pub de développement | Complète, avec une fausse pub de développement |
| SDK publicitaire installé | Aucun | Google Mobile Ads 11.7.0, installé le 2026-12-04 et chargé par Unity |
| Adaptateur AdMob | **À écrire** | Écrit et compilé par Unity (`Assets/Scripts/Adapters/AdMobAdProvider.cs`), jamais exécuté sur un téléphone |
| Bascule simulé / test / réel | Non (`provider` + `forceSimulated`) | Oui : clé `mode` de `ads.json` (`simulated`, `test`, `real`), réglée sur `test` |
| Adaptateur AppLovin MAX | Écrit, jamais compilé (`Assets/Scripts/Adapters/ApplovinMaxAdProvider.cs`) | Interdit pour ce jeu |
| Interstitiel | Fin de niveau, à partir du niveau 4, 1 fin sur 2, 120 s entre deux pubs | Sortie de l'écran de résultats, à partir de la 4e manche, 1 sur 2, 150 s |
| Rewarded | Le code sait en afficher, aucun bouton ne l'utilise | Deux boutons : +1 crédit après une victoire, adversaires plus faciles après une défaite |
| Public déclaré | À trancher (l'étude retient 13 ans et plus) | Tous âges : chaque joueur est traité comme un enfant |
| Pubs ciblées (personnalisées) | Possibles, avec le consentement du joueur | Interdites tant qu'il n'y a pas d'écran d'âge |
| Bouton de confidentialité | Dans la boutique | Dans les options |
| Achat "Supprimer les pubs" | Prévu (boutique simulée, Unity IAP non installé) | Aucune boutique |

Conséquence pour ton objectif de pubs ciblées par les données : il n'est atteignable aujourd'hui que sur Out of Sight.
Avec AdMob et UMP, le ciblage est automatique dès que le joueur accepte ; il n'y a rien à programmer en plus. Sur
Painter.io, il faudrait d'abord un écran d'âge neutre au premier lancement (je peux le faire, le gain n'est pas mesuré).

---

## 3. Les régies possibles, une par une

Légende de la colonne "Qui" : **Toi** (compte, identité, argent, déclarations, test sur ton téléphone), **Claude**
(tout ce qui se passe dans les fichiers du projet et dans Unity), **Ensemble** (tu me donnes une information ou tu
regardes un écran, je fais le reste).

### 3.1 Google AdMob : conseillé, étape 1, les deux jeux

Régie de Google, qui fait aussi médiation. Plugin Unity "Google Mobile Ads", qui inclut UMP.

- Pour : compte unique lié à la Play Console ; consentement RGPD gratuit et certifié ; autorisé pour les enfants
  (Painter.io) ; paiement en euros vers le 21 du mois, seuil de 70 € ; documentation la plus abondante.
- Contre : sur les pubs plein écran, des éditeurs obtiennent mieux avec MAX quand le trafic est important ; les vraies
  pubs ne sont servies normalement qu'une fois l'app publiée sur Google Play et examinée par AdMob (2 à 3 jours en général).

| Étape | Qui |
|---|---|
| Créer le compte AdMob, renseigner identité et paiement | Toi |
| Enregistrer chaque jeu, créer un bloc interstitiel et un bloc rewarded par jeu | Toi |
| Créer et publier le message RGPD (Out of Sight) | Toi |
| Rédiger la politique de confidentialité et le fichier `app-ads.txt` | Claude |
| Les mettre en ligne sur un site à toi | Toi (ou Ensemble si tu veux une page GitHub) |
| Installer le plugin dans Unity, renseigner l'identifiant d'app | Claude |
| Compiler et corriger l'adaptateur de Painter.io | Claude |
| Écrire l'adaptateur AdMob d'Out of Sight | Claude |
| Construire l'APK de test | Claude |
| Tester sur téléphone avec les pubs de test | Toi, je lis les journaux si le téléphone est branché |
| Mettre les vrais identifiants dans `ads.json` | Ensemble (tu me les donnes) |
| Déclarations Play Console (annonces, sécurité des données, public cible) | Toi, avec une fiche de réponses que je prépare |
| Publier, lier l'app dans AdMob, attendre l'examen | Toi |

Le détail, avec les pièges, est dans [regies_guide_admob.md](regies_guide_admob.md).

### 3.2 AppLovin MAX : conseillé plus tard, Out of Sight seulement

Médiation d'AppLovin, la plus utilisée dans le jeu mobile. Elle met en concurrence AppLovin, Google, Unity Ads, Meta et
d'autres.

- Pour : les meilleurs prix constatés sur les pubs plein écran dans les pays riches ; les annonceurs AppLovin ne sont
  pleinement accessibles que là ; paiement à 15 jours ; l'adaptateur existe déjà dans Out of Sight.
- Contre : interdit pour les enfants, donc exclu de Painter.io ; un deuxième compte et un formulaire fiscal américain ;
  chaque régie branchée derrière paie séparément avec son propre seuil (100 $ en général) ; il faut quand même tout le
  travail AdMob.
- Quand : plus de 1 000 à 2 000 joueurs actifs par jour, ou un revenu AdMob stable au-dessus de 150 à 200 € par mois.

| Étape | Qui |
|---|---|
| Avoir terminé l'étape AdMob (compte, app approuvée, message RGPD) | Déjà fait à ce stade |
| Créer le compte AppLovin, paiement, formulaire fiscal W-8BEN | Toi |
| Créer les blocs MAX, activer les régies, lier AdMob | Toi, je te guide écran par écran |
| Installer le plugin MAX et les adaptateurs des régies | Claude |
| Compiler et corriger l'adaptateur MAX | Claude |
| Réglages de confidentialité de MAX (flux de consentement) | Claude |
| Test sur téléphone avec le débogueur de médiation | Toi |
| Comparer AdMob et MAX sur tes joueurs pendant 2 à 4 semaines | Ensemble |
| Compléter `app-ads.txt` avec les lignes AppLovin | Claude rédige, Toi mets en ligne |

Détail dans [regies_guide_applovin_max.md](regies_guide_applovin_max.md).

### 3.3 Médiation AdMob : l'autre étape 2, et la seule pour Painter.io

On reste dans le SDK Google et on branche d'autres régies derrière AdMob, depuis le tableau de bord AdMob.

- Pour : aucun changement d'architecture, on garde le même adaptateur ; c'est la seule façon d'ajouter de la concurrence
  dans Painter.io, en se limitant aux régies autorisées pour les enfants (Unity Ads, Liftoff/Vungle, InMobi, Chartboost,
  Digital Turbine).
- Contre : un compte et un seuil de paiement par régie ajoutée ; les annonceurs AppLovin y sont bridés.
- Quand : même déclencheur que MAX. Commencer par une ou deux régies, pas plus.

| Étape | Qui |
|---|---|
| Créer un compte chez la régie ajoutée (par exemple Unity Ads) et y déclarer le jeu | Toi |
| Dans AdMob > Médiation : créer un groupe, ajouter la régie, coller ses identifiants | Toi, je te guide |
| Installer le paquet d'adaptateur Google correspondant dans Unity, résoudre les dépendances Android | Claude |
| Ajouter les lignes de la régie dans `app-ads.txt` | Claude rédige, Toi mets en ligne |
| Vérifier avec l'inspecteur d'annonces de Google sur téléphone | Toi |

Pas de guide séparé : les étapes sont les mêmes pour chaque régie, et la liste exacte des paquets est à vérifier le
jour venu.

### 3.4 Unity LevelPlay : possible, non conseillé

Médiation de Unity (ex ironSource), paquet "Ads Mediation" du registre Unity. C'est l'intégration la plus native.

- Pour : tout se fait dans l'éditeur Unity et le tableau de bord Unity ; Unity Ads est autorisé pour les enfants.
- Contre : les annonceurs AppLovin en sont absents ; le réseau ironSource Ads s'arrête le 31 décembre 2026 ; paiement à
  60 jours ; pas de fenêtre de consentement intégrée, il faut ajouter UMP à la main ; AppLovin a saisi la justice en
  septembre 2026 contre Unity à propos du SDK LevelPlay (accusation rapportée par la presse spécialisée, rien n'est
  jugé, non vérifié sur une source primaire).
- Verdict : à ne choisir que si tu tiens à rester dans l'écosystème Unity.

| Étape | Qui |
|---|---|
| Créer l'organisation et le projet dans le tableau de bord Unity (Grow), déclarer le jeu, noter la clé d'app | Toi |
| Créer les blocs interstitiel et rewarded, activer les régies | Toi |
| Installer le paquet `com.unity.services.levelplay` | Claude |
| Écrire un adaptateur LevelPlay (il n'en existe aucun dans les deux jeux) | Claude |
| Intégrer UMP et transmettre le consentement à LevelPlay | Claude |
| Compte AdMob et message RGPD, nécessaires pour UMP et pour la demande Google | Toi |
| Test avec la suite de test LevelPlay sur téléphone | Toi |
| `app-ads.txt`, déclarations Play Console | Comme pour AdMob |

### 3.5 Unity Ads seul : non

Une seule source d'annonceurs, sans concurrence, et Unity recommande lui-même de passer par LevelPlay. Unity Ads garde
un intérêt comme régie branchée derrière AdMob ou MAX (voir 3.6).

### 3.6 Les régies secondaires : à brancher derrière une médiation, plus tard

Aucune ne s'installe seule. Les étapes sont toujours celles du tableau 3.3 (compte chez la régie, activation dans la
médiation, paquet d'adaptateur, lignes `app-ads.txt`). La répartition est la même : les comptes sont à toi, Unity et les
fichiers sont à moi.

| Régie | Intérêt | Frein principal | Enfants (Painter.io) | Verdict |
|---|---|---|---|---|
| Unity Ads | Forte sur les jeux | Paiement à 60 jours, en dollars, seuil 100 $ | Autorisée | Première à ajouter en étape 2 |
| Liftoff (ex Vungle) | Vidéo plein écran | Paiement à 60 jours | Autorisée | Deuxième candidate |
| Meta Audience Network | Annonceurs Facebook et Instagram | App publiée et vérifiée exigée, seuil 100 $ | Non | Étape 2, Out of Sight |
| Mintegral | Gros volume mondial | **Seuil de paiement de 1 000 $** | Non | Non à petit volume |
| Pangle (TikTok) | Public jeune adulte | Conditions de paiement non vérifiées | Non | Plus tard |
| InMobi, Digital Turbine, Chartboost | Complément | Conditions en partie non vérifiées | Autorisées | Sans intérêt immédiat |
| Moloco | Source d'enchères | Non vérifié | Non | Sans intérêt immédiat |

### 3.7 Les médiations "gérées" (Appodeal, CAS.AI, Yodo1) : non pour l'instant

Elles configurent tout à ta place contre une part du revenu. C'est tentant pour un débutant, mais leurs conditions
actuelles ne sont pas vérifiées, et tu perds la main sur les comptes. AdMob seul est déjà simple.

---

## 4. Synthèse

| Régie | Out of Sight | Painter.io | Quand | Travail restant côté code |
|---|---|---|---|---|
| **Google AdMob** | **Oui** | **Oui** | **Maintenant** | Plugin à installer ; un adaptateur à compiler, un à écrire |
| AppLovin MAX | Oui | Interdit | Quand le trafic existe | Plugin à installer, adaptateur à compiler |
| Médiation AdMob (+ Unity Ads, Liftoff) | Possible | Oui | Quand le trafic existe | Un paquet par régie ajoutée |
| Unity LevelPlay | Possible | Possible | Non conseillé | Tout : plugin, adaptateur, consentement |
| Unity Ads seul | Non | Non | Jamais | |
| Meta, Mintegral, Pangle, autres | Derrière une médiation | Non pour la plupart | Plus tard | Un paquet par régie |

---

## 5. Ce que je peux prendre en charge, et ce qui reste à toi

**Je peux faire, sans rien attendre de toi :**

- Installer le plugin Google Mobile Ads dans les deux projets (registre OpenUPM dans `Packages/manifest.json`) et
  résoudre les dépendances Android.
- Compiler l'adaptateur AdMob de Painter.io et corriger les écarts d'API ; écrire celui d'Out of Sight sur le même modèle.
- Faire tourner le tout avec les identifiants de TEST officiels de Google, déjà présents dans les deux `ads.json`.
- Construire les APK de test.
- Rédiger la politique de confidentialité (français et anglais), le fichier `app-ads.txt`, et la fiche de réponses pour
  la section Sécurité des données de la Play Console.
- Dans Out of Sight : ajouter un bouton rewarded (par exemple "Voir un indice" sur l'écran d'échec), déplacer le bouton
  de confidentialité dans les options, ajouter le réglage d'âge et le plafond de classification des pubs, remettre
  `simulatedEveryLevelEnd` à `false`.
- Ajouter la mesure du revenu par pub affichée, pour connaître ce que rapporte un joueur.

**J'ai besoin d'une information de ta part :**

- Les identifiants AdMob (identifiant d'app et identifiants des blocs) : je les place dans `ads.json` et dans les
  réglages du plugin. Ils ne sont pas secrets, ils sont lisibles dans l'APK.
- L'adresse du site où seront publiés la politique de confidentialité et `app-ads.txt`.
- Tes coordonnées de contact à faire figurer dans la politique de confidentialité.
- Le mot de passe de la clé de signature : tu la crées toi-même dans Unity (je te guide), je ne dois pas le connaître.

**Je ne peux pas faire, c'est forcément toi :**

- Créer les comptes (Google Play, AdMob, AppLovin), accepter leurs contrats, fournir pièce d'identité, adresse,
  coordonnées bancaires et formulaires fiscaux.
- Créer le statut juridique (micro-entreprise) et faire les déclarations.
- Publier le message RGPD, remplir les déclarations de la Play Console, envoyer le jeu en test puis en production.
- Recruter les 12 testeurs du test fermé, si ton compte Play est personnel et récent.
- Tester sur un vrai téléphone : aucun SDK publicitaire ne tourne dans l'éditeur ni dans un build Windows.

Pour Painter.io, tu m'as demandé de me limiter au code et à une compilation rapide : je m'y tiens, les builds et les
tests sont à toi sauf demande contraire.

---

## 6. Le parcours conseillé pour débuter

Les deux colonnes avancent en parallèle : pendant que tu ouvres les comptes, je fais la partie technique avec les pubs
de test, qui ne demandent aucun compte.

| Phase | Toi | Claude |
|---|---|---|
| **1. Décider** | Public d'Out of Sight (13 ans et plus conseillé) ; quel jeu sort en premier ; nom définitif de Painter.io (l'identifiant Android ne se change plus après publication) | |
| **2. Préparer** | Micro-entreprise ; compte Google Play (25 $) ; compte AdMob ; un site pour la politique de confidentialité | Plugin AdMob dans Painter.io, adaptateur compilé, pubs de test |
| **3. Vérifier** | Installer l'APK de test, voir une pub de test s'afficher et se fermer, vérifier que le jeu et le son reprennent | Même travail sur Out of Sight : adaptateur AdMob, réglage d'âge, bouton rewarded ; textes légaux |
| **4. Brancher** | Créer les blocs dans AdMob, publier le message RGPD, me donner les identifiants ; mettre en ligne politique et `app-ads.txt` | Vrais identifiants dans `ads.json` ; build de publication (AAB signé) |
| **5. Publier** | Play Console : déclarations, test fermé si exigé (12 testeurs, 14 jours), production ; lier l'app dans AdMob et attendre l'examen | Corrections au fil des retours |
| **6. Mesurer** | Regarder le revenu AdMob et le nombre de joueurs pendant quelques semaines | Mesure du revenu par joueur ; réglage de la fréquence dans `ads.json` |
| **7. Plus tard** | Si le trafic dépasse 1 000 à 2 000 joueurs par jour : compte AppLovin (Out of Sight) ou Unity Ads en médiation (Painter.io) | Adaptateur MAX ou paquets de médiation, test comparatif |

Les délais qui ne dépendent pas de nous : le test fermé de 14 jours pour un compte Play personnel créé après le
13 novembre 2023, l'examen de l'app par AdMob (2 à 3 jours en général), la vérification d'identité et d'adresse par
Google avant le premier paiement.

### Les pièges du débutant

- **Ne jamais toucher ses propres vraies pubs.** Google suspend les comptes pour clics invalides. Pendant tout le
  développement, on utilise les identifiants de test ; ensuite, on déclare son téléphone comme appareil de test dans AdMob.
- **Le type de compte de paiement AdMob (particulier ou entreprise) ne se change pas facilement après coup.** Régler la
  question du statut avant de créer le profil de paiement.
- **L'identifiant Android est définitif** une fois le jeu publié, et AdMob y rattache l'app.
- **Un test réussi dans l'éditeur ne prouve rien** pour le téléphone. Le seul test valable est sur un appareil.
- **Ne pas multiplier les régies.** Chacune paie à part, avec son seuil : quatre régies à 100 $ de seuil, c'est un
  premier paiement repoussé de plusieurs mois.
- **Trop de pubs fait fuir les joueurs** plus vite que cela ne rapporte. Garder les fréquences actuelles au lancement.
- **Le revenu attendu est modeste** : de l'ordre de 17 à 55 $ par mois pour 100 joueurs actifs par jour (estimation du
  document de décision, A.8). Le levier principal reste le nombre de joueurs et leur fidélité.

---

## 7. Ce que j'attends de toi pour démarrer

1. Le feu vert pour installer le plugin AdMob dans Painter.io et compiler l'adaptateur (aucun compte nécessaire).
2. Le public d'Out of Sight : 13 ans et plus, ou tous âges comme Painter.io.
3. Le jeu que tu veux publier en premier.
