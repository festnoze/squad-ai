# Guide AppLovin MAX : l'étape 2, pour Out of Sight

Date : 2026-12-03. À lire après [regies_guide_admob.md](regies_guide_admob.md). Ce guide ne concerne **pas** Painter.io :
AppLovin interdit son SDK dans les apps soumises à la politique Familles de Google Play.

Sources : `out_of_sight/docs/next/ADS_STUDY.md` (section 7, 2026-11-24) et [regies_publicitaires.md](regies_publicitaires.md)
(2026-12-01). Le plugin MAX n'a jamais été installé dans le projet : les noms de menus et la version du plugin sont à
revérifier le jour de l'installation.

Colonne "Qui" : **Toi**, **Claude**, **Ensemble**.

---

## Ce que MAX change

Avec AdMob seul, les pubs viennent des annonceurs de Google. Avec MAX, chaque affichage est mis aux enchères entre
plusieurs régies (AppLovin, Google, Unity Ads, Meta...) et la mieux-disante l'emporte. Sur les pubs plein écran, c'est
en général mieux payé, à condition d'avoir assez de trafic pour intéresser les enchérisseurs.

Dans le jeu, rien ne change pour le joueur : mêmes emplacements, mêmes règles de fréquence. On remplace seulement
l'adaptateur (`"provider": "applovin_max"` dans `ads.json`).

## Quand s'y mettre

Pas avant d'avoir, sur Out of Sight avec AdMob :

- plus de 1 000 à 2 000 joueurs actifs par jour, ou un revenu stable au-dessus de 150 à 200 € par mois ;
- quelques semaines de chiffres AdMob, qui serviront de point de comparaison.

En dessous, chaque régie branchée derrière MAX mettrait des mois à atteindre son seuil de paiement (100 $ en général),
et l'écart avec AdMob ne serait pas mesurable.

## Conditions à connaître

- **Public** : Out of Sight doit être déclaré 13 ans et plus. Si le public inclut des enfants, MAX est exclu.
- **Compte AdMob toujours nécessaire** : pour les enchères Google dans MAX, et parce que la fenêtre de consentement
  affichée par MAX est le message RGPD publié dans AdMob.
- **Paiements séparés** : AppLovin paie la part AppLovin (le 15 du mois suivant, seuil de 100 $), Google paie la part
  Google, Unity la part Unity, etc.
- **Fiscalité** : AppLovin est une société américaine et demande un formulaire W-8BEN (particulier) ou W-8BEN-E
  (société). Non vérifié sur une source primaire.

---

## Les étapes

### A. Comptes et tableau de bord

| # | Étape | Qui | Remarque |
|---|---|---|---|
| A1 | Créer le compte sur dash.applovin.com, compléter paiement et formulaire fiscal | Toi | |
| A2 | Noter la **clé SDK** (Account > General > Keys) et me la transmettre | Ensemble | |
| A3 | Créer un bloc **Interstitial** et un bloc **Rewarded** pour Android, paquet `com.outofsight.game` | Toi, je te guide | Noter les deux identifiants de bloc |
| A4 | Activer les régies (Manage > Networks) : Google (enchères AdMob, en liant le compte AdMob) et Unity Ads pour commencer | Toi, je te guide | Unity Ads demande un compte Unity et le jeu déclaré chez eux. Ne pas en activer plus de deux ou trois au début |
| A5 | Vérifier que le message RGPD est toujours publié dans AdMob | Toi | Fait à l'étape AdMob |

### B. Unity

| # | Étape | Qui | Remarque |
|---|---|---|---|
| B1 | Installer le plugin MAX pour Unity (installeur de la page d'intégration AppLovin, ou son registre de paquets) | Claude | Ajoute le paquet `com.applovin.mediation.ads` et l'outil de dépendances EDM4U, déjà présent grâce à AdMob |
| B2 | Integration Manager : clé SDK, adaptateurs des régies activées en A4, identifiant d'app AdMob | Claude | |
| B3 | Réglages de confidentialité : activer le flux "Terms and Privacy Policy", renseigner l'adresse de la politique | Claude | C'est ce flux qui affiche la fenêtre de consentement aux joueurs européens |
| B4 | Résoudre les dépendances Android (Jetifier activé) | Claude | Risque de conflit avec les versions tirées par le plugin Google : étape fragile |
| B5 | Ajouter le symbole `OOS_ADS_APPLOVIN_MAX`, compiler `ApplovinMaxAdProvider.cs`, corriger les écarts d'API | Claude | L'adaptateur a été écrit d'après la documentation du plugin 8.x, sans le SDK |
| B6 | `ads.json` : `"provider": "applovin_max"`, les deux identifiants de bloc, `"showMediationDebugger": true` pour le premier test | Claude | |
| B7 | Décider du sort de l'adaptateur AdMob | Ensemble | Le garder permet de revenir en arrière en changeant une ligne de `ads.json` |
| B8 | Construire l'APK de test | Claude | |

### C. Test

| # | Étape | Qui | Remarque |
|---|---|---|---|
| C1 | Activer le mode test de MAX pour ton téléphone (identifiant publicitaire de l'appareil) | Toi | Même règle qu'avec AdMob : jamais de clic sur une vraie pub dans son propre jeu |
| C2 | Ouvrir le débogueur de médiation au lancement : chaque régie activée doit être en vert | Toi, je lis les journaux | |
| C3 | Refaire la liste de vérification du guide AdMob (consentement, interstitiel, rewarded, reprise du son, mode avion) | Toi | |
| C4 | Remettre `"showMediationDebugger": false` | Claude | |

### D. Publication

| # | Étape | Qui | Remarque |
|---|---|---|---|
| D1 | Ajouter à `app-ads.txt` les lignes fournies par AppLovin et par chaque régie activée | Claude rédige, Toi mets en ligne | |
| D2 | Mettre à jour la section Sécurité des données de la Play Console si de nouvelles régies collectent d'autres données | Toi, avec une fiche que je prépare | |
| D3 | Publier la mise à jour | Toi | |

### E. Comparer avant de trancher

Ne pas basculer tous les joueurs d'un coup. Deux façons de comparer :

- **Simple** : publier la version MAX, attendre 2 à 4 semaines, comparer le revenu par joueur actif et par jour avec la
  période AdMob précédente. Imprécis (les saisons comptent : le quatrième trimestre paie mieux), mais sans travail.
- **Rigoureuse** : la moitié des joueurs sur AdMob, l'autre sur MAX, au même moment. Je peux l'ajouter : le choix du
  fournisseur se fait déjà dans `ads.json`, il faut un tirage au sort par joueur et la mesure du revenu par affichage.

Dans les deux cas, on regarde le revenu **par joueur** et le nombre de joueurs qui reviennent, pas seulement le prix
des pubs.

---

## Ce qui peut mal tourner

| Symptôme | Cause probable | Qui corrige |
|---|---|---|
| Erreur de build Gradle (classes en double) | Deux SDK tirent des versions différentes d'une même bibliothèque | Claude |
| Une régie reste rouge dans le débogueur | Adaptateur manquant, ou jeu non déclaré dans le compte de cette régie | Claude pour l'adaptateur, Toi pour le compte |
| Pas de fenêtre de consentement en France | Flux de confidentialité non activé, ou message RGPD non publié dans AdMob | Claude, puis Toi |
| Peu de pubs AppLovin au début | App neuve : les enchères montent avec le volume | Attendre |
| Revenu total en baisse par rapport à AdMob seul | Trafic insuffisant pour la médiation | Revenir à `"provider": "admob"` |

## À savoir sur le contexte

- AppLovin ne laisserait plus créer de nouvelles lignes publicitaires aux apps qui utilisent une autre médiation que
  MAX (rapporté le 2026-11-16, non annoncé officiellement). C'est un argument pour MAX si la part AppLovin compte.
- De gros éditeurs sont au contraire passés de MAX à la médiation AdMob en 2026. Aucune médiation n'est la meilleure
  pour tous : d'où la comparaison de la partie E.
