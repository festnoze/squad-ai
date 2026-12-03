# Régies publicitaires et acquisition d'utilisateurs : document de décision

Date de rédaction : 2026-12-01. Toutes les sources ont été consultées le 2026-12-01 (liste en fin de document).

Périmètre : développeur indépendant en France, jeux mobiles Unity 6.3, Android d'abord (APK), iOS possible plus tard, builds Windows pour les tests, aucune pub publiée à ce jour. Jeux concernés : Painter.io (`c:\Dev\squad-ai\Brainstorming\games\painter_io`, portrait, manches contre 3 bots sur un pays (15 minutes au plus, souvent bien moins), écran de résultats, campagne de 46 pays) et Out of Sight (`c:\Dev\squad-ai\Brainstorming\games\out_of_sight`, infiltration, 30 niveaux, paysage).

Conventions de lecture :

- **Fait** : affirmation suivie d'une référence `[Sxx]` (lien cliquable, détail dans la section Sources) et de la date de la donnée.
- **Estimation** : mon propre calcul ou jugement, signalé comme tel. À remplacer par vos mesures dès que vous en avez.
- **Non vérifié** : je n'ai pas pu confirmer l'information sur une source primaire. Ne pas la traiter comme acquise.
- Les montants des sources sont en dollars US ; je ne les convertis pas.
- "Via extrait de recherche" : le chiffre vient du résumé d'une page officielle renvoyé par le moteur de recherche, la page elle-même n'ayant pas pu être lue en entier.

---

## 0. Résumé : ce que je recommande

### Partie A, héberger des pubs (monétisation)

1. **Intégrer d'abord Google AdMob seul** (plugin Google Mobile Ads pour Unity + SDK UMP pour le consentement), avec deux formats : interstitiel en fin de manche ou de niveau, et vidéo récompensée (rewarded) sur action volontaire du joueur. Raisons : le compte AdMob est de toute façon obligatoire pour les autres options (enchères Google dans MAX, message de consentement), un seul compte, un seul seuil de paiement (70 €, payé en euros vers le 21 du mois), consentement RGPD gratuit et certifié, gestion native des publics jeunes. À faible trafic, l'écart d'eCPM entre médiations n'est pas mesurable (estimation).
2. **Ajouter une médiation plus tard**, quand le trafic le justifie (ordre de grandeur : au-delà de 1 000 à 2 000 utilisateurs actifs par jour, ou quand le revenu mensuel dépasse nettement les seuils de paiement cumulés) : soit AppLovin MAX (l'adaptateur existe déjà dans Out of Sight, jamais compilé), soit la médiation AdMob avec AppLovin, Unity Ads, Meta et Liftoff en enchères. Trancher par un test A/B, pas par les benchmarks. Attention : chaque régie paie séparément avec son propre seuil (100 $ chez AppLovin, Unity, Meta ; 1 000 $ chez Mintegral), donc multiplier les régies à petit volume retarde les paiements.
3. **Ne pas commencer par Unity LevelPlay** malgré son intégration très native dans Unity : la demande AppLovin n'y est pas disponible, le réseau ironSource Ads s'arrête le 31 décembre 2026, et le paiement est à 60 jours.
4. **Formats** : pas de bannière pendant le jeu (faible valeur, risque de clics accidentels avec un pilotage au pouce), pas de pub au lancement. Painter.io : un interstitiel au plus toutes les 2 manches et jamais dans les 2 ou 3 premières ; rewarded pour un bonus de départ ou un doublement de récompense. Out of Sight : garder les règles de fréquence déjà codées, ajouter un rewarded "indice" ou "passer le niveau", et miser davantage sur l'achat "Supprimer les pubs" que sur la pub (30 niveaux = peu d'impressions par joueur).
5. **Revenu réaliste (estimation)** : environ 0,006 à 0,018 $ par utilisateur actif et par jour en France sur Android, soit environ 17 à 55 $ par mois pour 100 utilisateurs actifs quotidiens, et environ 170 à 550 $ par mois pour 1 000. Détail du calcul en A.8.
6. **Avant tout** : régler le statut juridique (micro-entreprise), l'âge cible déclaré dans la Play Console, la politique de confidentialité en ligne, le fichier app-ads.txt, et, pour un compte Play personnel récent, le test fermé à 12 testeurs pendant 14 jours.

### Partie B, faire la pub de mes jeux (acquisition)

1. **La pub payante ne sera pas rentable à ce stade** pour un jeu financé par la pub : la valeur d'un joueur (quelques centimes) est très inférieure au coût par installation en Europe de l'Ouest (0,60 à 1,50 $ sur Android pour du casual, source tierce). L'achat d'installations sert à **mesurer** (rétention, revenu par joueur), pas à gagner de l'argent.
2. **Ordre conseillé** : (a) gratuit d'abord : fiche de store soignée, vidéos courtes (TikTok, Reels, Shorts), promotion croisée entre vos jeux, build web de Painter.io sur CrazyGames, Poki ou itch.io, pré-inscription Google Play ; (b) ensuite un test payant de 200 à 400 € sur **une seule campagne Google App campaigns Android** (suivi des installations sans outil tiers, budget quotidien libre) ; (c) ne passer à l'échelle que si la valeur vie mesurée dépasse le coût par installation avec une marge (règle : coût par installation inférieur à 30 à 70 % de la valeur vie).
3. **À éviter au début** : Unity Ads, AppLovin, Mintegral, Moloco, Liftoff en acquisition (outil de mesure tiers obligatoire ou budgets quotidiens recommandés de plusieurs centaines de dollars), et TikTok Ads en payant (minimum 50 $ par jour et par campagne). Apple Search Ads seulement le jour où il y a une version iOS.

### Partie C, l'existant dans Out of Sight

Une couche publicitaire complète et propre existe déjà, **sans aucun SDK installé** : interstitiel automatique en fin de niveau avec règles de fréquence, fournisseur simulé pour le développement, adaptateur AppLovin MAX écrit mais jamais compilé, achat "Supprimer les pubs", bouton de confidentialité. Manquent : un vrai SDK, un adaptateur AdMob, un usage du rewarded, la gestion de l'âge, iOS. Détail en partie C.

### Partie G, ce qui est maintenant en place dans Painter.io (ajout du 2026-12-01)

La publicité est intégrée dans Painter.io sur le même modèle, **avec une pub simulée et sans SDK** : interstitiel à la sortie de l'écran de résultats avec règles de fréquence, deux vidéos récompensées (crédit bonus après une victoire, adversaires plus faciles après une défaite), bouton de confidentialité dans les options, adaptateur AdMob écrit mais jamais compilé. Détail en partie G.

### Ce que je n'ai pas pu vérifier (les plus importants)

Conditions de paiement de Pangle, InMobi et DT Exchange ; minimums d'entrée exacts d'AppLovin, Mintegral, Moloco et Liftoff côté annonceur ; partages de revenus de CrazyGames et Poki ; coût par installation par canal publicitaire et par pays pour le casual en 2026 (aucune source publique récente et ventilée) ; eCPM propres à la France en 2026 (seulement des moyennes "Europe") ; taux de cotisations URSSAF 2026 ; règles exactes du statut "trader" (commerçant) de Google Play. Liste complète en section E.

### Synthèse par régie, dans les deux rôles

Ce tableau ne contient aucune donnée nouvelle : il rassemble, régie par régie, les conclusions des parties A (héberger des pubs) et B (faire sa pub), où se trouvent les sources et les réserves.

| Acteur | Rôle 1 : héberger ses pubs dans mes jeux | Rôle 2 : y acheter de la pub pour mes jeux | Verdict pour un développeur solo |
|---|---|---|---|
| **Google** | AdMob : plugin Unity unique, consentement UMP gratuit et certifié, autocertifié Familles, seuil de 70 € payé vers le 21 du mois | Google App campaigns : pas de minimum imposé, installations Play comptées sans outil tiers, budget conseillé de 50 fois le CPI cible par jour | **Premier choix dans les deux rôles** |
| **AppLovin** | MAX : médiation en enchères, demande AppLovin complète, paiement à 15 jours, seuil de 100 $, interdit pour les enfants | AppLovin Ads : libre-service ouvert depuis le 2026-06-29, conçu pour des budgets quotidiens élevés, mesure tierce en pratique indispensable | Rôle 1 : deuxième étape, quand le trafic existe. Rôle 2 : non au début |
| **Unity** | LevelPlay et Unity Ads : très intégré à Unity, Unity Ads autocertifié Familles, paiement à 60 jours, demande AppLovin absente, arrêt du réseau ironSource Ads le 2026-12-31 | Unity Ads : outil de mesure tiers obligatoire, 500 $ par jour recommandés | Rôle 1 : pas en premier ; Unity Ads comme source derrière une médiation. Rôle 2 : non |
| **Meta** | Audience Network : enchères seulement, via une médiation approuvée, app publiée exigée, seuil de 100 $ | Meta Ads (Facebook, Instagram) : pas de minimum universel, apprentissage gourmand en volume | Rôle 1 : source à ajouter en étape 2. Rôle 2 : deuxième canal, après Google |
| **TikTok** | Pangle : adaptateur de médiation, conditions de paiement non vérifiées, pas dans la liste Familles | TikTok Ads : plus de 50 $ par jour et par campagne | Rôle 1 : plus tard, si le public s'y prête. Rôle 2 : non en payant ; oui en vidéos gratuites |
| **Mintegral** | Adaptateur de médiation ; seuil de paiement de 1 000 $ | Paiement avant lancement, dépôt minimum non publié | Non dans les deux rôles à petit volume |
| **Liftoff (ex Vungle)** | Adaptateur de médiation, vidéo plein écran, paiement à 60 jours, Vungle autocertifié Familles | Service surtout géré, pas de minimum publié | Rôle 1 : source possible en étape 2. Rôle 2 : non |
| **Moloco** | Source d'enchères via une médiation | 300 $ par jour selon des guides tiers (non vérifié) | Non dans les deux rôles au début |
| **Chartboost, InMobi, Digital Turbine** | Adaptateurs de médiation, autocertifiés Familles, conditions en partie non vérifiées | Non étudiés côté annonceur | Sans intérêt immédiat |
| **Apple** | Sans objet (pas de régie à intégrer) | Apple Ads : iOS uniquement, aucune création à produire | Seulement le jour où il y a une version iOS |
| **Portails web (CrazyGames, Poki, itch.io)** | Ils monétisent eux-mêmes le jeu web et reversent une part (pourcentages non publiés) | Distribution gratuite : ils apportent des joueurs sans achat de pub | **À faire tôt** pour Painter.io, si le build web tient les limites de taille |

Lecture rapide : une seule société est le bon point de départ des deux côtés, Google (AdMob pour gagner, App campaigns pour mesurer). Tout le reste vient après, et dans l'ordre : médiation (AppLovin MAX ou médiation AdMob) côté revenus quand le trafic existe ; Meta côté acquisition quand la valeur d'un joueur est mesurée et dépasse son coût.

---

## 1. Lexique

| Terme | Signification |
|---|---|
| SDK | Kit de développement (software development kit) : la bibliothèque d'une régie à intégrer dans le jeu. |
| UPM, OpenUPM | Gestionnaire de paquets de Unity (Unity Package Manager), et registre public de paquets tiers. |
| Test A/B | Comparer deux configurations sur deux moitiés de joueurs tirées au hasard, au même moment. |
| Régie (ad network) | Société qui vend l'espace publicitaire de votre jeu à des annonceurs et vous reverse une part. |
| Médiation | Couche logicielle qui met plusieurs régies en concurrence pour chaque affichage. Trois grandes : AdMob (Google), MAX (AppLovin), LevelPlay (Unity). |
| Bidding (enchères in-app) | Les régies enchérissent en temps réel pour chaque affichage. Remplace la "waterfall" (cascade de régies appelées dans un ordre fixe avec des prix planchers). |
| eCPM | Revenu effectif pour 1 000 affichages de pub (effective cost per mille). |
| Fill rate | Part des demandes de pub réellement servies. |
| DAU | Utilisateurs actifs par jour (daily active users). |
| ARPDAU | Revenu moyen par utilisateur actif et par jour. |
| Interstitiel | Pub plein écran affichée à une transition. |
| Rewarded | Vidéo récompensée : le joueur choisit de la regarder en échange d'un bonus. |
| App open | Pub plein écran affichée à l'ouverture ou au retour dans l'app. |
| IAP | Achat intégré (in-app purchase). |
| CPI | Coût par installation (cost per install) payé par un annonceur. |
| CPM, CTR, IPM | Coût pour 1 000 affichages, taux de clic, installations pour 1 000 affichages. |
| LTV | Valeur vie d'un joueur : revenu total qu'il rapporte (lifetime value). |
| ROAS | Retour sur dépense publicitaire (revenu divisé par dépense), souvent mesuré à 7 ou 30 jours (D7, D30). |
| D1, D7, D30 | Rétention : part des joueurs encore actifs 1, 7 ou 30 jours après l'installation. |
| UA | Acquisition d'utilisateurs (user acquisition). |
| ASO | Optimisation de la fiche de store (app store optimization). |
| MMP | Partenaire de mesure mobile (mobile measurement partner) : outil tiers qui attribue chaque installation à une campagne (AppsFlyer, Adjust, Singular, Tenjin, Kochava). |
| SKAdNetwork (SKAN) | Système d'attribution anonymisé d'Apple sur iOS. |
| ATT | App Tracking Transparency : la fenêtre iOS "Autoriser le suivi ?". |
| RGPD, ePrivacy | Règlement européen sur les données personnelles, et directive qui impose le consentement avant de lire ou d'écrire un identifiant sur l'appareil. |
| CMP | Plateforme de gestion du consentement (consent management platform) : la fenêtre de consentement. |
| TCF | Transparency and Consent Framework de l'IAB Europe : format standard du consentement transmis aux régies. |
| UMP | User Messaging Platform : le SDK de consentement gratuit de Google. |
| EEE | Espace économique européen. |
| COPPA | Loi américaine sur la vie privée des enfants de moins de 13 ans. |
| app-ads.txt | Fichier texte publié sur votre site, qui liste les régies autorisées à vendre votre inventaire. |
| EDM4U | External Dependency Manager for Unity : outil qui résout les dépendances Android et iOS des SDK. |
| DSA | Digital Services Act, règlement européen sur les services numériques. |
| DES | Déclaration européenne de services (douane française). |

---

# PARTIE A. Héberger des pubs dans mes jeux

## A.1 Ce qui a changé récemment (à connaître avant de choisir)

| Changement | Date | Conséquence pratique | Source |
|---|---|---|---|
| Arrêt du réseau ironSource Ads (la médiation LevelPlay continue) | Demande directe arrêtée le 30 avril 2026 ; l'exchange et le SDK cessent de servir le 31 décembre 2026 | Sur LevelPlay, la demande "maison" est désormais Unity Ads | [S9] |
| LevelPlay 9 : API renommée de `IronSource` vers `LevelPlay`, anciennes API supprimées | 9.0.0 le 2025-09-22 ; 9.6.0 le 2026-11-10 | Les tutoriels antérieurs à fin 2025 ne compilent plus | [S10] |
| SDK Google Mobile Ads "Next-Gen" disponible pour Unity (Android) | 2026-06-08, plugin 11.1.0 | Option à cocher dans les réglages du plugin ; tout nouveau développement Android de Google cible ce SDK | [S12] |
| Nouveau réglage d'âge `AgeRestrictedTreatment` (Child, Teen, Unspecified) ; les anciens drapeaux enfants sont marqués dépréciés | Constaté le 2026-12-01 | Utiliser le nouveau réglage dans tout nouveau code | [S13] |
| TCF v2.3 obligatoire pour les chaînes de consentement créées à partir du 1er mars 2026 | 2026-03-01 | Utiliser une version à jour de la CMP (UMP 4.x) | [S21] |
| AppLovin interdit son SDK pour les enfants et pour les apps soumises à la politique Familles | Constaté le 2026-12-01 (changement daté de fin 2024 par des sources tierces) | MAX est exclu si le public cible inclut des enfants | [S15], [S60] |
| AppLovin bloque la création de nouvelles lignes "waterfall" pour les apps qui n'utilisent pas MAX ; son enchère reste disponible sur AdMob, pas sur LevelPlay | Rapporté le 2026-11-16, non annoncé officiellement | La demande AppLovin n'est pleinement accessible que dans MAX | [S29] |
| Règle COPPA révisée (États-Unis) | En vigueur le 2025-06-23, conformité exigée au 2026-04-22 (sources secondaires) | Concerne les apps qui visent des enfants | [S59] |
| Parts de revenu publicitaire par régie (jeu de données Tenjin, T3 2026) | T3 2026 | Android : AppLovin 29 %, AdMob 22 %, Unity Ads 13 %, Mintegral 11 %, Pangle 8 %. iOS : AppLovin 53 %, Unity Ads 14 %, Mintegral 11 %, Moloco 6 %, AdMob 4 % | [S2] |
| Mouvement de gros éditeurs vers la médiation AdMob (Voodoo, Azur Games avec +23 % d'ARPDAU annoncé, Fingersoft, Ubisoft) | Article du 15 janvier (année non affichée sur la page, 2026 d'après le titre) | Aucune médiation n'est "la meilleure" pour tous ; il faut tester | [S4] |

Limite : les parts Tenjin décrivent le jeu de données de Tenjin, pas tout le marché [S2].

## A.2 Les trois médiations comparées

| Critère | Google AdMob (seul ou en médiation) | AppLovin MAX | Unity LevelPlay (ex ironSource) |
|---|---|---|---|
| Nature | Régie + médiation (enchères et waterfall) | Médiation en enchères + régie AppLovin | Médiation en enchères + régie Unity Ads |
| Paquet Unity | `com.google.ads.mobile` via OpenUPM ou `.unitypackage` (exemple de version dans la doc : 11.7.0) [S11] | Installeur `.unitypackage` qui ajoute les registres UPM ; Integration Manager dans l'éditeur [S14] | Paquet "Ads Mediation" (`com.unity.services.levelplay`) du registre Unity, 9.6.0 au 2026-11-10 [S10] |
| Version Unity minimale | 2019.4, recommandé 2022.2 ou plus [S11] | 2019.4 [S14] | Non indiquée dans le journal des versions [S10] |
| Android | API minimale 24, cible 35 ou plus ; dépendances `play-services-ads` 25.5.0 et UMP 4.0.0 [S11] | Jetifier à activer dans EDM4U [S14] | Cible et compilation en API 36 depuis la 9.3.0 [S10] |
| iOS | Xcode 16, iOS 13, CocoaPods [S11] | CocoaPods [S14] | Xcode 26 et iOS 13 minimum depuis la 9.5.0 [S10] |
| Adaptateurs d'autres régies | Paquets de médiation Google par régie | Integration Manager (liste dans l'éditeur) | Network Manager ; Unity Ads installé par défaut depuis la 8.7.0 [S10] |
| Demande AppLovin | Enchère disponible, plus de nouvelles lignes waterfall [S29] | Complète | Absente [S29] |
| Consentement RGPD | UMP inclus dans le plugin, messages créés dans AdMob, certifié TCF (CMP ID 300) [S20] | "Si vous utilisez la CMP de Google (UMP), MAX gère l'intégration" ; sinon à faire soi-même [S15] | Pas de CMP intégrée à ma connaissance : il faut UMP ou une autre CMP, puis LevelPlay lit le consentement (non vérifié dans la doc Unity ; le SDK journalise la chaîne TCF depuis la 7.8.0) |
| Enfants et public mixte | SDK autocertifié Familles (version 19.0.0 ou plus) [S19], réglage d'âge [S13] | Interdit pour les enfants et les apps Familles [S15] | Unity Ads est autocertifié Familles (4.0.1 ou plus) [S19] ; il faut signaler à Unity les apps dirigées vers les enfants [S8] |
| App publiée exigée | Oui pour sortir du service limité : app publiée, liée à un store pris en charge, compte vérifié, examen de 2 à 3 jours en général [S23] ; app-ads.txt pour les apps créées après janvier 2025 (via extrait de recherche de l'aide AdMob) | Non indiqué dans la doc d'intégration [S14] ; pas de seuil de trafic trouvé (non vérifié) | Non vérifié |
| Paiement | Vers le 21 du mois suivant, seuil 70 € (100 $), virement [S5], [S6] | Le 15 du mois suivant ("NET15") [S16] ; seuil de 100 $ selon une page d'aide AppLovin (via extrait de recherche) | Dans les 60 jours après la fin du mois ; seuil de 100 $ pour Unity Ads [S7], [S8] |
| Qui paie quoi | Google paie la demande Google ; chaque régie ajoutée en médiation paie sa part séparément | AppLovin paie la demande AppLovin ; Google et les autres paient séparément | Unity paie Unity Ads ; les autres régies paient séparément |

Points de douleur connus avec Unity 6 (expérience générale, non sourcée, à prendre comme liste de vérifications) :

- Résolution des dépendances Android par EDM4U : conflits de versions entre adaptateurs, classes dupliquées, versions de Gradle et de Kotlin imposées par un SDK. Résoudre après chaque ajout d'adaptateur et garder les fichiers Gradle personnalisés sous contrôle de version.
- Les SDK publicitaires ne tournent pas dans un build Windows. Prévoir un fournisseur simulé pour tester le déroulé (Out of Sight en a un, voir partie C).
- Un test dans l'éditeur ne prouve rien pour le build Android : toujours vérifier sur un téléphone, avec les identifiants de test de la régie, jamais avec les vrais (cliquer sur ses propres pubs peut faire suspendre le compte).
- Chaque SDK ajoute plusieurs mégaoctets et du temps de démarrage. Avec AdMob seul, la taille reste contenue.

## A.3 Les autres régies (à brancher derrière une médiation)

Aucune de ces régies n'est un premier choix pour un développeur solo : elles s'ajoutent comme sources de demande dans AdMob, MAX ou LevelPlay.

| Régie | Intérêt | Intégration | Conditions et paiement | Enfants (liste Familles Google [S19]) |
|---|---|---|---|---|
| Unity Ads | 13 à 14 % des revenus pub du jeu de données Tenjin au T3 2026 [S2] ; forte sur les jeux | Adaptateur dans les trois médiations | 60 jours, seuil 100 $ [S7] ; paiement en dollars uniquement (via extrait de recherche de l'aide Unity) | Autocertifié (4.0.1 ou plus) |
| Meta Audience Network | Demande Facebook et Instagram | Enchères uniquement via une médiation approuvée ; réservé aux apps présentes sur Google Play ou l'App Store ; vérification de propriété de l'app ; app-ads.txt exact [S17], [S18] | Seuil 100 $, versement vers le 21 du mois (via extrait de recherche de l'aide Meta [S18]) | Pas dans la liste |
| Mintegral | 11 % des revenus pub Tenjin sur les deux plateformes au T3 2026 [S2] | Adaptateur dans les trois médiations | **Seuil de 1 000 $**, paiement sous 45 jours après demande et confirmation (conditions éditeur du 2026-04-29, via extrait de recherche [S26]) : inadapté à un petit volume | Pas dans la liste |
| Liftoff Monetize (ex Vungle) | Vidéo plein écran | Adaptateur dans les trois médiations | Dans les 60 jours après la fin du mois ; minimum fixé par le prestataire de paiement selon le moyen choisi (via extrait de recherche de l'aide Liftoff [S28]) | Vungle autocertifié (6.10.4 ou plus) |
| InMobi | Demande Asie et monde | Adaptateur | Non vérifié (les sources tierces se contredisent : 50 à 300 $, 30 à 60 jours) | Autocertifié (10.5.5 ou plus) |
| Pangle (TikTok) | 8 % des revenus pub Android Tenjin au T3 2026 [S2] | Adaptateur | Non vérifié | Pas dans la liste |
| Digital Turbine (DT Exchange) | Exchange programmatique | Adaptateur | Non vérifié | Autocertifié (8.2.1 ou plus) |
| Chartboost | Historique du jeu mobile | Adaptateur ; examen de l'app par Chartboost | Seuil 75 $ (300 $ par virement international), payé au plus tard le dernier jour du deuxième mois suivant (doc Chartboost, via extrait de recherche [S27]) | Autocertifié (9.1.1 ou plus) |
| Moloco | Source d'enchères ; des éditeurs rapportent +8 à +15 % sur la vidéo quand elle est ajoutée [S4] | Via la médiation | Non vérifié | Pas dans la liste |
| Amazon Publisher Services | Première en revenus bannière aux États-Unis et en UE selon [S4] | Sur invitation uniquement [S4] | Non vérifié | Non vérifié |
| Kidoz, SuperAwesome | Régies spécialisées enfants | SDK dédiés | Non vérifié | Autocertifiés (Kidoz 8.9.4, SuperAwesome 8.4.3 ou plus) |

Autres acteurs cités fin 2026, sans intérêt immédiat pour un solo : CloudX (nouvel entrant fondé par les créateurs de MoPub et de MAX), X3M, HyperBid de GameAnalytics, FairBid de Digital Turbine [S4]. Il existe aussi des médiations "gérées" (Appodeal, CAS.AI, Yodo1) qui prennent la configuration en charge contre une part du revenu ; leurs conditions actuelles sont non vérifiées.

## A.4 Ce que ça paie : les eCPM

Avertissement : les sources divergent d'un facteur 2 ou plus pour un même marché, selon qu'elles couvrent seulement les jeux, la longue traîne, des moyennes ou des pics [S1]. Aucune source publique de 2026 ne donne un eCPM propre à la France par format. Utiliser ces chiffres comme garde-fous, pas comme objectifs.

### Par région et par système (moyennes lues sur graphiques, approximatives)

Source : rapport Appodeal, données d'octobre à décembre 2024, plus de 100 000 apps, repris par Playio le 2026-10-05 [S1].

| Région | Rewarded iOS | Rewarded Android | Interstitiel iOS | Interstitiel Android |
|---|---|---|---|---|
| Amérique du Nord | ~13,6 $ | ~9,0 $ | ~10,4 $ | ~9,6 $ |
| **Europe** | **~8,9 $** | **~5,1 $** | **~5,3 $** | **~3,6 $** |
| Asie-Pacifique | ~7,5 $ | ~8,2 $ | ~5,3 $ | ~5,5 $ |
| Moyen-Orient | ~8,4 $ | ~2,4 $ | ~3,3 $ | ~1,6 $ |
| Amérique latine | ~3,4 $ | ~1,8 $ | ~2,2 $ | ~1,3 $ |

### Autres points de repère

| Donnée | Valeur | Date et source |
|---|---|---|
| Rewarded, jeux casual Android, "UE et Amérique du Nord" | 8,90 $ | S1 2025, TopOn, repris par [S31] |
| Rewarded, jeux casual Android, Amérique latine | 2,18 $ | S1 2025, TopOn, repris par [S31] |
| Rewarded, jeux casual Android, Asie du Sud-Est | 1,64 $ | S1 2025, TopOn, repris par [S31] |
| Rewarded, jeux casual Android, Asie du Sud et Inde | 0,10 $ | S1 2025, TopOn, repris par [S31] |
| Interstitiel Android en Inde | 0,47 $ | S1 2025, TopOn, repris par [S31] |
| Fourchettes "Tier 1" (pays riches) : rewarded 15 à 30 $, interstitiel 5 à 8 $, bannière 0,5 à 1,5 $ | | Septembre 2025, Playwire, méthode non publiée, repris par [S1] |
| Fourchettes mondiales : rewarded 8 à 18 $, interstitiel 2,5 à 5 $, bannière 0,2 à 0,8 $ | | Septembre 2025, Playwire, repris par [S1] |
| Bannière Amérique du Nord | ~0,4 $ (iOS), ~0,5 $ (Android) | T4 2024, Appodeal, repris par [S1] |
| App open, pic annuel aux États-Unis | 10,51 $ (mars 2024) | MonetizeMore, repris par [S1] ; aucun chiffre européen trouvé |
| France, Android : rewarded 4,69 $, interstitiel 3,14 $ | | Juin 2023, Statista, cité par l'étude interne [S53] ; non revérifié |
| Saisonnalité : le quatrième trimestre est typiquement 20 à 40 % au-dessus du premier | | Mai 2026, AdReact, repris par [S45] |
| Répartition dans les jeux casual : interstitiel 29 % des affichages et 44 % du revenu ; rewarded 21 % et 39 % ; bannière 37 % et 6,5 % | | S1 2025, TopOn, repris par [S45] |

Lecture : la France et l'Allemagne sont en général sous les meilleurs pays (États-Unis) ; le rewarded est le format le mieux payé, la bannière le moins bien ; l'Android européen paie environ 40 % de moins que l'iOS européen en rewarded (calcul sur le tableau Appodeal).

## A.5 Paiement et statut pour un développeur français

### Délais et seuils (rappel)

| Régie | Délai | Seuil | Moyens | Source |
|---|---|---|---|---|
| AdMob | Gains arrêtés le 3, paiement émis le 21 du mois suivant, jusqu'à 7 jours ouvrés pour un virement | 70 € ; choix du moyen de paiement à partir de 10 € ; vérification d'identité et d'adresse | Virement (EFT), virement international | [S5], [S6] |
| AppLovin | Le 15 du mois suivant | 100 $ (via extrait de recherche) ; minimums et frais par moyen de paiement dans le tableau de bord | Virement, PayPal, chèque selon les pays (via extrait de recherche) | [S16] |
| Unity Ads / LevelPlay | Dans les 60 jours après la fin du mois | 100 $ ; Unity peut fixer un seuil par compte | Non précisé | [S7], [S8] |
| Meta Audience Network | Vers le 21 du mois suivant | 100 $ | Non vérifié | [S18] |
| Mintegral | 45 jours après demande | 1 000 $ | Non vérifié | [S26] |
| Chartboost | Fin du deuxième mois suivant | 75 $ (300 $ par virement) | Non vérifié | [S27] |
| Liftoff | 60 jours après la fin du mois | Selon le moyen de paiement | Via Tipalti | [S28] |

Signal faible à connaître : des fils du forum Unity d'octobre 2026 décrivent des paiements LevelPlay restés "en cours" plusieurs mois après l'échéance. C'est anecdotique, pas une information officielle (via extrait de recherche).

### Statut juridique et fiscal (à valider avec l'URSSAF ou un expert-comptable)

Je ne suis pas conseiller fiscal ; les points ci-dessous viennent d'un article de cabinet d'expertise comptable du 2026-06-21 [S46] et de pages publiques, et sont à confirmer.

- **Un statut est nécessaire** pour encaisser des revenus publicitaires réguliers. La micro-entreprise suffit tant que les revenus restent modestes [S46].
- **Nature des revenus** : la publicité (AdMob et régies) relève "le plus souvent" des BIC (bénéfices industriels et commerciaux), comme la diffusion d'un produit standardisé [S46].
- **Plafond de chiffre d'affaires** de la micro-entreprise pour les prestations de services : 83 600 € sur 2026 à 2028 [S46].
- **TVA** : les seuils de franchise en base restent inchangés en 2026, soit 37 500 € pour les prestations de services, le projet de seuil unique à 25 000 € ayant été abandonné (via extrait de recherche, [S47]). Même en franchise, une prestation facturée à une entreprise d'un autre pays de l'UE (Google Ireland pour AdMob) demande un **numéro de TVA intracommunautaire**, relève de l'autoliquidation par le client, et doit figurer dans une **DES** déposée auprès de la douane, sans seuil [S46].
- **Régies américaines** (AppLovin, Unity, Liftoff) : client hors UE. Elles demandent en général un formulaire fiscal américain (W-8BEN pour un particulier, W-8BEN-E pour une société, cité par l'étude interne [S53]) ; non vérifié sur source primaire.
- **Ventes sur les stores** : Google et Apple collectent la TVA du consommateur ; votre chiffre d'affaires est le montant net reversé ; commission de 15 à 30 % [S46].
- **Cotisations sociales** de la micro-entreprise : ordre de grandeur 21 à 26 % du chiffre d'affaires selon la catégorie, non vérifié pour 2026 (la page officielle n'a pas pu être lue).
- **Google Play** : frais d'inscription d'environ 25 $ une fois, Apple 99 $ par an [S46]. Un compte Play **personnel** créé après le 13 novembre 2023 doit faire tourner un test fermé avec au moins 12 testeurs inscrits en continu pendant 14 jours avant de demander l'accès à la production ; les comptes d'organisation n'y sont pas soumis [S22].
- **Statut "trader" (commerçant) du DSA** : des sources tierces indiquent que tout développeur Play doit se déclarer commerçant ou non, et que les coordonnées d'un commerçant (adresse, téléphone, e-mail) sont affichées sur la fiche du store dans l'UE. Un jeu monétisé par la pub relève très probablement du statut commerçant. Détails et échéances non vérifiés sur la page officielle [S65]. Conséquence pratique : prévoir une adresse professionnelle (domiciliation) si vous ne voulez pas afficher votre adresse personnelle.

## A.6 Les conditions : consentement, pubs personnalisées, enfants

### Pubs personnalisées ou non : la différence et ce qu'elle vaut

- **Personnalisée** : ciblée grâce à l'identifiant publicitaire et au profil de l'utilisateur. Exige le consentement dans l'EEE.
- **Non personnalisée** : ciblée sur le contexte (app, pays, heure), mais elle utilise encore l'identifiant pour le plafonnement de fréquence et la mesure, donc **elle exige aussi le consentement** au stockage et à l'accès sur l'appareil [S20] (via extrait de recherche).
- **Limitée (limited ads)** : aucune lecture d'identifiant. C'est ce qui reste quand l'utilisateur refuse tout : plafonnement, mesure de conversion et portée unique sont désactivés, les campagnes AdMob ne sont pas servies, et la demande programmatique ne participe que si l'option "programmatic limited ads" est activée [S21].

Ce que ça vaut :

| Donnée | Valeur | Source et date |
|---|---|---|
| Prix moyen des affichages quand le suivi n'est pas disponible | 23 % plus bas | Étude académique Laub, Miller, Skiera : 218 millions d'affichages, 10 526 éditeurs, in-app mobile UE et États-Unis, données 2023 [S51], citée par [S21] |
| Taux d'acceptation moyen du consentement dans les apps | 80 % ; 90 % ou plus pour les meilleurs ; jusqu'à 64 % pour les mises en oeuvre non soignées | Usercentrics (éditeur de CMP, source intéressée), données 2025, cité par [S21] ; pas spécifique à l'Europe |
| Exemple de sensibilité : passer de 64 % à 80 % de consentement change le revenu publicitaire européen d'environ 4 %, avec une décote de 23 % | | Calcul de Playio, 2026-11-19 [S21] |
| Estimations plus pessimistes : 40 à 60 % de moins sur les affichages non consentis | | Blogs non sourcés (via extrait de recherche) : à traiter comme non vérifié |

Conclusion (estimation) : le consentement compte, mais à votre échelle l'enjeu est de quelques pourcents du revenu. Il faut le faire correctement pour des raisons légales et pour ne pas tomber en "limited ads" sur tout le trafic, pas pour l'optimiser finement.

### RGPD et ePrivacy dans l'EEE : ce qui est exigé

1. **CMP certifiée par Google et intégrée au TCF**, obligatoire pour servir des pubs personnalisées dans l'EEE et au Royaume-Uni depuis le 16 janvier 2024, et en Suisse depuis le 31 juillet 2024. Seul le trafic passant par une CMP certifiée est éligible aux pubs personnalisées ; le reste "peut être éligible aux pubs non personnalisées ou limitées" [S20].
2. **La CMP de Google est certifiée** (CMP ID 300) et les messages de la rubrique "Confidentialité et messages" d'AdMob le sont aussi [S20]. Le SDK UMP est gratuit [S21]. Il faut créer et publier le message RGPD dans AdMob, avec l'URL de votre politique de confidentialité.
3. **Ordre des opérations dans le jeu** : demander l'état du consentement au lancement, afficher le formulaire si nécessaire, et n'initialiser le SDK publicitaire qu'ensuite. AppLovin exige par exemple que les valeurs de consentement soient fixées avant l'initialisation de son SDK [S15].
4. **Changer d'avis** : l'utilisateur doit pouvoir rouvrir le formulaire à tout moment (bouton "Confidentialité" dans les options).
5. **Sans consentement** : pubs limitées, revenu réduit, et selon Google la demande peut être abandonnée si le consentement au stockage (finalité 1 du TCF) manque (via extrait de recherche de l'aide AdSense).
6. **CNIL** : la recommandation sur les applications mobiles (septembre 2024, mise à jour le 8 avril 2025) rappelle que le consentement est requis pour les traitements non nécessaires au fonctionnement, comme le ciblage publicitaire, et la CNIL a annoncé des contrôles sur les SDK [S48]. L'éditeur de l'app reste responsable du respect du consentement par les SDK qu'il intègre.

### Apple ATT (seulement pour une future version iOS)

- La fenêtre ATT est obligatoire pour accéder à l'identifiant publicitaire d'iOS ; sans accord, les régies servent des pubs sans identifiant et l'attribution passe par SKAdNetwork.
- Taux d'acceptation dans les jeux : 39 % au premier trimestre 2026 au niveau mondial, 36 % en Europe, 46 % pour le genre arcade (Adjust, repris par [S32] ; le chiffre européen vient d'un extrait de recherche du même rapport). AppsFlyer publie un chiffre global plus bas, 29 % (via extrait de recherche, non vérifié).
- Dans l'EEE, il faut à la fois le consentement RGPD (CMP) et l'ATT. UMP sait enchaîner les deux (non vérifié ici en détail).

### Enfants et publics mixtes

- **Le choix structurant** est la tranche d'âge déclarée dans la Play Console (Public cible). Si elle inclut des moins de 13 ans, la politique Familles de Google Play s'applique.
- **Public uniquement enfants** : seules les versions autocertifiées des SDK de la liste Familles sont autorisées [S19].
- **Public mixte** : les SDK non certifiés ne peuvent servir des pubs qu'aux utilisateurs qui ne sont pas des enfants, par exemple derrière un écran d'âge neutre [S19].
- **Public 13 ans et plus** (classification "T" ou "MA" par exemple) : pas de SDK certifié exigé [S19].
- **Liste Familles au 2026-12-01** [S19] : AdMob (19.0.0 ou plus), Unity Ads (4.0.1), Chartboost (9.1.1), DT Exchange (8.2.1), InMobi (10.5.5), Vungle (6.10.4), Kidoz, SuperAwesome, HyprMX, AdColony, AddApptr, Google Ad Manager. **N'y figurent pas** : AppLovin, ironSource, Mintegral, Pangle. La promotion croisée de vos propres jeux est exemptée de certification [S19].
- **AppLovin** : interdit dans les apps conçues exclusivement pour les enfants, et le SDK ne doit pas être initialisé pour un utilisateur qui est un enfant [S15].
- **Le réglage dans le code (AdMob)** : `RequestConfiguration.AgeRestrictedTreatment` (Child, Teen, Unspecified), qui remplace `TagForChildDirectedTreatment` (traitement "dirigé vers les enfants" au sens de COPPA : désactive les pubs par centres d'intérêt et le remarketing) et `TagForUnderAgeOfConsent` (utilisateur sous l'âge du consentement dans l'EEE : désactive la personnalisation et les appels à des tiers) [S13]. Le nouveau réglage est transmis aux adaptateurs de médiation compatibles, l'ancien drapeau EEE ne l'était pas [S13].
- **Âge du consentement numérique en France** : 15 ans (non revérifié ici).
- **Classification des pubs** : `MaxAdContentRating` avec les niveaux G, PG, T, MA ; AdMob ne renvoie que des pubs au niveau choisi ou en dessous [S13]. Plus le plafond est bas, moins il y a de demande (estimation).
- **Classification du jeu** : questionnaire de classification du contenu dans la Play Console (système IARC), à remplir avant publication, en déclarant la présence de pubs.
- **États-Unis** : lois d'États sur la vérification d'âge par les stores (Texas notamment) et API de signaux d'âge de Google Play ; situation juridique mouvante en 2026 selon des sources secondaires qui se contredisent [S59]. Sans objet tant que vous ne ciblez pas les États-Unis, à revoir sinon.

Mon avis (recommandation) : déclarer **13 ans et plus** pour les deux jeux si c'est honnête au regard du contenu et de la fiche de store, et ne viser les enfants dans aucun visuel. Painter.io, très coloré, peut plaire à des enfants : si Google le classe "public mixte", AdMob reste utilisable (avec le réglage d'âge) alors que MAX ne l'est pas pour ces utilisateurs. C'est une raison de plus de commencer par AdMob.

### Règles de placement à respecter (Google Play et AdMob)

- Interdits par Google Play : un interstitiel pendant le jeu au **début** d'un niveau ou d'un segment de contenu, et tout interstitiel plein écran non fermable après 15 secondes. Autorisé : un interstitiel à une pause naturelle, par exemple en fin de niveau. Les pubs choisies par l'utilisateur (rewarded) ne sont pas concernées par la limite de 15 secondes [S25] (via extrait de recherche).
- Recommandé par AdMob : afficher l'interstitiel **avant** la page de pause (l'écran de résultats avec le bouton Suivant) plutôt qu'après, pour éviter les clics accidentels ; insérer un court délai après la fin du niveau ; ne pas afficher un interstitiel à chaque action [S24].
- Le rewarded doit être un choix explicite du joueur (étude interne [S53], politiques AdMob et AppLovin).
- Meta : pas de pub là où un clic accidentel est probable, pas de rafraîchissement automatique, rewarded seulement après une pause réelle [S17].

## A.7 Recommandation d'intégration

### Étape 1, maintenant : AdMob seul

1. Créer le compte AdMob avec le compte Google de la Play Console ; renseigner paiement et identité.
2. Publier une politique de confidentialité (URL) et un fichier `app-ads.txt` à la racine du site déclaré dans la fiche du store.
3. Dans AdMob : enregistrer l'app, créer un bloc interstitiel et un bloc rewarded par jeu, créer et publier le message RGPD.
4. Dans Unity : installer `com.google.ads.mobile` (OpenUPM), renseigner l'identifiant d'app, intégrer UMP (demande de consentement puis initialisation), utiliser les identifiants de test pendant tout le développement.
5. Fixer le réglage d'âge et le plafond de classification des pubs (PG pour Painter.io, T pour Out of Sight : estimation, à ajuster selon l'âge cible).
6. Publier, puis attendre l'examen de l'app par AdMob (2 à 3 jours en général [S23]).
7. Play Console : déclarer "Contient des annonces", remplir la section Sécurité des données, le public cible et la classification.

Pourquoi pas MAX d'abord, alors que l'étude interne d'Out of Sight le recommande [S53] ? Parce que MAX exige de toute façon le compte AdMob, l'app approuvée dans AdMob et le message RGPD publié dans AdMob : AdMob seul est un sous-ensemble strict du travail. Commencer par là donne des revenus et des mesures plus tôt, avec un seul seuil de paiement en euros. Les arguments de l'étude en faveur de MAX (demande AppLovin, part de marché) restent valables pour l'étape 2. Ce désaccord porte sur l'ordre, pas sur la cible.

### Étape 2, quand le trafic existe : une médiation

Déclencheur (estimation) : plus de 1 000 à 2 000 DAU, ou un revenu AdMob stable au-dessus de 150 à 200 € par mois.

- Option A : **AppLovin MAX** avec les enchères Google, AppLovin et Unity Ads. Avantages : demande AppLovin complète, paiement AppLovin à 15 jours, flux de consentement qui affiche UMP. Contraintes : pas d'utilisateurs enfants, deuxième compte, formulaire fiscal américain.
- Option B : **médiation AdMob** avec AppLovin (enchère), Unity Ads, Meta, Liftoff. Avantage : on reste dans le même SDK. Contrainte : la demande AppLovin y est bridée [S29].
- Dans les deux cas, n'ajouter que 2 ou 3 régies au début, et éviter celles dont le seuil de paiement est hors de portée (Mintegral à 1 000 $).
- Décider par un test A/B sur vos propres joueurs (une moitié sur chaque configuration pendant 2 à 4 semaines), en comparant l'ARPDAU et la rétention, pas l'eCPM seul.

### Ce que je n'intégrerais pas

- LevelPlay en premier (voir résumé), sauf si vous tenez à rester dans l'écosystème Unity : c'est alors un choix défendable, Unity Ads étant autocertifié Familles.
- Les bannières en jeu, les pubs à l'ouverture (app open) tant que la rétention n'est pas mesurée, les murs d'offres (offerwall).

### Formats et placements par jeu

**Painter.io** (portrait, manches sur un pays de quelques dizaines de secondes à 15 minutes, écran de résultats, campagne de 46 pays)

| Emplacement | Format | Règle proposée (estimation à tester) |
|---|---|---|
| Fin de manche, avant l'écran de résultats ou à l'appui sur "Rejouer" | Interstitiel | Jamais pendant les 2 ou 3 premières manches d'un nouveau joueur ; au plus 1 toutes les 2 manches ; au moins 120 à 180 s entre deux pubs ; rien dans les 90 premières secondes d'une session ; rien après une manche de moins de 20 s |
| Écran de résultats, bouton volontaire | Rewarded | Doubler le gain de progression de la manche (points de l'arbre de compétences, si l'économie le permet) |
| Avant une manche, bouton volontaire | Rewarded | Bonus de départ pour la prochaine manche (par exemple une charge de Lasso) ; plafonner à quelques usages par jour |
| Campagne, après plusieurs échecs sur un niveau | Rewarded | Un coup de pouce pour le niveau bloquant |
| Menu principal | Promotion croisée maison | Bouton "Autres jeux" vers Out of Sight (gratuit, exempté de certification Familles [S19]) |
| Pendant la manche | Rien | Le pilotage se fait au pouce partout sur l'écran : une bannière provoquerait des clics accidentels |

Repères externes : plafond de 4 à 6 interstitiels par session avec 2 à 3 minutes entre deux pubs (AdReact, mai 2026, repris par [S45]) ; je recommande de rester en dessous au lancement. Les usages de rewarded ci-dessus sont des suggestions de conception à confronter à l'économie réelle du jeu.

**Out of Sight** (paysage, 30 niveaux, infiltration)

| Emplacement | Format | Règle |
|---|---|---|
| Fin de niveau (victoire ou échec) | Interstitiel | Garder les valeurs déjà codées : à partir du niveau 4, 1 fin de niveau éligible sur 2, 120 s entre deux pubs, 90 s après le lancement, rien après moins de 20 s de jeu, jamais sur l'écran final (voir partie C) |
| Écran d'échec, bouton volontaire | Rewarded | "Voir un indice" (trajet des habitants, cônes de vision quelques secondes) ou "Passer ce niveau" après 3 échecs |
| Sélection des niveaux | Rewarded | Débloquer le niveau suivant sans l'achat "Tous les niveaux" (à peser contre la vente de cet achat) |
| Boutique | Achat intégré | "Supprimer les pubs" (2,99 €, déjà au catalogue) |

Ordre de grandeur (estimation) : avec 30 niveaux et les règles actuelles, un joueur qui finit le jeu voit au plus quelques dizaines d'interstitiels, soit environ 25 x 3,6 $ / 1 000 = 0,09 $ ; un joueur moyen qui abandonne tôt, environ 6 x 3,6 $ / 1 000 = 0,02 $. Un seul achat "Supprimer les pubs" vaut plusieurs centaines d'affichages. Pour ce jeu, les achats intégrés pèseront probablement plus que la pub.

## A.8 Revenu réaliste à petite échelle : le calcul

Formule [S45] : revenu quotidien = somme, par format, de DAU x occasions par DAU x taux de remplissage x eCPM / 1 000.

Hypothèses pour Painter.io, joueurs en France sur Android (estimations, sauf mention) :

- Sessions par jour : médiane 3,8 à 3,9 ; durée médiane 3,1 à 3,5 minutes (GameAnalytics, données 2025, repris par [S45]). Hypothèse retenue : une session vaut environ 2 manches. La durée réelle d'une manche de Painter.io varie beaucoup (de quelques dizaines de secondes en cas d'élimination à 15 minutes), donc ce nombre est à mesurer.
- Avec la règle "1 interstitiel toutes les 2 manches et 120 s de délai", environ 2,5 occasions d'interstitiel par DAU, remplies à 85 %, soit 2,1 affichages.
- Rewarded : 30 % des joueurs en regardent 1,5 par jour, remplissage 90 %, soit 0,4 affichage par DAU.
- eCPM Europe Android : interstitiel ~3,6 $, rewarded ~5,1 $ (Appodeal, T4 2024, repris par [S1]).

Calcul central : (2,1 x 3,6 + 0,4 x 5,1) / 1 000 = (7,56 + 2,04) / 1 000 = **0,0096 $ par DAU et par jour**.

- Variante basse (refus de consentement, app neuve mal remplie, joueurs hors Europe) : x 0,6, soit 0,0058 $.
- Variante haute (4 interstitiels et 0,8 rewarded par DAU, mêmes eCPM) : (14,4 + 4,08) / 1 000 = 0,0185 $.

Cohérence : les repères publiés pour un jeu casual financé uniquement par la pub sont de 0,01 à 0,05 $ d'ARPDAU, et de 0,03 à 0,08 $ pour l'hypercasual, sans source primaire citée [S31]. Mon calcul central se situe au bas de cette fourchette, ce qui est normal pour une charge publicitaire prudente.

| DAU | Par jour (bas / central / haut) | Par mois (bas / central / haut) |
|---|---|---|
| 100 | 0,6 $ / 1,0 $ / 1,8 $ | 17 $ / 29 $ / 55 $ |
| 500 | 2,9 $ / 4,8 $ / 9,2 $ | 87 $ / 144 $ / 277 $ |
| 1 000 | 5,8 $ / 9,6 $ / 18,5 $ | 173 $ / 288 $ / 554 $ |
| 10 000 | 58 $ / 96 $ / 185 $ | 1 730 $ / 2 880 $ / 5 540 $ |

Conséquences :

- À 100 DAU, le seuil AdMob de 70 € est atteint en 2 à 4 mois. Réparti sur 4 régies à 100 $ de seuil chacune, il faudrait bien plus d'un an pour être payé par chacune.
- Les mêmes joueurs situés en Amérique latine ou en Inde rapportent 3 à 50 fois moins par affichage (voir A.4).
- La pub seule ne fait pas vivre un jeu à moins de plusieurs dizaines de milliers de DAU. Le levier principal est la rétention (plus de jours actifs par joueur), pas la régie.

---

# PARTIE B. Faire la publicité de mes jeux

## B.1 Le raisonnement de base : LTV contre CPI

Acheter une installation n'a de sens que si le joueur rapporte plus qu'il ne coûte :

- LTV publicitaire = ARPDAU x nombre de jours actifs attendus par joueur [S45].
- Nombre de jours actifs attendus = somme des taux de rétention jour après jour. Pour une rétention du quartile supérieur des jeux (D1 un peu au-dessus de 30 %, D7 6 à 7 %, D30 1,6 à 1,8 %, GameAnalytics 2026), cela donne environ 1,9 jour à 7 jours, 2,6 à 30 jours, 3,1 à 90 jours (exemple hypercasual de [S45]).
- Règle de décision usuelle (convention de praticien, pas une donnée mesurée) : un CPI à 30 à 50 % de la LTV projetée est un feu vert, 50 à 70 % demande de prolonger le test, au-delà il faut arrêter [S30].

Repères de rétention (tous jeux) : D1 médian ~22 %, quartile supérieur 25 à 27 % sur Android ; D7 médian 3,4 à 3,9 %, quartile supérieur 7 à 8 % ; D30 médian 0,68 à 0,79 % (GameAnalytics, repris par [S31]). Seuils d'arrêt proposés par [S30] : D1 sous 25 % sur Android, D7 sous 8 % ou D30 sous 3 %.

## B.2 Ce que coûte une installation (CPI)

Avertissement : je n'ai trouvé **aucune source publique de 2026 qui donne le CPI du casual ou de l'hypercasual par pays et par canal**. Les chiffres ci-dessous mélangent des genres, des périodes et des méthodes.

| Donnée | Valeur | Date et source |
|---|---|---|
| CPI moyen des jeux, monde | 0,56 $, +30 % sur un an | 2025, Adjust, repris par [S32] |
| CPI des jeux en Europe | Passé de 0,36 à 0,53 $ en un an (+47 %) | 2025, Adjust, repris par [S32] |
| CPI des jeux en Amérique latine | 0,14 $, +40 % | 2025, Adjust, repris par [S32] |
| CPI des jeux en Amérique du Nord | Passé de 1,28 à 1,68 $ en un an (+31 %) | 2025, Adjust, repris par [S32] |
| Hypercasual, États-Unis | 1,96 $ (iOS), 1,55 $ (Android) | T3 2026, AppsFlyer [S3] |
| Puzzle en Inde (Android) | 0,10 $ | T3 2026, AppsFlyer [S3] |
| Casual et puzzle, Android, États-Unis | 1,50 à 3,50 $ | Novembre 2026, Game Growth Advisor, fourchette sans source nommée, confiance "modérée à élevée" [S30] |
| Casual et puzzle, Android, Royaume-Uni, Canada, Australie | 1,00 à 2,50 $ | Idem [S30] |
| **Casual et puzzle, Android, Europe de l'Ouest (France, Allemagne)** | **0,60 à 1,50 $** | Idem, confiance "modérée" [S30] |
| Casual et puzzle, Android, Amérique latine (Brésil, Mexique) | 0,15 à 0,60 $ | Idem [S30] |
| Casual et puzzle, Android, Asie du Sud-Est | 0,20 à 0,60 $ | Idem, confiance "faible à modérée" [S30] |
| Casual et puzzle, Android, Inde | 0,08 à 0,30 $ | Idem [S30] |
| iOS par rapport à Android | 3 à 4 fois plus cher (convention de praticien) ; Google recommande des enchères iOS à 1,5 fois celles d'Android | [S30], [S33] |
| Casual (puzzle, simulation, lifestyle), moyenne | ~1 $ ; 0,63 $ sur Android, 2,23 $ sur iOS | 2022 à 2023, Liftoff, repris par [S49] ; ancien |
| Toutes apps : iOS 4 à 6 $, Android rarement au-dessus de 3 à 3,50 $ | | Premier semestre 2026, Mapendo, méthode non décrite [S50] |
| ROAS à 30 jours des jeux casual | 15 % sur Android, 47 % sur iOS | 2025, Liftoff (2,4 milliards d'installations), repris par [S31] |
| Coût d'affichage (CPM) des pubs de jeux | 4,34 $ en moyenne mondiale, 15,98 $ en Amérique du Nord | 2025, Adjust, repris par [S32] |
| Installations pour 1 000 affichages (IPM) | 8,62 | 2025, Adjust, repris par [S32] |

Le dernier chiffre de ROAS est le plus parlant : même les annonceurs professionnels du casual ne récupèrent en moyenne que 15 % de leur dépense en 30 jours sur Android.

## B.3 Les canaux payants comparés

| Canal | Ticket d'entrée | Utilisable par un petit annonceur ? | Mesure exigée | Créations nécessaires | Pièges |
|---|---|---|---|---|---|
| **Google App campaigns** (Search, Play, YouTube, Display) | Pas de minimum imposé trouvé ; Google conseille un budget quotidien d'au moins 50 fois le CPI cible pour une campagne d'installations (10 fois le coût par action cible pour une campagne optimisée sur une action) [S33], [S34] | **Oui**, c'est le plus accessible sur Android | L'app doit être publiée ; les installations depuis Google Play sont comptées automatiquement une fois le compte Play lié ; Firebase (gratuit) ou un MMP pour les événements dans l'app [S35] | Google recommande 4 textes, 20 images et 20 vidéos en plusieurs formats ; au minimum un texte, une image et une vidéo approuvés par groupe [S33] | Ne rien modifier avant les 100 premières conversions, puis pas de changement de plus de 20 % ; sous le multiple de budget conseillé, la campagne peut ne jamais finir son apprentissage ; Google Ads ne compte que les installations qu'il s'attribue [S33] |
| **Meta** (Facebook, Instagram) | Pas de minimum universel ; exemple de Meta : pour un CPI de 10 $, prévoir au moins 80 $ par jour sur une campagne Advantage+ [S37] (via extrait de recherche) | Oui, mais l'apprentissage demande du volume | Événements d'app envoyés par le SDK Facebook, un MMP ou l'API Conversions [S37] ; sur iOS, mesure agrégée et SKAdNetwork | Vidéos verticales courtes, images ; renouvellement fréquent | Règle empirique de 50 événements par ensemble de pubs en 7 jours pour sortir de l'apprentissage (non officielle) ; coûts européens plus élevés que Google sur Android (non vérifié) |
| **TikTok Ads** | Budget quotidien supérieur à 50 $ par campagne et à 20 $ par groupe de pubs [S36] | Difficilement avec quelques centaines d'euros : 6 jours de minimum épuisent 300 $ | MMP fortement conseillé, SDK à jour pour SKAdNetwork sur iOS [S36] ; exigence exacte sur Android non vérifiée | Vidéos verticales natives, ton "créateur", à renouveler souvent | Usure rapide des créations ; installations de faible qualité si l'on optimise sur l'installation seule (non vérifié) |
| **AppLovin** (AppDiscovery, moteur Axon) | La plateforme en libre-service "AppLovin Ads" est ouverte à tous les annonceurs depuis le 2026-06-29 [S39] ; minimum actuel non vérifié (un avis de 2023 parle de 100 $ de dépôt) | En théorie oui, en pratique conçu pour des budgets quotidiens élevés | Optimise sur les événements envoyés par un MMP (guide tiers 2026 [S58]) | Vidéos, pubs jouables | Ne pas fragmenter le budget en petites campagnes [S58] ; les campagnes au ROAS seraient réservées aux éditeurs sous MAX selon des analyses tierces (via extrait de recherche) |
| **Unity Ads** (via Unity Grow) | Pas de minimum strict ; Unity recommande au moins 500 $ par jour pour un apprentissage utile, 100 $ ou plus par jour et par pack de créations dans les pays riches, et un portefeuille de 5 à 6 fois la dépense quotidienne [S38] | Non à quelques centaines d'euros | **MMP obligatoire** (AppsFlyer, Adjust ou Singular) ; app déjà publiée [S38] | Par pack : une vidéo portrait, une vidéo paysage, une carte de fin ; 6 à 8 packs pour commencer ; jouable de 20 s ou plus en option [S38] | Enchère de départ environ 20 % au-dessus du repère ; changements de 10 à 15 % au plus ; au moins une semaine [S38] |
| **Mintegral** | Paiement avant le lancement ; Mintegral se réserve le droit de fixer un dépôt minimum, montant non publié (conditions annonceur du 2026-04-01, via extrait de recherche [S55]) | Non vérifié | MMP (non vérifié) | Vidéos, jouables | Trafic à surveiller de près (non vérifié) |
| **Apple Search Ads** (renommé Apple Ads) | Basic : paiement à l'installation, plafond de 10 000 $ par app et par mois, résultats de recherche seulement ; Advanced : paiement au tap, enchères par mot-clé, quatre emplacements [S40] ; budget minimum non indiqué | Oui, mais **iOS uniquement** | Aucun MMP requis pour démarrer (non vérifié) | Aucune création à produire : la pub reprend la fiche de l'App Store | Coût par tap très variable selon le pays ; inutile tant qu'il n'y a pas de version iOS |
| **Moloco** | 300 $ par jour pour une nouvelle campagne selon des guides tiers de 2026 (non vérifié) | Non | MMP (non vérifié) | Vidéos, images | Réservé aux budgets installés |
| **Liftoff** | Pas de minimum publié ; service surtout géré (sources tierces, non vérifié) | Non | MMP (non vérifié) | Vidéos, jouables | Idem |
| **Reddit Ads** | Plancher d'environ 5 $ par jour selon des sources tierces (non vérifié) | Oui pour de tout petits tests | Clics, pas d'attribution d'installation fiable sans MMP | Image ou vidéo + texte dans le ton de la communauté | Volume faible ; communautés hostiles à la pub maladroite |

### Outils de mesure (MMP) : ce que permettent les offres gratuites

- **AppsFlyer** : l'offre Zero est gratuite mais prévue pour les activités non payantes ; l'offre Growth donne 12 000 conversions gratuites la première année puis facture 0,07 $ par conversion [S41].
- **Adjust, Singular, Tenjin, Kochava** : les sources tierces se contredisent sur l'existence et les plafonds des offres gratuites (par exemple 1 500 attributions par mois la première année pour Adjust selon une source, aucune offre gratuite selon une autre) : non vérifié.
- **Firebase et Google Analytics** : gratuits, suffisants pour Google App campaigns sur Android [S35].
- **iOS** : l'attribution passe par SKAdNetwork (et son successeur AdAttributionKit, non vérifié ici), avec des données agrégées et retardées. Chaque régie exige un SDK ou un MMP à jour.

Conséquence : tant que vous n'utilisez que Google sur Android, aucun MMP n'est nécessaire. Le MMP devient obligatoire dès que vous ajoutez Unity Ads, et pratiquement indispensable avec AppLovin, Mintegral, Moloco ou TikTok.

### Pièges communs à tous les canaux

- **Phase d'apprentissage** : les algorithmes ont besoin de dizaines à centaines de conversions avant de se stabiliser ; un petit budget dispersé n'apprend rien. Concentrer la dépense sur une seule campagne [S33].
- **Fraude** : dans les jeux sur Android, environ 7 % des installations seraient frauduleuses, contre 14 à 15 % toutes catégories confondues sur Android (AppsFlyer, rapport du 2026-06-10 sur la période T1 2025 à T1 2026, via extrait de recherche [S42] ; source intéressée). Le risque est faible sur Google et Meta, plus élevé sur les réseaux d'affiliation et les offres "installations garanties" à bas prix, à fuir.
- **Installations de faible qualité** : optimiser sur l'installation seule amène des joueurs qui ne restent pas. Dès que le volume le permet, optimiser sur un événement (par exemple "3 manches jouées").
- **Installations incitées** (payer des gens pour installer) : interdites ou sans valeur ; elles faussent toutes les mesures.
- **Comparer des CPI sans comparer la rétention** : un CPI à 0,10 $ en Inde n'est pas "meilleur" qu'un CPI à 1 $ en France si l'eCPM y est 10 à 50 fois plus bas.

## B.4 Les canaux gratuits ou peu coûteux

| Canal | Coût | Intérêt pour vos jeux | Conditions et limites |
|---|---|---|---|
| **ASO** (fiche du store) | Temps | La source d'installations la moins chère et la plus durable. Icône, captures, vidéo courte, titre et description avec mots-clés, traduction en plusieurs langues | Le nom "Painter.io" est déjà utilisé par des clones selon votre propre étude de nommage (`painter_io/docs/GAME_OVERVIEW.md`) : choisir un nom distinct avant de publier, sinon la fiche sera introuvable |
| **Promotion croisée entre vos jeux** | Temps | Bouton "Autres jeux" et pub maison plein écran en fin de niveau | Exemptée de certification Familles [S19]. Out of Sight possède déjà un écran de pub simulée capable de lire une vidéo (partie C) et des vidéos promotionnelles dans `out_of_sight/ArtHandoff/Ads/` : la base d'une pub maison existe |
| **Portails web** : CrazyGames | Temps de portage web | Un jeu ".io" à manches courtes contre des bots est le format naturel de ces portails ; revenus par partage publicitaire et notoriété | Téléchargement initial de 50 Mo au plus, 250 Mo au total, 1 500 fichiers au plus ; SDK CrazyGames pour le lancement complet ; un lancement "basique" est possible sans monétisation ; contenu PEGI 12 [S43]. Part de revenus non publiée ; pas d'exclusivité exigée selon un guide tiers (non vérifié) |
| **Portails web** : Poki | Temps de portage web | Idem, audience très large | Sélection par l'équipe Poki ; accord préféré : exclusivité web de 5 ans par défaut avec partage de revenus sur les joueurs apportés par Poki ; les stores mobiles, Steam et les consoles restent libres ; accord non exclusif contre un forfait unique [S44]. Pourcentages non publiés |
| **itch.io** | Gratuit | Build web ou APK, retours de joueurs, page de présentation | Partage de revenus libre, 10 % par défaut sur les ventes (via extrait de recherche [S56]) ; peu d'audience pour le casual mobile |
| **Vidéos courtes** (TikTok, Reels, Shorts) | Temps | Le rendu "peinture liquide" de Painter.io est très visuel : captures de parties, moments de "Revanche" | Régularité nécessaire ; résultats imprévisibles ; mettre le lien du store dans le profil |
| **Reddit et communautés** | Temps | Retours francs et premiers joueurs (communautés de jeux Android, de développeurs indépendants, de jeux .io) | Respecter les règles d'auto-promotion de chaque communauté |
| **Influenceurs** | Variable | Petits créateurs de contenu mobile ou .io, contre une clé, un partenariat ou une petite somme | Tarifs et efficacité non vérifiés ; exiger la mention de partenariat commercial |
| **Pré-inscription Google Play** | Gratuit dans la Play Console | Accumuler des inscrits avant le lancement | Il faut un APK ou AAB sur une piste de publication et lancer le jeu dans les 90 jours ; les campagnes payantes de pré-inscription sont réservées à Android [S33], [S35] |
| **Lancement test (soft launch) dans des pays à bas coût** | Budget d'achat | Mesurer la rétention à moindre coût avant d'acheter en France | Les professionnels y consacrent 9 000 à 15 000 $ par marché et par mois [S30] : hors de portée, à réduire à un test de mesure (B.5). Il faut environ 900 installations pour lire un D1 de 30 % à plus ou moins 3 points [S30] |

Sur le build web : Unity 6 exporte en WebGL ou WebGPU, mais le rendu de Painter.io (champs additifs, composite plein écran) devra être vérifié dans un navigateur, et la taille du build tenue sous les limites ci-dessus (estimation, non testé).

## B.5 Recommandation par étapes pour un petit budget

**Étape 0, gratuit : être mesurable.** Publier le jeu (test fermé puis production), installer une mesure d'audience gratuite (Firebase et Google Analytics) avec les événements clés : première manche terminée, manches par session, pub vue, retour à J1 et J7. Sans ces chiffres, tout achat est aveugle.

**Étape 1, gratuit ou presque : l'organique.** Fiche de store, 10 à 20 vidéos courtes, promotion croisée entre les deux jeux, publication web de Painter.io sur itch.io puis candidature CrazyGames ou Poki. Objectif : quelques centaines d'installations pour une première lecture de la rétention.

**Étape 2, 200 à 400 € : un test de mesure, pas de croissance.**

- Un seul canal : Google App campaigns, Android, objectif installations, enchère au CPI cible.
- Répartition proposée (estimation) : environ deux tiers dans un pays à bas coût proche culturellement du public visé (Brésil ou Mexique, CPI 0,15 à 0,60 $ [S30]) pour obtenir assez d'installations ; un tiers en France pour connaître le vrai CPI et le vrai eCPM.
- Exemple (en assimilant euro et dollar pour simplifier) : CPI cible de 0,25 $, soit un budget conseillé de 12,50 $ par jour (50 fois le CPI cible [S33]) pendant 14 jours = 175 $, pour environ 700 installations si le CPI cible est tenu. Reste environ 100 € pour la France : à 1 € par installation, une centaine d'installations en quelques jours, ce qui donne seulement un ordre de grandeur du CPI (campagne trop petite pour finir son apprentissage).
- Ne rien toucher pendant deux semaines. Créations : 3 ou 4 vidéos de 15 à 30 s tirées du jeu, en portrait, carré et paysage, plus des captures.

**Étape 3 : décider avec les chiffres.**

Exemple chiffré (les valeurs "mesurées" sont inventées pour illustrer le raisonnement) :

- Test France : 110 € dépensés, 120 installations, CPI = 0,92 €.
- Rétention mesurée sur l'ensemble des joueurs : D1 28 %, D7 7 %, D30 2 %. Jours actifs attendus à 90 jours : environ 3,1 (profil comparable à l'exemple hypercasual de [S45]).
- ARPDAU mesuré : 0,010 $ (cohérent avec A.8).
- LTV publicitaire à 90 jours = 0,010 x 3,1 = **0,031 $**.
- Comparaison : LTV 0,031 $ contre CPI ~0,92 €. Le joueur rapporte environ 3 % de ce qu'il coûte. **On n'achète pas.**
- Ce qu'il faudrait pour acheter : avec la règle "CPI inférieur à 50 % de la LTV", un CPI de 0,90 € exige une LTV d'au moins 1,80 €, soit 60 fois plus. Même en triplant l'ARPDAU (0,03 $) et en doublant les jours actifs (6), la LTV n'atteint que 0,18 $, ce qui ne finance qu'un CPI de 0,09 $ : un prix qu'on ne trouve qu'en Inde ou au bas de la fourchette d'Amérique latine, là où les eCPM sont aussi 3 à 50 fois plus bas.

Conclusion (estimation, mais robuste) : pour un jeu casual financé par la pub, l'achat d'installations à petite échelle ne se rembourse pas. Ceux qui y arrivent combinent une forte charge publicitaire, des CPI très bas obtenus par des créations à très fort taux d'installation, des volumes énormes, et souvent des achats intégrés. La bonne question après le test n'est donc pas "puis-je augmenter le budget ?" mais :

1. La rétention est-elle bonne (D1 à 28 % ou plus, D7 à 7 ou 8 % ou plus) ? Si non, retravailler le jeu, pas la pub.
2. Si oui, le jeu a une chance en organique et sur les portails web : investir dans les étapes 0 et 1, et dans des achats intégrés qui augmentent la LTV.
3. Ne rouvrir le payant que si la LTV mesurée dépasse 1,5 à 3 fois le CPI d'un pays donné [S30], en ajoutant alors un MMP (AppsFlyer Growth, 12 000 conversions gratuites la première année [S41]) puis un deuxième canal (Meta, ou Unity Ads si le budget quotidien le permet).

---

# PARTIE C. Ce qui existe déjà dans Out of Sight

Inspection du projet `c:\Dev\squad-ai\Brainstorming\games\out_of_sight` le 2026-12-01, en lecture seule (aucun fichier des jeux n'a été modifié). Au moment de cette inspection, Painter.io ne contenait aucun code publicitaire ; il en a un depuis, décrit en partie G.

## C.1 En une phrase

Out of Sight contient une **couche publicitaire indépendante de toute régie**, complète côté logique, qui fonctionne aujourd'hui uniquement avec une **fausse pub de développement** : aucun SDK publicitaire n'est installé.

## C.2 Quel SDK ?

- **Aucun SDK installé** : `out_of_sight/Packages/manifest.json` ne contient ni AdMob, ni AppLovin, ni LevelPlay, ni Unity Ads, ni Unity IAP.
- **Aucun symbole de compilation actif** : `scriptingDefineSymbols: {}` dans `out_of_sight/ProjectSettings/ProjectSettings.asset`.
- **Fournisseur actif dans la configuration livrée : `simulated`** (`out_of_sight/Assets/Resources/Config/ads.json`, clé `provider`).
- **Adaptateur AppLovin MAX écrit mais jamais compilé** : `out_of_sight/Assets/Scripts/Adapters/ApplovinMaxAdProvider.cs`, entièrement entouré de `#if OOS_ADS_APPLOVIN_MAX`. Son en-tête précise qu'il a été écrit d'après la documentation du plugin MAX 8.x, sans le SDK, et qu'il faudra corriger d'éventuels écarts d'API au premier build.
- **AdMob : prévu comme plan B, sans adaptateur.** Le bloc `providers.admob` de `ads.json` ne contient que les identifiants de TEST officiels de Google.

## C.3 Architecture (fichiers)

| Rôle | Fichier |
|---|---|
| Configuration (lecture de `ads.json`, bornes, choix du fournisseur) | `out_of_sight/Assets/Scripts/Core/Monetization/AdConfig.cs` |
| Règles de fréquence, pures et testables | `out_of_sight/Assets/Scripts/Core/Monetization/AdPolicy.cs` |
| Interface d'une régie, registre des fournisseurs, fournisseur "aucune pub" | `out_of_sight/Assets/Scripts/Runtime/Monetization/IAdProvider.cs` |
| Service central : démarrage, décision, affichage, pause du jeu et du son, configuration distante | `out_of_sight/Assets/Scripts/Runtime/Monetization/AdService.cs` |
| Déclencheur de fin de niveau | `out_of_sight/Assets/Scripts/Runtime/Monetization/AdDirector.cs` |
| Fausse pub de développement (carte de texte ou vidéo, compte à rebours, bouton Passer) | `out_of_sight/Assets/Scripts/Runtime/Monetization/SimulatedAdProvider.cs` |
| Adaptateur AppLovin MAX (inactif) | `out_of_sight/Assets/Scripts/Adapters/ApplovinMaxAdProvider.cs` |
| Boutique et droits "sans pub" | `out_of_sight/Assets/Scripts/Core/Monetization/ShopConfig.cs`, `out_of_sight/Assets/Scripts/Runtime/Monetization/StoreService.cs`, `ShopPage.cs`, `IStoreProvider.cs`, `out_of_sight/Assets/Scripts/Adapters/UnityIapStoreProvider.cs` |
| Configurations livrées | `out_of_sight/Assets/Resources/Config/ads.json`, `shop.json` |
| Tests | `out_of_sight/Assets/Tests/EditMode/MonetizationTests.cs` (indiqués "non exécutés" dans la note d'avancement) |
| Documentation interne | `out_of_sight/docs/next/ADS_STUDY.md` (étude du 2026-11-24), `out_of_sight/docs/next/progress/ADSSHOP.md` (journal de réalisation) |

## C.4 Où et quand une pub s'affiche

- **Un seul emplacement automatique : la fin de niveau**, victoire ou échec. `AdDirector` écoute le changement d'état du jeu, demande la décision à `AdPolicy`, attend la fin de l'animation des étoiles puis `showDelaySeconds` (1,2 s) avec le panneau de résultat affiché, et n'affiche la pub que si le joueur est encore sur ce panneau. Un appui sur Rejouer ou Niveau suivant, ou l'ouverture d'un menu, annule la pub.
- **Format** : interstitiel. Avec une vraie régie, l'emplacement automatique est toujours un interstitiel, même si `format` vaut `rewarded` (`AdConfig.AutomaticFormat`).
- **Règles de fréquence** (valeurs de `ads.json`, appliquées par `AdPolicy.Decide`) : pas avant le niveau 4 (`firstEligibleLevel`), une pub au plus toutes les 2 fins de niveau éligibles (`everyNLevelEnds`), 120 s entre deux pubs, pas dans les 90 premières secondes de la session, rien après un niveau de moins de 20 s, plafond par session désactivé (0), listes de niveaux inclus ou exclus vides.
- **Jamais** : sur l'écran final du dernier niveau avec une vraie régie, en mode spectateur, une fois le droit "sans pub" possédé, en mode batch (tests), ni sous les outils internes de sonde.
- **Plateformes** : Android uniquement. Sur Windows et dans l'éditeur, le fournisseur est "aucun" sauf si `forceSimulated` est activé.
- **Pendant la pub** : jeu en pause et volume à zéro, rétablis ensuite ; une garde remet la pause si un menu est ouvert puis fermé sous la pub (`AdService.KeepAdPause`).
- **Attention, réglage de simulation livré** : `simulatedEveryLevelEnd` vaut `true` dans `ads.json`. Avec le fournisseur simulé, une pub s'affiche donc à **chaque** fin de niveau dès le niveau 1, final compris, en ignorant toutes les règles de fréquence. Ce réglage n'a aucun effet avec une vraie régie.
- **Vidéo de la fausse pub** : `simulatedVideo` pointe vers `Ads/out_of_sight_ad`, mais aucun clip n'est livré dans `Resources` (les vidéos ont été déplacées dans `out_of_sight/ArtHandoff/Ads/`), donc la fausse pub affiche sa carte de texte de 15 s, passable après 5 s.

## C.5 Qu'est-ce qui est récompensé ?

**Rien pour l'instant.** La méthode `AdService.aShowRewardedAd(placement)` existe et gère le résultat "récompense gagnée", mais **aucun code du jeu ne l'appelle** (recherche dans tout `Assets/Scripts`). Le format rewarded n'est utilisable qu'avec la fausse pub, via `format: rewarded`, pour tester le déroulé. Il n'y a ni bouton "regarder une pub pour...", ni récompense définie.

## C.6 Comment le consentement est-il géré ?

- **Délégué à la régie, donc pas encore opérationnel.** Avec l'adaptateur MAX, le consentement repose sur le flux "Terms and Privacy Policy" de MAX, qui s'exécute pendant `MaxSdk.InitializeSdk()` et affiche Google UMP aux utilisateurs concernés par le RGPD. Ce flux se configure dans l'Integration Manager d'AppLovin, pas dans le code.
- **Bouton de modification du consentement** : la page Boutique affiche "Confidentialité des pubs" quand `AdService.PrivacyOptionsAvailable` est vrai (`ShopPage.cs`), ce qui appelle `aShowPrivacyOptions()` (pour MAX : `MaxSdk.CmpService.ShowCmpForExistingUser`).
- **Avec le fournisseur simulé** : ce bouton ouvre une simple notice qui tient lieu de formulaire. Aucun consentement réel n'est recueilli ni stocké.
- **Limite notée par le projet lui-même** : si la boutique est masquée sur Android, le bouton de confidentialité disparaît avec elle ; il faudrait alors le placer dans les options.

## C.7 Monétisation liée

- Catalogue de la boutique (`shop.json`, fournisseur `simulated`) : `no_ads` à 2,99 €, `premium_pack` (sans pub + tous les niveaux) à 3,99 €, `all_levels` à 1,99 €, `tip_coffee` (pourboire consommable) à 0,99 €.
- Le droit `no_ads` coupe les pubs automatiques ; un rewarded volontaire resterait autorisé.
- Les achats sont simulés : l'adaptateur Unity IAP existe derrière le symbole `OOS_IAP_UNITY`, le paquet n'est pas installé.
- Les droits sont stockés dans la sauvegarde locale, modifiable par un joueur (limite assumée dans la note d'avancement).

## C.8 Ce qui manque pour publier avec de vraies pubs

1. **Un SDK réel** : installer un plugin, activer le symbole, compiler l'adaptateur et corriger les écarts d'API. L'adaptateur MAX n'a jamais été compilé ; la version actuelle du plugin MAX est à vérifier.
2. **Un adaptateur AdMob** (`IAdProvider`) si vous suivez la recommandation de ce document : il n'existe pas. L'architecture le prévoit (une classe dans `Assets/Scripts/Adapters/`, enregistrée par nom, sélectionnée par `provider`).
3. **Basculer la configuration** : `provider` réel, vrais identifiants de blocs (les valeurs MAX sont des `REPLACE_WITH_...`, les valeurs AdMob sont des identifiants de test), et `simulatedEveryLevelEnd` à `false` par prudence.
4. **Le consentement de bout en bout** : politique de confidentialité en ligne, message RGPD publié dans AdMob, UMP initialisé avant le SDK, bouton de confidentialité accessible hors de la boutique.
5. **La gestion de l'âge** : aucun écran d'âge, aucun réglage `AgeRestrictedTreatment`, aucun plafond de classification des pubs. La note interne retient "13 ans et plus" dans la Play Console.
6. **Un usage du rewarded** : aucun emplacement volontaire n'existe.
7. **Le placement de l'interstitiel** : il s'affiche **après** l'apparition du panneau de résultat (1,2 s plus tard), alors qu'AdMob recommande de l'afficher avant la page qui porte le bouton Suivant, pour limiter les clics accidentels [S24]. Le délai et l'annulation si le joueur a déjà appuyé réduisent le risque, mais l'ordre est à reconsidérer (afficher la pub avant le panneau, ou à l'appui sur Suivant).
8. **La mesure** : aucun suivi du revenu par affichage, aucun outil d'audience ; impossible de calculer l'ARPDAU ou la LTV.
9. **iOS** : rien n'est prévu (pas d'ATT, pas de SKAdNetwork, identifiant d'app iOS encore sur la valeur du modèle Unity, pubs résolues sur Android uniquement).
10. **La publication** : `app-ads.txt`, déclarations Play Console (annonces, sécurité des données, public cible), AAB (Android App Bundle, le format de publication exigé par Google Play) signé avec une clé de publication (la note interne indique que le projet produit aujourd'hui un APK signé avec la clé de debug).
11. **Les tests** : `MonetizationTests.cs` est indiqué comme non exécuté dans la note d'avancement.

Ce qui est réutilisable tel quel pour Painter.io : l'interface `IAdProvider`, le registre, les règles `AdPolicy` et le fournisseur simulé forment un modèle directement transposable (en remplaçant "fin de niveau" par "fin de manche").

---

# PARTIE G. Ce qui est en place dans Painter.io

Ajout du 2026-12-01, après l'intégration. La description technique complète est dans `painter_io/docs/ADS.md` (en anglais, avec la liste des fichiers et la marche à suivre pour passer à AdMob).

## G.1 En une phrase

Painter.io contient maintenant toute la gestion de la publicité, sur le modèle d'Out of Sight et selon les recommandations de la partie A, mais elle tourne avec une **pub simulée** : aucun SDK n'est installé, aucune vraie pub ne s'affiche, aucun revenu n'est possible en l'état.

## G.2 Ce que voit le joueur

| Emplacement | Format | Règle |
|---|---|---|
| Sortie de l'écran de résultats (Rejouer, Pays suivant, Retour à la carte) | Interstitiel | Jamais avant la 4e manche du joueur ; au plus 1 toutes les 2 fins de manche éligibles ; 150 s entre deux pubs ; rien dans les 90 premières secondes d'une session ; rien après une manche de moins de 20 s. La pub passe avant l'action du bouton, qui s'exécute ensuite. |
| Résultats après une **victoire** sur un pays, bouton "Pub : +1 crédit" | Vidéo récompensée | 1 crédit de compétence en plus, une seule fois par pays conquis, en mode arbre de compétences. |
| Résultats après une **défaite**, bouton "Pub : adversaires plus faciles" | Vidéo récompensée | La manche suivante se joue avec 25 points de difficulté en moins. Proposé seulement quand la difficulté est d'au moins 5 %. |
| Options, bouton "Confidentialité des pubs" | Formulaire de consentement | Affiché quand la régie demande un point d'accès à la confidentialité. |
| Pendant la manche, au menu, au lancement | Rien | Conforme à la recommandation : pas de bannière, pas de pub à l'ouverture. |

Une vidéo récompensée que le joueur vient de regarder remplace l'interstitiel de cet écran de résultats. Le son du jeu est coupé pendant une pub. Toutes les valeurs se règlent dans `painter_io/Assets/Resources/Config/ads.json`, sans toucher au code.

## G.3 Écarts par rapport au tableau de la partie A.7

- **Placement de l'interstitiel** : à l'appui sur un bouton de sortie des résultats, et non avant l'écran de résultats. C'est une transition entre deux écrans, où le joueur ne risque pas de cliquer par accident, et l'écran de résultats reste visible tout de suite.
- **Récompense de victoire** : +1 crédit et non un doublement. Doubler aurait donné 276 crédits pour un arbre qui en coûte 129 ; avec +1 par pays, le maximum est de 46 crédits en plus des 138 de la campagne. Les crédits bonus ne comptent pas dans le budget de compétences des adversaires.
- **Récompense de défaite** : une baisse de difficulté d'une manche, plutôt qu'une charge de Lasso (le Lasso est désormais une compétence de l'arbre).
- **Non fait** : le bouton "Autres jeux" de promotion croisée, et la récompense "coup de pouce après plusieurs échecs" (la baisse de difficulté en tient lieu dès la première défaite).

## G.4 Ce qui manque pour gagner de l'argent avec

1. **Installer le plugin Google Mobile Ads** et compiler l'adaptateur AdMob (`painter_io/Assets/Scripts/Adapters/AdMobAdProvider.cs`). Il a été écrit d'après la documentation officielle lue le 2026-12-01 et n'a **jamais été compilé** : prévoir des corrections au premier build.
2. **Le compte AdMob**, l'app enregistrée, les deux blocs d'annonces, le message RGPD publié, la politique de confidentialité en ligne, `app-ads.txt`.
3. **Basculer la configuration** : `provider` à `admob` et les vrais identifiants (ceux livrés sont les identifiants de TEST de Google).
4. **Âge cible : tous âges** (décidé le 2026-12-02). Le jeu n'a pas d'écran d'âge, donc chaque joueur est traité comme un enfant : la configuration livrée porte `ageTreatment` à `child` et `maxAdContentRating` à `G`. Conséquences : la politique Familles de Google Play s'applique, AdMob reste utilisable (autocertifié Familles) mais AppLovin MAX, ironSource, Mintegral et Pangle sont exclus pour ce jeu [S15], [S19] ; pas de pubs personnalisées ni de formulaire de consentement, donc un revenu par pub plus faible qu'avec un public adulte (non mesuré). Reste à déclarer ce public dans la Play Console et à relire les règles de la politique Familles sur les formats de pub avant la sortie.
5. **Un achat "Supprimer les pubs"** : Painter.io n'a pas de boutique.
6. **La mesure** : aucun suivi du revenu par affichage ni de l'audience.
7. **iOS** : rien n'est prévu.

## G.5 Ce qui a été vérifié, et ce qui ne l'a pas été

- Vérifié par des tests automatiques : les règles de fréquence, la lecture de la configuration, le choix du fournisseur, les deux récompenses, l'interstitiel à la sortie des résultats, et le fait qu'une vidéo récompensée remplace l'interstitiel.
- Vu en image, dans l'éditeur seulement : l'écran de résultats avec le bouton de récompense et la pub simulée (`painter_io/TestResults/ads_results.png` et `ads_overlay.png`).
- **Non vérifié** : le déroulé dans un jeu construit (aucun build n'a été lancé), tout ce qui touche à AdMob, et l'effet des deux récompenses sur l'équilibre du jeu, qui sont des propositions à tester avec des joueurs.

---

## D. Questions ouvertes à trancher par le développeur

1. **Statut juridique** : micro-entreprise déjà créée ? Catégorie retenue (BIC), numéro de TVA intracommunautaire demandé, DES prévue ? À valider avec l'URSSAF ou un expert-comptable.
2. **Âge cible** de chaque jeu dans la Play Console : 13 ans et plus (simple, toutes les régies possibles) ou public incluant des enfants (politique Familles, AppLovin exclu) ? **Painter.io : tranché le 2026-12-02, tous âges** (voir G.4). Out of Sight reste à trancher.
3. **iOS ou non**, et quand ? Cela conditionne ATT, SKAdNetwork, Apple Search Ads, le compte Apple à 99 $ par an et un Mac pour compiler.
4. **Compte Google Play** : personnel ou d'organisation ? Créé avant ou après le 13 novembre 2023 (test fermé à 12 testeurs) ? Quelle adresse publique pour le statut commerçant ?
5. **Nom définitif de Painter.io** (le nom actuel est déjà pris par des clones).
6. **Pays visés** au lancement : France seulement, Europe, monde ? Le revenu par joueur et le coût par installation en dépendent directement.
7. **Modèle économique d'Out of Sight** : gratuit avec pubs et achat "sans pub", ou payant ? Avec 30 niveaux, la pub seule rapporte peu par joueur.
8. **Build web de Painter.io** : faisabilité technique (rendu, taille) et acceptation d'une exclusivité web de type Poki ?
9. **Budget d'acquisition** réellement disponible, et acceptation qu'il serve à mesurer plutôt qu'à rapporter.
10. **Étape 1 AdMob ou MAX directement** : ce document recommande AdMob d'abord, l'étude interne d'Out of Sight recommande MAX. À trancher en connaissance de cause.

## E. Ce qui n'a pas pu être vérifié

- Conditions de paiement éditeur de Pangle, InMobi, DT Exchange ; moyens de paiement de Meta Audience Network, Mintegral, Chartboost.
- Seuil de paiement exact d'AppLovin par moyen de paiement (la page lue renvoie au tableau de bord) et formulaires fiscaux exigés.
- Existence d'un seuil de trafic ou d'un processus d'approbation pour ouvrir un compte AppLovin MAX ou LevelPlay (rien trouvé).
- Version minimale de Unity pour LevelPlay 9, et façon dont LevelPlay récupère le consentement d'une CMP.
- Version courante du plugin MAX pour Unity.
- eCPM par format propres à la France en 2026 ; eCPM "app open" en Europe.
- CPI du casual et de l'hypercasual par pays et par canal en 2026 ; les fourchettes de [S30] n'ont pas de source nommée.
- Minimums d'entrée annonceur d'AppLovin, Mintegral, Moloco, Liftoff, Reddit ; nécessité exacte d'un MMP pour Meta, TikTok, Mintegral, Moloco sur Android.
- Offres gratuites d'Adjust, Singular, Tenjin, Kochava.
- Parts de revenus de CrazyGames et de Poki ; conditions actuelles d'itch.io pour les jeux web.
- Statut "trader" de Google Play (définition, échéances, données affichées) sur la page officielle.
- Taux de cotisations URSSAF 2026 de la micro-entreprise ; qualification BIC et obligations de DES à confirmer par une source officielle.
- Situation exacte des lois américaines de vérification d'âge et leur effet sur la publicité.
- Taux d'acceptation ATT global d'AppsFlyer (29 %), cité par une source tierce.
- Les signalements de retards de paiement LevelPlay (forum, anecdotique).
- Les chiffres Statista sur la France (juin 2023) repris de l'étude interne.

## F. Sources

Toutes consultées le 2026-12-01. "Extrait" = lu via le résumé du moteur de recherche, page non lue en entier.

| Id | Titre | Éditeur, date de la source | URL |
|---|---|---|---|
| S1 | What Are 1,000 Ad Impressions Worth? (benchmarks eCPM 2026) | Playio, 2026-10-05 | https://blog.playio.co/mobile-game-ecpm-benchmarks-2026 |
| S2 | Ad Monetization in Mobile Games, Benchmark Report 2026 | Tenjin, 2026-06-04, mis à jour le 2026-10-21 | https://tenjin.com/blog/ad-mon-gaming-2026/ |
| S3 | Gaming app market benchmarks for Q3 2026 | AppsFlyer, 2026-11-05 | https://www.appsflyer.com/?p=549948 |
| S4 | Are ad mediation platform wars back in 2026? | Gamigion, 15 janvier (année non affichée, 2026 d'après le titre) | https://www.gamigion.com/are-ad-mediation-platform-wars-back-in-2026/ |
| S5 | Payment thresholds | Aide AdMob | https://support.google.com/admob/answer/2772208?hl=en |
| S6 | Payment timelines | Aide AdMob | https://support.google.com/admob/answer/2772140?hl=en |
| S7 | When will my payment be processed? | Support Unity, mis à jour le 2025-07-25 | https://support.unity.com/hc/en-us/articles/6192555249940-When-will-my-payment-be-processed |
| S8 | Unity Advertising Additional Terms | Unity, 2026-06-30 | https://unity.com/legal/monetization-services-terms-of-service |
| S9 | Sunsetting ironSource Ads (FAQ) | Unity, mis à jour le 2026-11-16 | https://unity.com/products/ironsource-ads-sunset |
| S10 | LevelPlay Unity package changelog | Documentation Unity, version 9.6.0 du 2026-11-10 | https://docs.unity.com/en-us/grow/levelplay/sdk/unity/changelog |
| S11 | Get started, Google Mobile Ads Unity plugin | Google | https://developers.google.com/admob/unity/quick-start |
| S12 | Toggle on the Google Mobile Ads Next-Gen SDK in your Unity apps | Google Ads Developer Blog, 2026-06-08 | https://developers.google.com/ads/blog/posts/2026/06/toggle-on-google-mobile-ads-next-gen |
| S13 | Targeting, Google Mobile Ads Unity plugin (réglages d'âge et de classification) | Google | https://developers.google.com/admob/unity/targeting |
| S14 | MAX Unity integration | AppLovin | https://support.applovin.com/en/max/unity/overview/integration |
| S15 | MAX Unity privacy | AppLovin | https://support.applovin.com/en/max/unity/overview/privacy |
| S16 | Payment options and policies | AppLovin | https://support.applovin.com/en/max/faq/what-are-applovins-payment-options-policies |
| S17 | Meta Audience Network Policy | Meta | https://developers.facebook.com/docs/audience-network/optimization/best-practices/an-policy |
| S18 | About Audience Network Payments (extrait) | Aide Meta Business | https://www.facebook.com/business/help/1664302973836952 |
| S19 | Participate in the Families Self-Certified Ads SDK Program | Aide Google Play Console | https://support.google.com/googleplay/android-developer/answer/9283445 |
| S20 | Google consent management requirements for serving ads in the EEA, the UK and Switzerland | Aide AdMob | https://support.google.com/admob/answer/13554116?hl=en |
| S21 | Consent management platform for mobile games | Playio, 2026-11-19 | https://blog.playio.co/consent-management-platform-mobile-games |
| S22 | App testing requirements for new personal developer accounts (extrait) | Aide Google Play Console | https://support.google.com/googleplay/android-developer/answer/14151465?hl=en |
| S23 | App readiness | Aide AdMob | https://support.google.com/admob/answer/10564477?hl=en |
| S24 | Recommended interstitial implementations | Aide AdMob | https://support.google.com/admob/answer/6201350?hl=en |
| S25 | Better Ads Experiences, politique des annonces Google Play (extrait) | Aide Google Play Console | https://support.google.com/googleplay/android-developer/answer/12271244 |
| S26 | Mintegral Publisher Terms of Service (extrait) | Mintegral, 2026-04-29 | https://dev.mintegral.com/document/term-en.pdf |
| S27 | Payment Terms and Dates (extrait) | Documentation Chartboost | https://docs.chartboost.com/en/monetization/payments/payment-terms-dates/ |
| S28 | Getting Paid: Everything You Need to Know (extrait) | Aide Liftoff (Vungle) | https://support.vungle.com/hc/en-us/articles/203813080 |
| S29 | AppLovin blocks new waterfall lines for apps on rival mediation | PPC Land, 2026-11-16 | https://ppc.land/applovin-blocks-new-waterfall-lines-for-apps-on-rival-mediation/ |
| S30 | Mobile Game Soft Launch 2026: Markets, Budget and Kill Criteria | Game Growth Advisor, 2025-12-16, mis à jour le 2026-11-12 | https://gamegrowthadvisor.com/blog/2025-12-16-mobile-soft-launch-complete-guide/ |
| S31 | Mobile Game KPIs 2026: 20 Benchmarks You Can Actually Source | Game Growth Advisor, 2026-03-17, mis à jour le 2026-11-17 | https://gamegrowthadvisor.com/blog/2026-03-17-mobile-game-kpis-benchmarks-2026/ |
| S32 | Adjust: Gaming App Insights Report 2026 (résumé) | GameDev Reports, 2026-04-15 ; données de janvier 2024 à janvier 2026 | https://gamedevreports.substack.com/p/adjust-gaming-app-insights-report |
| S33 | Google App campaigns for mobile games | Playio, 2026-11-03 (aide Google Ads vérifiée en octobre 2026 selon l'article) | https://blog.playio.co/google-app-campaigns-mobile-games |
| S34 | Best practices for App campaigns (extrait) | Aide Google Ads | https://support.google.com/google-ads/answer/14104492?hl=en |
| S35 | Measure app conversions with Google Play ; About App campaigns for pre-registration (extraits) | Aide Google Ads | https://support.google.com/google-ads/answer/6255257?hl=en |
| S36 | About budgets for ads in TikTok Ads Manager (extrait) | Aide TikTok Ads | https://ads.tiktok.com/help/article/budget?lang=en |
| S37 | Advantage+ App Campaigns ; App Events FAQ (extraits) | Meta for Developers | https://developers.facebook.com/docs/app-ads/advantage-app-campaigns |
| S38 | How to launch your first Unity Ads user acquisition campaign | Unity, 2026-09-24 | https://unity.com/resources/unity-ads-user-acquisition-campaign |
| S39 | AppLovin opens self-serve advertising platform to all advertisers | PocketGamer.biz, 2026-06-29 | https://www.pocketgamer.biz/applovin-opens-self-serve-advertising-platform-to-all-advertisers/ |
| S40 | Compare Apple Ads solutions | Apple Ads | https://ads.apple.com/app-store/help/apple-ads-basic/0001-compare-apple-ads-solutions |
| S41 | Pricing | AppsFlyer | https://appsflyer.com/pricing?view=full |
| S42 | The State of Fraud for Marketers, 2026 Edition (extrait) | AppsFlyer, 2026-06-10 | https://www.appsflyer.com/resources/reports/mobile-ad-fraud-state |
| S43 | Requirements | Documentation CrazyGames | https://docs.crazygames.com/requirements/intro/ |
| S44 | Revenue deal types | Poki for Developers | https://developers.poki.com/guide/revenue-deal-types |
| S45 | How Much Will Your Game Earn From Ads? A Mobile Game Ad Revenue Calculator | Playio, 2026-10-16 | https://blog.playio.co/mobile-game-ad-revenue-calculator |
| S46 | Créateur d'app mobile : monétisation et fiscalité 2026 | Hayot Expertise, 2026-06-21 | https://hayot-expertise.fr/blog/createur-app-mobile-monetisation-fiscalite |
| S47 | Micro-entrepreneur : déclaration de revenus ; seuils de TVA 2026 (extraits) | economie.gouv.fr, 2026-03-23, et sites spécialisés | https://www.economie.gouv.fr/entreprises/micro-entrepreneur-auto-entrepreneur-declaration-revenus |
| S48 | Applications mobiles : la CNIL publie ses recommandations (extrait) | CNIL, septembre 2024, mise à jour le 2025-04-08 | https://www.cnil.fr/fr/recommandations-applications-mobiles |
| S49 | Casual Games Market in 2026 (données Liftoff 2022 à 2023) | Udonis, 2026-01-08 | https://www.blog.udonis.co/mobile-marketing/mobile-games/casual-games |
| S50 | Mobile apps CPI 2026 | Mapendo, 2026 (date exacte non indiquée) | https://mapendo.co/blog/mobile-apps-cpi-2026-the-ultimate-report-for-app-marketers |
| S51 | The Economic Value of User Tracking for Publishers (Laub, Miller, Skiera) | arXiv 2303.10906, données 2023, cité par S21 | https://arxiv.org/abs/2303.10906 |
| S53 | Étude interne : quelle régie publicitaire pour Out of Sight | Projet Out of Sight, 2026-11-24 | fichier local `out_of_sight/docs/next/ADS_STUDY.md` |
| S55 | Mintegral Advertiser Terms of Service (extrait) | Mintegral, 2026-04-01 | https://cdn-adn.rayjump.com/cdn-adn/doc/mintegral-adv/advertiser-terms-of-service-en.pdf |
| S56 | Open revenue sharing (extrait) | itch.io, 2015 | https://itch.io/updates/introducing-open-revenue-sharing |
| S58 | How to Set Up AppLovin or Axon Ads: A 2026 Playbook (extrait) | Segwise, 2026 | https://segwise.ai/blog/how-to-set-up-applovin-axon-ads |
| S59 | Key Developments With State App Store Accountability Acts (extrait) ; articles secondaires sur la règle COPPA révisée | Wiley, 2026, et blogs | https://www.wiley.law/alert-Key-Developments-With-State-App-Store-Accountability-Acts-as-Texas-Act-Takes-Effect |
| S60 | Navigating the AppLovin decision: a guide for developers with kids and mixed audiences (extrait) | Kidoz | https://kidoz.net/blog/navigating-the-applovin-decision-a-guide-for-developers-with-kids-and-mixed-audiences |
| S65 | Google Play Trader Status (extraits, sources tierces) | fdaytalk et autres, 2026 | https://www.fdaytalk.com/google-play-trader-status/ |

[S1]: https://blog.playio.co/mobile-game-ecpm-benchmarks-2026
[S2]: https://tenjin.com/blog/ad-mon-gaming-2026/
[S3]: https://www.appsflyer.com/?p=549948
[S4]: https://www.gamigion.com/are-ad-mediation-platform-wars-back-in-2026/
[S5]: https://support.google.com/admob/answer/2772208?hl=en
[S6]: https://support.google.com/admob/answer/2772140?hl=en
[S7]: https://support.unity.com/hc/en-us/articles/6192555249940-When-will-my-payment-be-processed
[S8]: https://unity.com/legal/monetization-services-terms-of-service
[S9]: https://unity.com/products/ironsource-ads-sunset
[S10]: https://docs.unity.com/en-us/grow/levelplay/sdk/unity/changelog
[S11]: https://developers.google.com/admob/unity/quick-start
[S12]: https://developers.google.com/ads/blog/posts/2026/06/toggle-on-google-mobile-ads-next-gen
[S13]: https://developers.google.com/admob/unity/targeting
[S14]: https://support.applovin.com/en/max/unity/overview/integration
[S15]: https://support.applovin.com/en/max/unity/overview/privacy
[S16]: https://support.applovin.com/en/max/faq/what-are-applovins-payment-options-policies
[S17]: https://developers.facebook.com/docs/audience-network/optimization/best-practices/an-policy
[S18]: https://www.facebook.com/business/help/1664302973836952
[S19]: https://support.google.com/googleplay/android-developer/answer/9283445
[S20]: https://support.google.com/admob/answer/13554116?hl=en
[S21]: https://blog.playio.co/consent-management-platform-mobile-games
[S22]: https://support.google.com/googleplay/android-developer/answer/14151465?hl=en
[S23]: https://support.google.com/admob/answer/10564477?hl=en
[S24]: https://support.google.com/admob/answer/6201350?hl=en
[S25]: https://support.google.com/googleplay/android-developer/answer/12271244
[S26]: https://dev.mintegral.com/document/term-en.pdf
[S27]: https://docs.chartboost.com/en/monetization/payments/payment-terms-dates/
[S28]: https://support.vungle.com/hc/en-us/articles/203813080
[S29]: https://ppc.land/applovin-blocks-new-waterfall-lines-for-apps-on-rival-mediation/
[S30]: https://gamegrowthadvisor.com/blog/2025-12-16-mobile-soft-launch-complete-guide/
[S31]: https://gamegrowthadvisor.com/blog/2026-03-17-mobile-game-kpis-benchmarks-2026/
[S32]: https://gamedevreports.substack.com/p/adjust-gaming-app-insights-report
[S33]: https://blog.playio.co/google-app-campaigns-mobile-games
[S34]: https://support.google.com/google-ads/answer/14104492?hl=en
[S35]: https://support.google.com/google-ads/answer/6255257?hl=en
[S36]: https://ads.tiktok.com/help/article/budget?lang=en
[S37]: https://developers.facebook.com/docs/app-ads/advantage-app-campaigns
[S38]: https://unity.com/resources/unity-ads-user-acquisition-campaign
[S39]: https://www.pocketgamer.biz/applovin-opens-self-serve-advertising-platform-to-all-advertisers/
[S40]: https://ads.apple.com/app-store/help/apple-ads-basic/0001-compare-apple-ads-solutions
[S41]: https://appsflyer.com/pricing?view=full
[S42]: https://www.appsflyer.com/resources/reports/mobile-ad-fraud-state
[S43]: https://docs.crazygames.com/requirements/intro/
[S44]: https://developers.poki.com/guide/revenue-deal-types
[S45]: https://blog.playio.co/mobile-game-ad-revenue-calculator
[S46]: https://hayot-expertise.fr/blog/createur-app-mobile-monetisation-fiscalite
[S47]: https://www.economie.gouv.fr/entreprises/micro-entrepreneur-auto-entrepreneur-declaration-revenus
[S48]: https://www.cnil.fr/fr/recommandations-applications-mobiles
[S49]: https://www.blog.udonis.co/mobile-marketing/mobile-games/casual-games
[S50]: https://mapendo.co/blog/mobile-apps-cpi-2026-the-ultimate-report-for-app-marketers
[S51]: https://arxiv.org/abs/2303.10906
[S53]: ../out_of_sight/docs/next/ADS_STUDY.md
[S55]: https://cdn-adn.rayjump.com/cdn-adn/doc/mintegral-adv/advertiser-terms-of-service-en.pdf
[S56]: https://itch.io/updates/introducing-open-revenue-sharing
[S58]: https://segwise.ai/blog/how-to-set-up-applovin-axon-ads
[S59]: https://www.wiley.law/alert-Key-Developments-With-State-App-Store-Accountability-Acts-as-Texas-Act-Takes-Effect
[S60]: https://kidoz.net/blog/navigating-the-applovin-decision-a-guide-for-developers-with-kids-and-mixed-audiences
[S65]: https://www.fdaytalk.com/google-play-trader-status/
