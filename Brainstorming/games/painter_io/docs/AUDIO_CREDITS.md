# Audio credits and licences

This file is the record of the right to use every recorded audio asset shipped in Painter.io (Android and Windows,
with ads, so every asset must allow commercial use and redistribution inside the app). All sound effects are still
synthesized by code at startup (Assets/Scripts/Runtime/Audio, contract 16); the only recorded assets are the three music
tracks below (the bonus level track was added on 2026-12-03, see its own entry and "Bonus level track" further down).

Retrieved on 2026-12-02 by the audio agent (phase 1 of the audio rework). The licence of each track was read on the
OpenGameArt page the file was downloaded from (the "License(s)" field of the page, which links to the CC0 1.0 deed).
No account, login or payment was used.

## Shipped tracks

### Menu music: Assets/Resources/Music/menu.ogg

| Field | Value |
| --- | --- |
| Title | Flowerbed Fields [Loop] |
| Author | Zane Little Music (OpenGameArt user "Zane Little Music") |
| Source page | https://opengameart.org/content/flowerbed-fields-loop |
| Direct file used | https://opengameart.org/sites/default/files/flowerbed_fields.wav (37,373,118 bytes) |
| Other file on the page | https://opengameart.org/sites/default/files/flowerbed_fields.ogg (1,724,097 bytes, measured only) |
| Page posted | Sunday, May 14, 2023 |
| Licence | CC0 1.0 Universal (public domain dedication) |
| Licence URL | http://creativecommons.org/publicdomain/zero/1.0/ (the link of the page's licence field) |
| Date retrieved | 2026-12-02 |
| Attribution required | No (CC0). Optional courtesy credit: "Flowerbed Fields by Zane Little Music (CC0)". |
| Author's description | "A cute chiptune loop to get an adventure started! For more music, support me on Ko-Fi!" |

Source measurements (ffprobe, ffmpeg ebur128 and loudnorm): PCM float 32 bit, 44.1 kHz, stereo, 105.931 s (4,671,559
frames), integrated loudness -18.81 LUFS, true peak -5.08 dBTP, LRA 2.2 LU, no silence at either end. The author made
this file as a seamless loop: the jump from the last frame to the first one (0.0154) is smaller than the median
frame-to-frame step inside the music (0.0224), so it was kept whole, without any cut or cross-fade. The WAV master was
encoded rather than the page's own .ogg, to avoid encoding a lossy file twice.

Command used (ffmpeg 6.1.1, gyan.dev essentials build; a pure linear gain of +2.81 dB to reach -16 LUFS, so the loop
seam is untouched):

```
ffmpeg -i flowerbed_fields.wav -af "volume=2.81dB" -ar 44100 -ac 2 -c:a libvorbis -q:a 4 -map_metadata -1 menu.ogg
```

Result: Ogg Vorbis, 44.1 kHz stereo, 105.931 s (4,671,559 frames, the loop length is preserved), about 123 kb/s,
1,627,367 bytes, integrated loudness -16.1 LUFS (-16.08), true peak -2.42 dBTP. Seam jump after encoding 0.0571
against a median inner step of 0.0300 and a 99th percentile of 0.2153: the Vorbis encoder slightly reshapes the very
first samples, but the jump stays in the range of ordinary steps of the music (no click expected; to confirm by ear).

### In-game music: Assets/Resources/Music/game.ogg

| Field | Value |
| --- | --- |
| Title | Sideways City (loop version) |
| Author | Zane Little Music (OpenGameArt user "Zane Little Music") |
| Source page | https://opengameart.org/content/sideways-city |
| Direct file used | https://opengameart.org/sites/default/files/sideways_city_loop.wav (40,642,838 bytes) |
| Other file on the page | https://opengameart.org/sites/default/files/sideways_city.wav (full version with intro and ending, not used) |
| Page posted | Sunday, December 11, 2022 |
| Licence | CC0 1.0 Universal (public domain dedication) |
| Licence URL | http://creativecommons.org/publicdomain/zero/1.0/ (the link of the page's licence field) |
| Date retrieved | 2026-12-02 |
| Attribution required | No (CC0). Optional courtesy credit: "Sideways City by Zane Little Music (CC0)". |
| Author's description | "A cheerful and bustling city where nothing really makes much sense.." (tags: chiptune, digifu, digital fusion, 16 bit, snes, VGM, loop, cheerful, happy, city theme) |

Source measurements (ffprobe, ffmpeg ebur128 and loudnorm): PCM float 32 bit, 44.1 kHz, stereo, 115.200 s exactly
(5,080,320 frames), integrated loudness -12.29 LUFS, true peak -0.79 dBTP, LRA 3.0 LU, no silence at either end. The
author made this file as a seamless loop: the jump from the last frame to the first one (0.0066) is smaller than the
median frame-to-frame step inside the music (0.0175), so it was kept whole, without any cut or cross-fade.

Command used (ffmpeg 6.1.1, gyan.dev essentials build; a pure linear gain of -4.71 dB to reach -17 LUFS, so the loop
seam is untouched):

```
ffmpeg -i sideways_city_loop.wav -af "volume=-4.71dB" -ar 44100 -ac 2 -c:a libvorbis -q:a 4 -map_metadata -1 game.ogg
```

Result: Ogg Vorbis, 44.1 kHz stereo, 115.200 s (5,080,320 frames, the loop length is preserved), about 120 kb/s,
1,726,358 bytes, integrated loudness -17.0 LUFS, sample peak -5.1 dBFS, seam jump 0.0084 against a median inner step of
0.0102.

### Bonus level music: Assets/Resources/Music/bonus.ogg

| Field | Value |
| --- | --- |
| Title | Invincibility [Loop] |
| Author | Zane Little Music (OpenGameArt user "Zane Little Music") |
| Source page | https://opengameart.org/content/invincibility-loop |
| Direct file used | https://opengameart.org/sites/default/files/invincible.wav (9,032,296 bytes) |
| Other file on the page | https://opengameart.org/sites/default/files/invincible.ogg (423,875 bytes, downloaded, not used) |
| Page posted | Sunday, June 18, 2023 |
| Licence | CC0 1.0 Universal (public domain dedication) |
| Licence URL | http://creativecommons.org/publicdomain/zero/1.0/ (the link of the page's licence field) |
| Date retrieved | 2026-12-03 |
| Attribution required | No (CC0). Optional courtesy credit: "Invincibility by Zane Little Music (CC0)". |
| Author's description | "You've snagged some power juice and for about 30 seconds, you can't be defeated!!!! Until the sugar crash, that is." (tags: NES, invincibility, super star, power star, invincible, loop, chip, chiptune, 8bit, Platformer, hyper, energetic, happy, power, powerup) |

Source measurements (ffprobe, ffmpeg ebur128 and loudnorm): PCM float 32 bit, 44.1 kHz, stereo, 25.600 s exactly
(1,128,960 frames), integrated loudness -14.96 LUFS (loudnorm; ebur128 shows -14.8), true peak -0.69 dBTP, LRA 1.7 LU,
no silence at either end. Tempo 150 BPM (onset autocorrelation peak at 150.0 to 150.5 BPM; 25.6 s is exactly 16 bars of
4/4 at 150 BPM). Full energy from the first frame: the RMS per second sits between -19.4 and -17.2 dBFS over the whole
file, the first second included (no intro to trim). The author made this file as a seamless loop: the jump from the last
frame to the first one (0.0189) is in the range of ordinary steps inside the music (median 0.0125, 99th percentile
0.1854), and the last 100 ms and the first 100 ms have the same level (RMS 0.095 and 0.108, no gap), so it was kept
whole, without any cut or cross-fade, starting on its first frame.

Command used (ffmpeg 6.1.1, gyan.dev essentials build; a pure linear gain of -2.04 dB to reach -17 LUFS like the in-game
track, so the loop seam is untouched):

```
ffmpeg -i invincible.wav -af "volume=-2.04dB" -ar 44100 -ac 2 -c:a libvorbis -q:a 4 -map_metadata -1 bonus.ogg
```

Result: Ogg Vorbis, 44.1 kHz stereo, 25.600 s (1,128,960 frames, the loop length is preserved), about 132 kb/s,
423,728 bytes, integrated loudness -17.0 LUFS (loudnorm -17.04, ebur128 -16.9), true peak -3.14 dBTP, sample peak
-3.2 dBFS, LRA 1.7 LU. Seam jump after encoding 0.0198 against a median inner step of 0.0109 and a 99th percentile of
0.1438: in the range of ordinary steps of the music (no click expected; to confirm by ear).

## Why these two

Both tracks are by the same composer in the same "digital fusion" chiptune style (bright 16-bit synths, bouncy bass,
light drums), so the menu and the round sound like one game. Flowerbed Fields is described as "cute" and sits low and
steady (LRA 2.2 LU), a relaxed loop for the menu, the country map and the skill tree. Sideways City is described as
"cheerful and bustling" and is louder and denser in the source, more drive for a 5 to 15 minute round, while staying
happy rather than aggressive (LRA 3.0 LU: no big breaks or drops that would pull attention from the game). Both are
ready-made loops of about 2 minutes, so no edit of the music itself was needed. Nobody listened to them during the
selection (the agent cannot hear): the choice rests on the authors' descriptions and tags and on the measurements
above. A listening check by a human is still needed.

## Rejected candidates

All candidates were CC0 on their OpenGameArt pages; the files are in ArtHandoff/Music/candidates (not shipped).

- Napping on a Cloud by congusbongus (https://opengameart.org/content/napping-on-a-cloud): 248 s with a fade out at the
  end (needs a loop rebuild), a 51 kb/s Vorbis source of lower quality, peaks at +2.0 dBFS (clipped source).
- Happy Clappy Loop by OwlishMedia (https://opengameart.org/content/happy-clappy-loop): seamless but only 17.4 s long,
  far too repetitive for a menu where players stay minutes; a piano piece, not the same family as the in-game track.
- Rhythm Garden by congusbongus (https://opengameart.org/content/rhythm-garden): a good funky electronic fit, but 207 s
  ending on a fade out (would need a cross-faded loop) and peaks at +0.1 dBFS; a ready-made loop of the menu track's
  composer was preferred.
- Rhythm Factory by Zane Little Music (https://opengameart.org/content/rhythm-factory): 224 s ending with a fade out and
  1.9 s of silence, LRA 8.9 LU (the author describes "all sorts of twists and turns and weird sounds"), too uneven under
  the gameplay.

Seen on the pages but not downloaded:

- Hella Bumps by cynicmusic: marked CC0 but the text asks "Please credit", an ambiguity better avoided.
- Pushing Ahead by Centurion_of_war and The Rainbow Train by Spring Spring: offered under several licences at once;
  simpler to use a single CC0 track.
- Fever Stadium by MintoDog: CC0 eurobeat at 165 to 180 BPM, likely tiring over a long round.
- Nintendo Style Upbeat Music Loop 05 (CC-BY 4.0) and Cheerful Upbeat Tune (CC-BY-SA 3.0): attribution or share-alike
  required while CC0 tracks of the same quality exist.

## Bonus level track (2026-12-03)

The request: a music only for the bonus level, "really fast and really festive, maybe a bit techno". The level is a 30 s
coin rush followed by a short shop screen, so the track is heard 30 to 45 s each time and must hit within the first
second, at roughly 140 to 175 BPM, and sit next to the two tracks above. Retrieved on 2026-12-03 by the audio agent;
every licence was read on the OpenGameArt page the file came from; no account, login or payment. The search started with
the other works of the composer of the two shipped tracks (Zane Little Music, 85 submissions on OpenGameArt; the 26 whose
titles or tags suggested a fast or festive piece were read, every one CC0), then widened to CC0 music searched by "eurobeat", "eurodance", "happy hardcore",
"party", "carnival", "festive" and "techno". Files are in ArtHandoff/Music/candidates/bonus (not shipped). Tempo is an
onset autocorrelation estimate on the decoded audio; loudness is ffmpeg ebur128.

### Why Invincibility [Loop]

Same composer as the menu and in-game tracks, so the three sound like one game (bright synth chiptune; this one is the
8-bit NES side of the same style). The author wrote it for exactly this moment: a power-up that lasts "about 30
seconds", tagged hyper, energetic, happy, super star, powerup. It is fast (150 BPM, a beat a little quicker than the
in-game track's bustle), at full energy from its first frame (no intro, flat level, LRA 1.7 LU: no build-up or breakdown
inside a 30 s level), and a ready-made seamless loop, so no edit of the music was needed and it can restart from its
beginning at every level. Its 25.6 s loop plays about once and a half over a level and its shop screen. Nobody listened
to it during the selection (the agent cannot hear): the choice rests on the author's description and tags and on the
measurements. A listening check by a human is still needed, in particular whether it reads as "festive" enough; if the
designer wants a more techno feel, the first runner-up below is ready to swap in.

### Runners-up and rejected candidates

All CC0 on their pages unless stated.

- Fever Stadium by MintoDog (https://opengameart.org/content/fever-stadium, posted April 14, 2024, CC0; file
  fever_stadium_bpm165_0.ogg): the best "techno party" fit: eurobeat "for racing game, let's lift your spirits", 165 BPM,
  85.8 s, full energy from the first frame (LRA 1.3 LU), described as loopable. First runner-up. Not chosen because it is
  another composer and another sound family (eurobeat synths next to two chiptune tracks), the only source is a 256 kb/s
  Vorbis file (a lossy file encoded twice), very loud (-10.8 LUFS, true peak -0.8 dBTP), and the file dips in its last
  100 ms (from -12 to -24 dBFS per 10 ms window), a short level hole at each loop. A version levelled the same way
  (-6.09 dB, -17.0 LUFS) is ready for listening: ArtHandoff/Music/candidates/bonus/alt_fever_stadium_bpm165_0_-17LUFS.ogg.
  The page's "Climax" variant (fever_stadium_climax_bpm180_0.ogg) is 180 BPM, 78.7 s, with a 3 s quieter break near
  49 s: faster than the asked range.
- Pixel Sprinter (loop version) by Zane Little Music (https://opengameart.org/content/pixel-sprinter, posted August 3,
  2023, CC0; file pixel_sprinter_loop_0.wav, the full version pixel_sprinter_1.wav also downloaded): same composer,
  "energetic, exciting, racing", a seamless 34.29 s loop (20 bars at 140 BPM, seam jump 0.0355 equal to the median step),
  full energy from the start, -15.4 LUFS. Second runner-up: at the bottom of the tempo range and closer to a racing
  theme than to a party one. Levelled copy for listening: alt_pixel_sprinter_loop_0_-17LUFS.ogg.
- Technomania101 by Fupi (https://opengameart.org/content/technomania101-2000s-europop-electronic-dance-music, posted
  July 4, 2024, CC0; file technomania101_notempochange.flac): europop / eurodance / rave, 142 BPM, but a full song of
  142.0 s with a 3 s quiet opening, a long build-up (the author says so), a fade-out ending and LRA 7.0 LU: it would need a
  cut and a cross-faded loop around its climax.
- Synesthesia by Zane Little Music (https://opengameart.org/content/synesthesia, CC0): "super bubbly, fast, bouncy,
  happy", 140 BPM, but 155.5 s with a 6 s quieter opening (about -25 dBFS RMS before the drums at 6 s), no loop version
  on the page (the loopable deluxe edition is on a shop page), and "maybe spooky".
- Dizzy Racing by Zane Little Music (https://opengameart.org/content/dizzy-racing, CC0): "wicked fast", likely 175 BPM
  (estimate ambiguous between 87.5 and 175), but 136.5 s with a 5 s build-up, no loop version and a true peak of
  +0.9 dBFS in its opening (clipped source).
- Electronic Outlaw by Zane Little Music (https://opengameart.org/content/electronic-outlaw, CC0): "hyper, energetic",
  but 173.6 s with a 14 s quiet opening (about -31 dBFS RMS), LRA 12.8 LU over the opening, no loop version.
- Space Cadet Training Montage (about 130 BPM, 73.0 s, 6 s quiet opening), Mom's Workout CD (102.0 s, upbeat but no loop
  version) and Clownasaurus Rex (circus, about 110 BPM, 33.4 s, 5 s quiet opening, true peak +1.3 dBFS), all by Zane
  Little Music and CC0: too slow, not looped or starting quietly.

For the five long Zane Little Music WAV files only the first 6 MB were downloaded (about 15 to 17 s, files named
*_first6MB.wav; the full durations come from the size given by the server): the site served about 40 kB/s and none of
them had a ready loop.

Seen on the pages but not downloaded:

- Short Eurodance by Spring Spring (CC-BY 3.0 / 4.0, CC-BY-SA 3.0 / 4.0), Happy Trancin' (Looping) by Eric Matyas
  (CC-BY 3.0), 8-bit Carnival Arcade Loop by jocolloman (CC-BY 4.0, 172 BPM) and I Don't Understand by Snabisch
  (CC-BY 3.0, happy hardcore): not CC0.
- Super Santa Claus by MintoDog (CC0 eurobeat, 170 BPM): Christmas themed, wrong mood for a funfair all year round.
- Party Sector by Joth (CC0): a "dancy space tune" offered only as an MP3 (lossy source), a space theme rather than a
  funfair one.

## Sound effects (audio rework, phase 2, 2026-12-02)

No recorded sound effect ships. Every sound effect, including the extra versions and the ambience accents added by the
rework, is synthesized at startup by the game's own code (Assets/Scripts/Runtime/Audio: SfxSynth.cs, FireSfx.cs,
ElectricSfx.cs, SfxDsp.cs), written for this project, so no third-party licence applies to them. The rework kept
synthesis everywhere because the measured and rendered results were acceptable for every event and the biome-flavoured
synthesized sound is part of the game's identity; renders for listening are in ArtHandoff/Audio/preview (not shipped).

Sfx can take a recorded sample at Assets/Resources/Audio/<SfxId>.ogg or .wav (it then replaces the synthesized shared clip of
that id). Any such file must be added to this document with the same fields as the music above (title, author, source
page, direct file URL, licence name and URL read on the source page, date retrieved, attribution text if any, and the exact
processing commands: mono, trimmed, normalized), under the same rules: CC0 preferred, commercial use in an app with ads
allowed, no login, no payment.

## Import settings

Assets/Scripts/Editor/MusicImportSettings.cs sets every clip under Assets/Resources/Music to load type Streaming,
Vorbis quality 0.5, load in background, no preload, by default and for the Android and Standalone overrides, so the
music is never decompressed in memory on a phone (bonus.ogg included: the script works by folder).
Assets/Scripts/Runtime/Audio/MusicPlayer.cs plays them. The same file
imports any clip under Assets/Resources/Audio (optional sound samples) mono, decompressed on load, Vorbis quality 0.7,
preloaded.
