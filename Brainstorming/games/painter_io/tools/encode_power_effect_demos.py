"""Encode the two gameplay captures with visual cues for their key moments."""

import argparse
import csv
import math
import random
import re
import subprocess
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont


FPS = 15
SIM_HZ = 60
SIZE = (640, 360)
INK = "#172236"
WHITE = "#f1f5ff"
AMBER = "#ffd290"
BLUE = "#afc7e5"
FONT = Path("C:/Windows/Fonts/arialbd.ttf")


def point(draw, x, y, radius, color):
    draw.ellipse((x-radius, y-radius, x+radius, y+radius), fill=color)


def pill(draw, x, y, text, font, outline, active=True):
    half_width = int(draw.textlength(text, font=font) / 2) + 18
    colors = (outline, INK) if active else (INK, outline)
    draw.rounded_rectangle((x-half_width, y-20, x+half_width, y+20), 11,
                           fill=colors[0], outline=outline, width=2)
    draw.text((x, y), text, font=font, fill=colors[1], anchor="mm")


def scorch_frames(capture):
    log = (capture / "capture.log").read_text(encoding="utf-8", errors="replace")
    eliminated = int(re.search(r"scorch Eliminated tick=(\d+)", log)[1]) / SIM_HZ
    # SimEventType.TerritoryGrew was renamed DomainGrew: the capture log prints the enum name, so accept both.
    growth = int(re.search(r"scorch (?:DomainGrew|TerritoryGrew) tick=(\d+)", log)[1]) / SIM_HZ
    if "scorch shared edge is still scorched=True" not in log:
        raise ValueError("The capture does not show propagation stopped at the burned edge.")
    font = ImageFont.truetype(str(FONT), 18)
    rng = random.Random(7)
    # Pixel extent of the defeated domain in the fixed Scorched Earth camera.
    left, top, right, bottom = 320, 77, 525, 283
    sparks = [(rng.uniform(left+12, right-12), rng.uniform(top+24, bottom-16), rng.random())
              for _ in range(25)]
    cracks = [((333, 159), (360, 178), (367, 201), (406, 213), (415, 240), (447, 266)),
              ((367, 201), (345, 226), (342, 252)),
              ((510, 113), (479, 134), (470, 158), (446, 170), (406, 213)),
              ((470, 158), (491, 183), (506, 191)),
              ((350, 110), (373, 118), (388, 148), (413, 160), (424, 175))]
    for index, file in enumerate(sorted((capture / "ScorchedEarth").glob("*.png"))):
        image = Image.open(file).convert("RGBA")
        moment = (index+1) / FPS
        age = moment - eliminated
        if age >= .16:
            alpha = min(1.0, (age-.16)/.40)
            layer = Image.new("RGBA", image.size)
            draw = ImageDraw.Draw(layer)
            draw.rectangle((left+1, top+1, right-1, bottom-1), fill=(51, 24, 21, int(75*alpha)))
            for crack in cracks:
                draw.line(crack, fill=(19, 13, 17, int(185*alpha)), width=5, joint="curve")
                draw.line(crack, fill=(250, 121, 57, int((112+30*math.sin(5*age))*alpha)), width=2, joint="curve")
            for x, y, phase in sparks:
                rise = (age*.65+phase) % 1
                light = math.sin(math.pi*rise)
                point(draw, x+2*math.sin(age*3+phase), y-rise*13, 1+1.6*light,
                      (255, 164+int(60*light), 91, int(225*light*alpha)))
            for x, x_dir in ((left, 1), (right, -1)):
                for y, y_dir in ((top, 1), (bottom, -1)):
                    draw.line(((x, y+18*y_dir), (x, y), (x+18*x_dir, y)),
                              fill=(255, 200, 125, int(230*alpha)), width=3)
            image = Image.alpha_composite(image, layer)
        draw = ImageDraw.Draw(image)
        if age >= .42:
            pill(draw, (left+right)//2, 308, "BRÛLÉ / SCORCHED", font, AMBER)
        if moment >= growth:
            # The orange domain grows around the burned patch. Mark where it cannot grow into it.
            for y in (134, 180, 226):
                x = left-37+min(1.0, (moment-growth)/.28)*22
                draw.line(((x-8, y-6), (x, y), (x-8, y+6)), fill=WHITE, width=3)
                draw.line((left-7, y-9, left-7, y+9), fill=AMBER, width=3)
        yield image.convert("RGB")


def conduction_frames(capture):
    with (capture / "Conduction.csv").open(newline="", encoding="utf-8") as source:
        samples = list(csv.DictReader(source))
    first_outside = next(index for index, sample in enumerate(samples) if sample["home"] == "0")
    positions = [float(sample["x"]) for sample in samples]
    # The border is between the last home sample and the first neutral one.
    boundary = round((positions[first_outside-1]+positions[first_outside])/2)
    badge_font = ImageFont.truetype(str(FONT), 25)
    for index, sample in enumerate(samples):
        image = Image.open(capture / "Conduction" / f"{index:04d}.png").convert("RGB")
        draw = ImageDraw.Draw(image)
        home = sample["home"] == "1"
        for y in range(94, 281, 13):
            draw.line((boundary, y, boundary, y+6), fill=WHITE, width=2)
        pill(draw, (positions[0]+boundary)/2, 63, "×2.5", badge_font, AMBER, home)
        pill(draw, (positions[-1]+boundary)/2, 63, "×1", badge_font, BLUE, not home)

        # Record the distance the same pawn covers every 4 frames, on both sides of the border.
        track_y = 229
        draw.line((positions[0], track_y, positions[-1], track_y), fill="#526683", width=2)
        for sample_index in range(0, index+1, 4):
            x = positions[sample_index]
            color = AMBER if samples[sample_index]["home"] == "1" else BLUE
            draw.line((x, track_y-8, x, track_y+8), fill=color, width=3)
            point(draw, x, track_y, 3, WHITE)
        x = positions[index]
        draw.polygon(((x-5, track_y-17), (x+5, track_y-17), (x, track_y-10)), fill=WHITE)
        hold = 6 if index == 0 else 8 if index == len(samples)-1 else 1
        for _ in range(hold):
            yield image


def encode(frames, output):
    staged = output.with_suffix(".tmp.mp4")
    args = ["ffmpeg", "-v", "error", "-y", "-f", "rawvideo", "-pix_fmt", "rgb24",
            "-s", f"{SIZE[0]}x{SIZE[1]}", "-r", str(FPS), "-i", "-", "-an",
            "-c:v", "libx264", "-profile:v", "baseline", "-pix_fmt", "yuv420p", "-crf", "18",
            "-color_primaries", "bt709", "-color_trc", "bt709", "-colorspace", "bt709",
            "-movflags", "+faststart", str(staged)]
    with subprocess.Popen(args, stdin=subprocess.PIPE) as process:
        with process.stdin as stream:
            for frame in frames:
                if frame.size != SIZE:
                    raise ValueError(f"Expected a {SIZE} capture, got {frame.size}")
                stream.write(frame.tobytes())
        if process.wait() != 0:
            raise RuntimeError(f"ffmpeg could not encode {output.name}")
    staged.replace(output)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture", type=Path, help="directory produced with -powerdemoeffects")
    parser.add_argument("output", type=Path, help="destination folder for the two MP4s")
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    encode(scorch_frames(args.capture), args.output / "ScorchedEarth.mp4")
    encode(conduction_frames(args.capture), args.output / "Conduction.mp4")
