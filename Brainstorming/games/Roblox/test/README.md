# Roblox - test minimal jouable

Jeu de test : 10 pieces dorees qui tournent sur place, chacune posee sur une plateforme d'un parcours au-dessus du vide. Le joueur ramasse les pieces en les touchant, le compteur "Coins" s'affiche dans la liste des joueurs (leaderstats). Il doit ensuite atteindre la sortie verte : il ne gagne que s'il a toutes les pieces, sinon un message indique combien il en manque. Quand toutes sont ramassees, elles reapparaissent apres 5 secondes.

Si le joueur meurt (chute dans le vide incluse), toutes les pieces reapparaissent et son compteur repart de zero. A la sortie, avec toutes les pieces, une pop-up "Fin du niveau" s'affiche (script client `LevelPopup`) ; sinon un message indique le nombre de pieces manquantes.

Le module jour-nuit du template (`Workspace.DayNightClock`) a ete supprime ; l'heure reste fixee a 15h.

Place sauvegardee : `Place1.rbxl` dans ce dossier.

## Contenu

- `src/ServerScriptService/CoinCollector.server.lua` : logique serveur (leaderstats, collecte, rotation, respawn). Source de verite versionnee.
- Zone de test dans le workspace Studio : dossier `MinimalTest` (sol 200x200 a z = 2000, spawn, dossier `Coins`), volontairement loin de l'origine.

## Mise en place dans Roblox Studio

1. Ouvrir la place dans Studio.
2. Copier le contenu de `CoinCollector.server.lua` dans un `Script` nomme `CoinCollector` dans `ServerScriptService`.
3. Creer le dossier `MinimalTest` dans `Workspace` avec :
   - `Floor` : Part 14 x 1 x 14 a (0, 0, 2000), ancree (sol de depart)
   - `TestSpawn` : SpawnLocation 12 x 1 x 12 a (0, 1, 2000), ancree, Neutral = true
   - `Platforms` : 10 Part 12 x 1 x 12 ancrees, `Platform k` a (0, y, 2000 - 20k) avec y = 1 + 2 * (k % 2)
   - `Coins` : 10 Part cylindriques 0.4 x 3 x 3 (Shape Cylinder), ancrees, CanCollide = false, orientees verticalement (le disque fait face a X ; le script les fait tourner autour de l'axe Y, comme une piece qui tourne sur elle-meme), `Coin k` a (0, y + 4, 2000 - 20k) au-dessus de la plateforme k
   - `Exit` : Part 16 x 1 x 16 a (0, 1, 1780), ancree (arrivee verte)
   - Lighting : ClockTime = 15 et un Atmosphere (couleur bleu clair) pour le ciel
4. Desactiver les SpawnLocation d'origine du template si on veut spawn dans la zone de test.
5. Play (F5) : marcher jusqu'aux pieces, puis jusqu'a la sortie.

## Verifie

- Lancement en Play via le MCP Roblox : aucune erreur console, script present sur le serveur.
- Collecte testee cote serveur : deux contacts simules donnent `Coins = 2` et marquent la piece comme ramassee.
- Non verifie : rendu visuel et comportement avec un vrai client (clavier, camera).
