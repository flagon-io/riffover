"""Square cover from a Frets on Fire pack's label.png.

label.png isn't cover art: it's a 256x128 label with a transparent window where the old
game printed the title. This makes a 512x512 cover with the label centred on a dark field
and the title printed in the window, as the pack intended.

    python tools/catalog/label_cover.py <ffmpeg.exe> <folder with Anton-Regular.ttf> <label.png> <cover.png> "<title>"
"""
import os, subprocess, sys
ff, fontdir, label, out, title = sys.argv[1:6]
open(os.path.join(fontdir, "lt.txt"), "w", encoding="utf-8").write(title.upper())
size = max(26, min(64, int(560 / max(6, len(title)))))
vf = ("color=c=0x140806:s=512x512[bg];"
      "color=c=white:s=332x92[win];"
      "[bg][win]overlay=x=90:y=238[b2];"
      "[1]scale=512:256[lab];"
      "[b2][lab]overlay=x=0:y=128,"
      f"drawtext=fontfile=Anton-Regular.ttf:textfile=lt.txt:fontsize={size}:fontcolor=0x15100c:x=(w-text_w)/2+0:y=284-text_h/2")
subprocess.run([ff, "-hide_banner", "-loglevel", "error", "-y", "-i", os.path.abspath(label), "-i", os.path.abspath(label),
                "-filter_complex", vf, "-frames:v", "1", os.path.abspath(out)], check=True, cwd=fontdir)
