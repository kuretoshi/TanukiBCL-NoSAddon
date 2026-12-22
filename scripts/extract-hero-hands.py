"""Read the real ladder-hand sprite from the installed game without copying it.

Python 3.12 + existing UnityPy/Pillow. Only the two-hand PNG and provenance are
saved; the game's assets are never written or duplicated.
"""
from pathlib import Path
import argparse
import hashlib
import json
import UnityPy

ROOT=Path(__file__).resolve().parent.parent
parser=argparse.ArgumentParser()
parser.add_argument('--game-dir',default='C:/Program Files (x86)/Steam/steamapps/common/Among Us NoS')
args=parser.parse_args()
asset=Path(args.game_dir)/'Among Us_Data/sharedassets2.assets'
env=UnityPy.load(str(asset))
source=next(o for o in env.objects if o.type.name=='Sprite' and o.peek_name()=='ClimbDownHands')
sprite=source.read()
image=sprite.image.convert('RGBA')
output=ROOT/'docs/artwork/hero-hands-game.png'
image.save(output)
record={'source':str(asset),'sprite':sprite.m_Name,'pathId':source.path_id,'size':list(image.size),'operation':'Unmodified native ladder-hand sprite (two palms); use native silhouette/alpha, recolor material masks only','pngSha256':hashlib.sha256(output.read_bytes()).hexdigest()}
(ROOT/'docs/artwork/hero-hands-game.json').write_text(json.dumps(record,ensure_ascii=False,indent=2)+'\n',encoding='utf8')
print('Extracted real game ladder hands:',source.path_id,image.size)
