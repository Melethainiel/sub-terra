#!/usr/bin/env python3
"""Draws the game's icons: one SVG each in resources/ui/icons, all with the same pen.

    python3 tools/ui/icons.py

64 units across, a 4-unit ink line, flat paint and one lighter touch: the miniatures'
look, on paper. Import settings (mipmaps on) are written alongside when missing.
"""

import math
import pathlib

OUT = pathlib.Path(__file__).resolve().parents[2] / "resources/ui/icons"
INK = "#2a1a14"
GOLD, GOLD2 = "#e8a92f", "#ffd873"
RED, RED2 = "#cf3f34", "#f0776a"
WOOD, STEEL, STEEL2 = "#8f5a33", "#a9b4c2", "#e3e9ef"
SKIN, FIRE, FIRE2 = "#eab58c", "#f0702a", "#ffcf5c"
GREEN, GREEN2 = "#4f9d63", "#8fd19b"
VIOLET, VIOLET2 = "#6d53a6", "#a78bdc"
STONE, STONE2 = "#8d8297", "#bdb4c6"
PAPER, TEAL = "#f4e6c4", "#4fa39c"


def p(d, fill="none", w=4, stroke=INK, extra=""):
    return f'<path d="{d}" fill="{fill}" stroke="{stroke}" stroke-width="{w}" {extra}/>'


def paint(d, fill, extra=""):
    return f'<path d="{d}" fill="{fill}" {extra}/>'


def line(d, colour, w):
    """A stroke with its own ink on both sides."""
    return p(d, w=w + 7) + p(d, w=w, stroke=colour)


def dot(x, y, r, fill, w=4):
    return f'<circle cx="{x}" cy="{y}" r="{r}" fill="{fill}" stroke="{INK}" stroke-width="{w}"/>'


def pip(x, y, r=4.6, fill=INK):
    return f'<circle cx="{x}" cy="{y}" r="{r}" fill="{fill}"/>'


def at(body, move="0 0", turn=0, scale=1, about="32 32"):
    return f'<g transform="translate({move}) rotate({turn} {about}) translate({about}) scale({scale}) translate(-{about.split()[0]} -{about.split()[1]})">{body}</g>'


HEART = "M32 55 C10 40 7 27 9 19 C12 9 25 8 32 19 C39 8 52 9 55 19 C57 27 54 40 32 55 Z"
BOOT = "M20 8 L39 8 L38 32 C44 37 55 38 57 46 L57 53 L13 53 C13 40 19 30 20 8 Z"
STAR = "M32 6 L39.5 23 L58 25 L44 37.5 L48.5 56 L32 46 L15.5 56 L20 37.5 L6 25 L24.5 23 Z"
FLAME = "M33 5 C36 17 52 23 51 40 C50 52 42 58 32 58 C21 58 13 51 13 40 C13 31 19 27 21 19 C25 22 27 25 27 28 C32 22 34 14 33 5 Z"


def key(gold, light):
    return line("M32 28 L32 57 M32 45 L43 45 M32 54 L41 54", gold, 5) + dot(32, 18, 12.5, gold) + dot(32, 18, 4.5, light, 3.5)


def die(n):
    spots = {1: [(32, 32)], 2: [(22, 42), (42, 22)], 3: [(20, 44), (32, 32), (44, 20)], 4: [(22, 22), (42, 22), (22, 42), (42, 42)],
             5: [(21, 21), (43, 21), (21, 43), (43, 43), (32, 32)], 6: [(22, 19), (22, 32), (22, 45), (42, 19), (42, 32), (42, 45)]}[n]
    return p("M17 9 L47 9 Q55 9 55 17 L55 47 Q55 55 47 55 L17 55 Q9 55 9 47 L9 17 Q9 9 17 9 Z", PAPER) + "".join(pip(x, y, 5.2, RED) for x, y in spots)


SKULL = (p("M16 28 C8 24 4 15 7 6 C11 14 17 17 22 18 Z M48 28 C56 24 60 15 57 6 C53 14 47 17 42 18 Z", PAPER)
         + p("M14 30 C14 14 50 14 50 30 C50 38 46 41 45 45 L44 57 L20 57 L19 45 C18 41 14 38 14 30 Z", VIOLET)
         + paint("M19 28 C20 21 30 19 36 20 C28 22 23 25 21 31 Z", VIOLET2)
         + p("M20 32 L29 36 L21 39 Z M44 32 L35 36 L43 39 Z", FIRE2, 3) + p("M26 57 L26 48 M32 57 L32 48 M38 57 L38 48", w=3.5))
VOLCANO = (p("M4 57 L23 22 L41 22 L60 57 Z", STONE) + paint("M12 54 L25 26 L30 26 L21 54 Z", STONE2)
           + p("M22 22 C24 27 26 25 27 33 C28 37 32 36 32 30 C33 27 35 40 38 40 C41 38 38 29 42 22 Z", FIRE)
           + p("M32 16 C28 12 34 9 31 3 C38 6 40 12 36 17 Z M20 14 L17 9 M45 14 L49 9", FIRE2, 3.5))

ICONS = {
    "move": p(BOOT, WOOD) + paint("M24 12 L29 12 C28 26 25 34 20 42 L17 47 C19 34 23 28 24 12 Z", "#b98050") + p("M13 53 L57 53 M20 16 L39 16", w=5),
    "explore": line("M32 34 L32 60", WOOD, 6) + at(p(FLAME, FIRE) + paint("M33 25 C36 33 43 35 42 44 C41 51 37 54 32 54 C26 54 22 50 22 43 C23 36 32 34 33 25 Z", FIRE2), "0 -10", scale=0.78) + p("M22 37 L42 37 L39 46 L25 46 Z", STONE),
    "reveal": p("M4 33 C14 15 50 15 60 33 C50 51 14 51 4 33 Z", PAPER) + dot(32, 32, 12, TEAL) + pip(32, 32, 5.5) + pip(36, 28, 2.6, "#fff") + p("M12 16 L8 10 M32 11 L32 4 M52 16 L56 10", w=4.5),
    "dig": line("M14 54 L42 22", WOOD, 6) + p("M20 9 C34 5 53 17 58 43 C46 32 34 26 18 22 C14 18 15 11 20 9 Z", STEEL) + paint("M22 12 C34 10 46 18 52 30 C43 21 34 17 21 17 Z", STEEL2),
    "run": at(p(BOOT, RED) + paint("M24 12 L29 12 C28 26 25 34 20 42 L17 47 C19 34 23 28 24 12 Z", RED2) + p("M13 53 L57 53 M20 16 L39 16", w=5), "4 1", -14, 0.8) + p("M3 24 L15 24 M2 36 L12 36 M4 48 L13 48", w=5),
    "attack": p("M56 6 L58 20 L30 47 L19 36 L44 8 Z", STEEL) + paint("M52 11 L28 38 L24 34 L46 12 Z", STEEL2) + line("M12 33 L33 54", GOLD, 5) + line("M19 47 L9 57", WOOD, 6),
    "heal": p(HEART, RED) + paint("M15 23 C16 15 24 14 27 18 C21 19 18 23 18 30 Z", RED2) + p("M27 22 L37 22 L37 29 L44 29 L44 38 L37 38 L37 46 L27 46 L27 38 L20 38 L20 29 L27 29 Z", PAPER, 3.5),
    "pickup": p("M20 58 L18 44 C9 36 8 30 12 29 C15 28 18 32 21 35 L21 17 C21 11 28 11 28 17 L28 13 C28 7 35 7 35 13 L35 17 C35 11 42 12 42 18 L42 23 C42 18 49 18 49 24 L49 40 C49 47 45 50 45 58 Z", SKIN) + p("M28 17 L28 31 M35 17 L35 31 M42 22 L42 32", w=3.5) + p("M17 53 L47 53", w=4),
    "drop": p("M25 4 L39 4 L39 23 L49 23 L32 41 L15 23 L25 23 Z", GOLD) + paint("M28 7 L32 7 L32 32 L23 26 L28 26 Z", GOLD2) + p("M6 42 L15 57 L49 57 L58 42", "none", 5.5) + p("M22 49 L42 49", w=5),
    "overexert": p(FLAME, FIRE) + at(p(HEART, RED, 5) + paint("M15 23 C16 15 24 14 27 18 C21 19 18 23 18 30 Z", RED2), "0 9", scale=0.56),
    "endturn": p("M18 10 L46 10 C46 24 37 27 36 32 C37 37 46 40 46 54 L18 54 C18 40 27 37 28 32 C27 27 18 24 18 10 Z", STEEL2) + paint("M22 20 L42 20 C40 25 35 27 32 31 C29 27 24 25 22 20 Z M21 52 C22 45 29 43 32 39 C35 43 42 45 43 52 Z", GOLD) + p("M18 10 L46 10 C46 24 37 27 36 32 C37 37 46 40 46 54 L18 54 C18 40 27 37 28 32 C27 27 18 24 18 10 Z") + line("M13 8 L51 8 M13 56 L51 56", WOOD, 5),
    "ability": p(STAR, GOLD) + paint("M32 13 L36.5 25 L48 27 L32 30 L20 45 L24 36 L15 28 L27.5 26 Z", GOLD2),
    "passive": dot(32, 32, 22, TEAL) + dot(32, 32, 10, PAPER) + paint("M16 26 C19 18 26 15 32 14 C24 18 20 23 19 30 Z", "#92d3cc"),
    "heart": p(HEART, RED, 5) + paint("M15 24 C15 15 24 14 27 18 C21 19 18 24 18 31 Z", RED2),
    "heart_empty": p(HEART, "#cdb890", 5),
    "key": key(GOLD, GOLD2),
    "key_empty": key("#cdb890", "#e3d3ae"),
    "artefact": p("M32 4 L52 22 L45 50 L32 60 L19 50 L12 22 Z", FIRE) + paint("M32 9 L32 26 L17 23 Z", FIRE2) + p("M12 22 L32 28 L52 22 M32 28 L32 60", w=3.5),
    "leader": p("M7 18 L20 31 L32 10 L44 31 L57 18 L52 51 L12 51 Z", GOLD) + paint("M13 28 L20 36 L30 18 L26 46 L16 46 Z", GOLD2) + p("M12 51 L52 51", w=5) + dot(32, 40, 4.5, RED, 3.5),
    "bag": p("M22 20 C8 30 6 56 17 58 L47 58 C58 56 56 30 42 20 Z", WOOD) + paint("M22 26 C14 34 12 46 16 53 C18 40 22 34 28 26 Z", "#b98050") + p("M20 8 L26 20 L38 20 L44 8 C38 12 36 6 32 9 C28 6 26 12 20 8 Z", "#b98050") + line("M21 21 L43 21", GOLD, 4),
    "round": dot(32, 32, 25, PAPER, 5) + p("M32 15 L32 33 L44 40", w=5.5) + p("M32 7 L32 11 M57 32 L53 32 M32 57 L32 53 M7 32 L11 32", w=4),
    "volcano": VOLCANO,
    "guardian": SKULL,
    "action": p("M36 4 L14 36 L29 36 L24 60 L51 25 L35 25 Z", GOLD) + paint("M32 14 L20 32 L30 32 L34 22 Z", GOLD2),
    "menu": "".join(line(f"M12 {y} L52 {y}", PAPER, 5) for y in (16, 32, 48)),
    "help": dot(32, 32, 26, TEAL) + p("M23 25 C23 12 43 13 42 25 C41 33 32 32 32 41", w=6.5, stroke=PAPER) + pip(32, 50, 4, PAPER),
    "grabber": dot(32, 32, 26, GOLD, 7) + paint("M16 28 C18 18 28 13 36 15 C26 19 21 24 20 32 Z", GOLD2),
    "check": p("M10 34 L25 50 L55 14", w=10),
    "arrow": p("M20 8 L46 32 L20 56 Z", GOLD),
    "peril_stumble": p("M36 4 L14 36 L29 36 L24 60 L51 25 L35 25 Z", GOLD) + paint("M32 14 L20 32 L30 32 L34 22 Z", GOLD2),
    "peril_lava": VOLCANO,
    "peril_collapse": p("M20 6 L40 4 L46 18 L34 27 L18 20 Z", STONE2) + p("M44 28 L58 32 L55 46 L42 45 Z", STONE) + p("M10 30 L26 30 L30 46 L16 53 L5 42 Z", STONE) + p("M32 50 L44 50 L45 60 L31 60 Z", STONE2) + p("M52 8 L52 18 M10 10 L10 20", w=4),
    "peril_trap": p("M6 16 L58 16 L58 7 L6 7 Z", WOOD) + "".join(p(f"M{x} 16 L{x + 12} 16 L{x + 6} {y} Z", STEEL) + paint(f"M{x + 3} 18 L{x + 6} 18 L{x + 6} {y - 10} Z", STEEL2) for x, y in ((9, 46), (26, 58), (43, 46))),
    "peril_wake": SKULL,
    "peril_activate": at(SKULL, "-13 5", scale=0.62) + at(SKULL, "13 5", scale=0.62) + p("M25 10 L32 4 L39 10 M32 4 L32 18", w=4.5),
    **{f"die_{n}": die(n) for n in range(1, 7)},
}

# Drawn at the size they are used at, where Godot does not scale them itself.
SIZES = {"grabber": 24}

IMPORT = """[remap]

importer="texture"
type="CompressedTexture2D"

[params]

mipmaps/generate=true
"""


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for name, body in ICONS.items():
        (OUT / f"{name}.svg").write_text(
            f'<svg xmlns="http://www.w3.org/2000/svg" width="{SIZES.get(name, 128)}" height="{SIZES.get(name, 128)}" viewBox="0 0 64 64" stroke-linecap="round" stroke-linejoin="round">{body}</svg>\n')
        settings = OUT / f"{name}.svg.import"
        if not settings.exists():
            settings.write_text(IMPORT)
    print(f"{len(ICONS)} icons")


if __name__ == "__main__":
    main()
