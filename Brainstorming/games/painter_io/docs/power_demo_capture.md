# Captures des démonstrations de pouvoirs

Les vidéos de `Assets/Resources/PowerDemos` sont muettes et durent au maximum cinq secondes. Quinze sont issues des
vraies simulations et du rendu du jeu : `Inertia`, `Coalescence`, `Propagation`, `ScorchedEarth`, `Conduction`,
`ArcReach`, `KillInheritance`, `BoostBonus`, `ShieldBonus`, `SelfCross`, `Lasso`, `SparkSpeed`, `BorderRide`,
`SeveredTerritory` et `BridgeBand`. Les trois autres (`ConquestGoal`, `RoundDuration` et `BotDifficulty`) sont des
illustrations schématiques identifiées comme telles dans les vidéos. La ligne `CountryScale` (taille des pays) a été
supprimée le 2026-12-04 (`docs/COUNTRY_SIZE.md`) : sa vidéo n'est plus générée.
Le générateur `tools/generate_power_demos.py` ne remplace pas les vidéos existantes par défaut : utiliser `--id <PowerId>
--force` uniquement pour remplacer volontairement une vidéo. Le lecteur prépare uniquement le clip sélectionné et
l'arrête à la fermeture de la fiche.

Le captureur est inerte sans `-powerdemocapture`. Avec cet argument, il utilise une sauvegarde de test et des statistiques
en mémoire, crée des scénarios déterministes, rend les deux caméras du jeu dans une texture hors écran et enregistre des
PNG à 15 images par seconde simulée. La propagation utilise des cellules plus grandes et un intervalle plus court pour
visualiser la croissance ; pour l'héritage et la terre brûlée, le scénario déclenche une coupure contrôlée. Les autres
effets se déclenchent par les interactions de la simulation. Les journaux indiquent les événements effectivement obtenus.

Exemple PowerShell, après construction Windows via le verrou `tools/unity.ps1` et le `Builder.BuildWindows` du projet :

```powershell
$captureDir = Join-Path $env:TEMP 'painter-power-capture'
New-Item -ItemType Directory -Force $captureDir | Out-Null
$exe = (Resolve-Path 'Build/power-capture/PainterIO.exe').Path
$arguments = @('-powerdemocapture', $captureDir, '-powerdemorules', '-screen-width', '640',
               '-screen-height', '360', '-screen-fullscreen', '0', '-mute', '-logFile',
               (Join-Path $captureDir 'capture.log'))
$process = Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -PassThru
$process.WaitForExit()
```

Sans sélecteur, le captureur enregistre étincelle, lasso, propagation, bonus, conduction, bord, croisement libre et les
scénarios de traits. `-powerdemonew` isole coalescence / terre brûlée / héritage / inertie ; `-powerdemoarc` isole l'arc ;
`-powerdemorules` isole territoire coupé / pont. `-powerdemoeffects` isole terre brûlée et conduction. Pour ces deux vidéos,
le montage met en évidence le terrain brûlé où la propagation s'arrête et les distances parcourues à intervalles égaux.
Le facteur ×2,5 est propre à la capture de conduction. Lance le joueur avec `-powerdemoeffects` à la place de
`-powerdemorules` dans l'exemple ci-dessus, puis encode le dossier de capture et son `capture.log` avec `python
tools/encode_power_effect_demos.py $captureDir Assets/Resources/PowerDemos`.

`SeveredTerritory` (refaite le 2026-12-02) montre la règle « au preneur » : le morceau coupé clignote puis prend la
couleur de celui qui l'a coupé. Elle se capture dans l'éditeur, sans construire le joueur, avec le test outil
`PowerDemoTool_SeveredDomain` (variable d'environnement `PIO_DEMO_CAPTURE` = dossier de sortie, voir
`Assets/Tests/PlayMode/PowerDemoToolTests.cs`), puis s'encode avec la commande ffmpeg ci-dessous et `-crf 18`.

Après vérification des événements et des images, les autres PNG peuvent être
encodés en H.264, sans audio et avec les métadonnées BT.709, par exemple :

```powershell
ffmpeg -framerate 15 -i "$captureDir/BridgeBand/%04d.png" -c:v libx264 -pix_fmt yuv420p -profile:v baseline -bf 0 `
  -color_primaries bt709 -color_trc bt709 -colorspace bt709 -an -movflags +faststart BridgeBand.mp4
```
