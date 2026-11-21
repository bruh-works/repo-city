"""Cut a font down to the characters a game needs, under a new name.

    python subset_font.py <source font> <characters file> <output font> "<family name>"

Keeps every character in the characters file (UTF-8 text) plus printable ASCII and a few marks the game writes
(middle dot, degree sign), with their layout features, and renames the font: under the SIL Open Font License a
modified version should carry its own name. Needs fontTools (pip install fonttools). Used by cjkfont.mjs.
"""
import sys
from fontTools import subset
from fontTools.ttLib import TTFont


def main():
    source, chars_file, output, family = sys.argv[1:5]
    with open(chars_file, encoding="utf-8") as f:
        text = f.read()
    text += "".join(chr(c) for c in range(0x20, 0x7F)) + "·°"

    options = subset.Options()
    options.layout_features = ["*"]
    options.name_IDs = ["*"]
    options.name_languages = ["*"]
    options.notdef_outline = True
    options.drop_tables += ["DSIG", "VORG", "vhea", "vmtx"]  # no vertical writing in the game

    font = TTFont(source)
    subsetter = subset.Subsetter(options)
    subsetter.populate(text=text)
    subsetter.subset(font)

    postscript = family.replace(" ", "") + "-Regular"
    for record in font["name"].names:
        if record.nameID in (1, 16):
            record.string = family
        elif record.nameID == 4:
            record.string = family + " Regular"
        elif record.nameID == 6:
            record.string = postscript
        elif record.nameID == 3:
            record.string = postscript + ";subset"
    if "CFF " in font:
        cff = font["CFF "].cff
        cff.fontNames = [postscript]
        top = cff.topDictIndex[0]
        top.FamilyName = family
        top.FullName = family + " Regular"
    font.save(output)
    print(f"{output}: {len(font.getGlyphOrder())} glyphs")


if __name__ == "__main__":
    main()
