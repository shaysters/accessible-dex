"""Puts official pictures on numbered sheets of six, to write and check descriptions from. Usage: sheets.py out-folder first last"""
import json, pathlib, sys
from PIL import Image, ImageDraw, ImageFont
root = pathlib.Path(__file__).resolve().parent.parent
art = root / ".media/sprites/sprites/pokemon/other/official-artwork"
out = pathlib.Path(sys.argv[1]); out.mkdir(parents=True, exist_ok=True)
first, last = int(sys.argv[2]), int(sys.argv[3])
names = {e["Id"]: e["Name"] for e in json.loads((root / "Core/dex.json").read_text("utf8"))["Entries"]}
font = ImageFont.truetype("segoeui.ttf", 26)
ids = [i for i in range(first, last + 1) if (art / f"{i}.png").exists()]
for at in range(0, len(ids), 6):
    sheet = Image.new("RGB", (1500, 1080), "white"); pen = ImageDraw.Draw(sheet)
    for n, i in enumerate(ids[at:at + 6]):
        x, y = n % 3 * 500, n // 3 * 540
        picture = Image.open(art / f"{i}.png").convert("RGBA").resize((490, 490), Image.LANCZOS)
        sheet.paste(picture, (x + 5, y + 45), picture)
        pen.text((x + 10, y + 5), f"{i} {names[i]}", "black", font)
        pen.rectangle((x, y, x + 499, y + 539), outline="gray")
    sheet.save(out / f"{ids[at]:04}.png")
