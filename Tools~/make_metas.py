"""Create the .meta files Unity needs for every asset in this package. Existing ones are kept."""
import os
import uuid

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

for folder, dirs, files in os.walk(ROOT):
    dirs[:] = [d for d in dirs if not d.startswith(".") and not d.endswith("~")]
    for name in dirs + files:
        if name.startswith(".") or name.endswith(".meta"):
            continue
        meta = os.path.join(folder, name + ".meta")
        if os.path.exists(meta):
            continue
        text = "fileFormatVersion: 2\nguid: " + uuid.uuid4().hex + "\n"
        if name in dirs:
            text += "folderAsset: yes\n"
        with open(meta, "w") as f:
            f.write(text)
        print("created", os.path.relpath(meta, ROOT))
