# Guide AdMob : de zéro aux premières vraies pubs

Date : 2026-12-03. Étape 1 du [plan d'intégration](regies_plan_integration.md), pour Out of Sight et Painter.io.

Les faits (seuils, délais, règles) viennent de [regies_publicitaires.md](regies_publicitaires.md) (2026-12-01) et de
`painter_io/docs/ADS.md`. Les noms exacts des menus AdMob et Play Console peuvent avoir changé : si un écran ne
correspond pas, dis-le moi plutôt que de chercher.

Colonne "Qui" : **Toi**, **Claude**, **Ensemble** (tu fournis une information ou tu regardes un écran, je fais le reste).

---

## Vue d'ensemble

Il y a deux pistes qui avancent en même temps :

- **Piste technique** (parties B et C) : le jeu affiche des pubs de TEST de Google. Elle ne demande aucun compte, je
  peux la faire tout de suite.
- **Piste administrative** (parties A et D) : comptes, textes légaux, déclarations. Elle est à toi, et certains délais
  sont longs.

Les deux se rejoignent en partie E : on remplace les identifiants de test par les vrais, et on publie.

---

## A. Avant de toucher à AdMob

| # | Étape | Qui | Remarque |
|---|---|---|---|
| A1 | Statut juridique (micro-entreprise) | Toi | Nécessaire pour encaisser des revenus réguliers. À valider avec l'URSSAF ou un comptable (document de décision, A.5) |
| A2 | Compte développeur Google Play (environ 25 $, une fois) | Toi | Un compte personnel créé après le 13 novembre 2023 impose un test fermé de 12 testeurs pendant 14 jours avant la production |
| A3 | Choisir le public de chaque jeu | Toi | Painter.io : tous âges (décidé). Out of Sight : 13 ans et plus conseillé, sinon pas de pubs ciblées |
| A4 | Rédiger la politique de confidentialité, en français et en anglais | Claude | J'ai besoin de ton nom ou de celui de l'entreprise, et d'une adresse e-mail de contact |
| A5 | Avoir un site web à toi | Toi | Un nom de domaine simple suffit. Une page GitHub gratuite convient aussi : je peux la préparer, tu la publies |
| A6 | Mettre en ligne la politique de confidentialité | Toi | Son adresse sera demandée par AdMob et par la Play Console |

---

## B. Créer le compte AdMob et déclarer les jeux

| # | Étape | Qui | Remarque |
|---|---|---|---|
| B1 | Créer le compte sur apps.admob.com avec le compte Google de la Play Console | Toi | |
| B2 | Renseigner le profil de paiement : type (particulier ou entreprise), adresse, puis coordonnées bancaires | Toi | Le type se change difficilement ensuite : régler A1 d'abord. Google vérifie l'identité et l'adresse avant le premier paiement |
| B3 | Ajouter chaque jeu : plateforme Android, "pas encore publié" | Toi | Noter l'**identifiant d'app** de chaque jeu, de la forme `ca-app-pub-XXXX~YYYY` |
| B4 | Pour chaque jeu, créer un bloc **Interstitiel** et un bloc **Avec récompense** | Toi | Noter les deux **identifiants de bloc**, de la forme `ca-app-pub-XXXX/ZZZZ`. Garder les réglages par défaut |
| B5 | Out of Sight : Confidentialité et messages > RGPD > créer le message, y mettre l'adresse de la politique, **publier** | Toi | Un message créé mais non publié ne s'affiche pas. Garder les boutons Accepter et Refuser au même niveau |
| B6 | Painter.io : pas de message à créer pour l'instant | | Les joueurs sont traités comme des enfants : aucune fenêtre de consentement ne s'affiche et les pubs ne sont pas ciblées |
| B7 | Réglages de l'app dans AdMob : plafond de classification des pubs | Toi | Le jeu envoie aussi ce plafond depuis `ads.json` (Painter.io : G). Out of Sight : T proposé |
| B8 | Me transmettre les identifiants de B3 et B4 | Ensemble | Ils ne sont pas secrets. Six valeurs en tout : un identifiant d'app et deux blocs par jeu |

---

## C. Installer et faire tourner le SDK (pubs de test)

Aucun compte n'est nécessaire : les deux `ads.json` contiennent déjà les identifiants de TEST officiels de Google.

### C.1 Painter.io

| # | Étape | Qui | Remarque |
|---|---|---|---|
| C1 | Ajouter le registre OpenUPM et le paquet `com.google.ads.mobile` dans `Packages/manifest.json` | Claude | Le symbole `PIO_ADS_ADMOB` s'active tout seul quand le paquet est présent |
| C2 | Renseigner l'identifiant d'app dans les réglages du plugin (Assets > Google Mobile Ads > Settings) | Claude | Avec l'identifiant de test d'abord. **Un build Android sans cet identifiant plante au lancement** |
| C3 | Résoudre les dépendances Android (outil EDM4U livré avec le plugin) | Claude | C'est l'étape la plus fragile avec Unity 6 : conflits de versions Gradle possibles |
| C4 | Compiler `AdMobAdProvider.cs` et corriger les écarts d'API | Claude | L'adaptateur a été écrit d'après la documentation, sans le SDK |
| C5 | Vérifier les exigences Android : API minimale 24, API cible 35 ou plus | Claude | Le projet est à 25 en minimal, la cible suit le SDK installé |
| C6 | `ads.json` : `"mode": "test"` (les identifiants de test de Google sont dans le code) | Claude | Fait le 2026-12-04. `"mode"` vaut `simulated`, `test` ou `real` : voir `painter_io/docs/ADS.md`, section "The mode" |
| C7 | Construire un APK de test | Toi (ta préférence pour ce jeu), ou Claude sur demande | |
| C8 | Installer sur ton téléphone et vérifier (liste ci-dessous) | Toi | Si le téléphone est branché en USB avec le débogage activé, je lis les journaux |

### C.2 Out of Sight

| # | Étape | Qui | Remarque |
|---|---|---|---|
| C9 | Installer le même plugin (C1 à C3) | Claude | |
| C10 | Écrire `AdMobAdProvider.cs` pour Out of Sight, derrière un symbole `OOS_ADS_ADMOB` | Claude | Porté depuis celui de Painter.io une fois compilé. Le bloc `providers.admob` existe déjà dans `ads.json` |
| C11 | Ajouter le réglage d'âge et le plafond de classification dans la configuration | Claude | Dépend de ta décision A3 |
| C12 | Rendre le bouton "Confidentialité des pubs" accessible depuis les options | Claude | Aujourd'hui il n'est que dans la boutique |
| C13 | `ads.json` : `"provider": "admob"`, `simulatedEveryLevelEnd` à `false` | Claude | |
| C14 | (Conseillé) Ajouter un bouton rewarded, par exemple "Voir un indice" sur l'écran d'échec | Claude, après ton accord sur la récompense | C'est le format le mieux payé, et aucun bouton ne l'utilise dans ce jeu |
| C15 | APK de test, installation, vérification | Claude construit, Toi testes | |

### Liste de vérification sur téléphone

Une pub de test porte la mention "Test Ad" ou "Annonce test". Si elle n'apparaît pas, ne pas insister : me transmettre
ce que tu vois.

1. Le jeu se lance sans planter.
2. Out of Sight seulement : au premier lancement en France, la fenêtre de consentement s'affiche (une fois le message
   publié, étape B5). Tester une fois "Accepter", puis réinstaller et tester "Refuser" : le jeu doit rester jouable.
3. L'interstitiel apparaît au bon moment (Painter.io : en quittant les résultats à partir de la 4e manche ; Out of
   Sight : en fin de niveau à partir du niveau 4). Pour le voir plus vite, je peux baisser provisoirement les seuils.
4. On peut fermer la pub, le jeu reprend, la musique revient.
5. Le bouton rewarded donne bien la récompense après la vidéo, et rien si on la quitte avant la fin.
6. Le bouton "Confidentialité des pubs" rouvre la fenêtre de consentement (Out of Sight).
7. Sans réseau (mode avion) : le jeu fonctionne normalement, sans pub et sans blocage.

---

## D. Préparer la publication

| # | Étape | Qui | Remarque |
|---|---|---|---|
| D1 | Rédiger `app-ads.txt` (une ligne fournie par AdMob, avec ton identifiant d'éditeur) | Claude, avec l'identifiant `pub-XXXX` de ton compte | |
| D2 | Le mettre en ligne à la racine du site (`https://tonsite/app-ads.txt`) | Toi | Ce site doit être celui déclaré comme site du développeur dans la fiche Play |
| D3 | Créer la clé de signature de publication dans Unity (Publishing Settings > Keystore Manager) | Toi, je te guide | **Sauvegarder le fichier et le mot de passe** : sans eux, plus aucune mise à jour possible. Je ne dois pas connaître le mot de passe |
| D4 | Construire l'AAB signé (le format exigé par Google Play) | Claude, ou Toi dans Unity | Out of Sight produit aujourd'hui un APK signé avec la clé de debug |
| D5 | Préparer la fiche de réponses "Sécurité des données" (ce que le SDK Google collecte : identifiant publicitaire, données d'usage et de diagnostic, position approximative) | Claude | À recopier dans la Play Console |
| D6 | Play Console : créer l'app, fiche du store, classification du contenu, "Contient des annonces", Sécurité des données, Public cible, adresse de la politique de confidentialité | Toi | Painter.io : tous âges, et accepter la politique Familles. Out of Sight : selon A3 |
| D7 | Painter.io : relire les règles de la politique Familles sur les formats de pub | Ensemble | Non vérifié ligne à ligne à ce jour (voir `painter_io/docs/ADS.md`) |
| D8 | Statut "commerçant" demandé par Google Play dans l'UE | Toi | Tes coordonnées peuvent être affichées sur la fiche : prévoir une adresse professionnelle si besoin |

---

## E. Passer aux vraies pubs

À faire dans cet ordre.

| # | Étape | Qui | Remarque |
|---|---|---|---|
| E1 | Remplacer les identifiants de test par les vrais, dans `ads.json` et dans les réglages du plugin | Claude | |
| E2 | Déclarer ton téléphone comme appareil de test dans AdMob (Paramètres > Appareils de test) | Toi | Il recevra des pubs de test même avec les vrais identifiants. **Ne jamais toucher une vraie pub dans son propre jeu** |
| E3 | Envoyer l'AAB en test interne, puis en test fermé si ton compte l'exige (12 testeurs, 14 jours) | Toi | Demander aux testeurs de ne pas cliquer sur les pubs pour "aider" |
| E4 | Passer en production | Toi | |
| E5 | Dans AdMob, lier l'app à sa fiche Google Play | Toi | Déclenche l'examen de l'app par AdMob, 2 à 3 jours en général. Avant, peu ou pas de vraies pubs sont servies |
| E6 | Vérifier dans AdMob que `app-ads.txt` est reconnu | Toi | Peut prendre un jour ou deux |

---

## F. Après le lancement

- **Les premiers jours, le taux de remplissage est faible** : c'est normal pour une app neuve.
- **Regarder une fois par semaine**, dans AdMob : le nombre d'affichages, le revenu pour 1 000 affichages (eCPM), le
  taux de remplissage. Dans la Play Console : le nombre de joueurs et les désinstallations.
- **Ne changer qu'un réglage à la fois** dans `ads.json` (par exemple `everyNLevelEnds`), et attendre une à deux
  semaines avant de conclure.
- **Paiement** : les gains du mois sont arrêtés début du mois suivant et payés vers le 21, si le seuil de 70 € est
  atteint. Sinon ils se reportent.
- **Quand passer à l'étape 2** : plus de 1 000 à 2 000 joueurs actifs par jour, ou plus de 150 à 200 € par mois. Voir
  le plan d'intégration, sections 3.2 et 3.3.

---

## Ce qui peut mal tourner

| Symptôme | Cause probable | Qui corrige |
|---|---|---|
| Le jeu plante au lancement sur Android | Identifiant d'app absent des réglages du plugin | Claude |
| Erreur de build Gradle après l'installation du plugin | Dépendances Android non résolues ou en conflit | Claude |
| Aucune pub avec les vrais identifiants, tout marche avec ceux de test | App pas encore publiée ou pas encore examinée par AdMob ; compte de paiement incomplet | Toi (attendre, ou compléter le compte) |
| La fenêtre de consentement ne s'affiche pas | Message RGPD non publié, ou consentement déjà donné sur ce téléphone | Toi pour la publication ; je peux ajouter une remise à zéro pour les tests |
| Message "service d'annonces limité" dans AdMob | Compte ou app en cours d'évaluation | Toi (attendre), sans chercher à générer du trafic artificiel |
| Compte suspendu pour "activité incorrecte" | Clics sur ses propres pubs, ou testeurs trop zélés | Toi (recours auprès de Google) ; à éviter absolument |
