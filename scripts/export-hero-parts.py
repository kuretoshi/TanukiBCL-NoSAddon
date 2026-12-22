"""Split the existing bundled hero sprites; no new artwork or external service.

Material masks keep the original pixels, pivots and animation frames. Cropped
pieces share one packed atlas per hero, rather than three full-size strip copies.
"""
from pathlib import Path
import hashlib
import json
import sys
import io
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from zipline_layout import components

# Pillow 9 (the existing NumPy-enabled interpreter) and Pillow 12 use different
# names for the same flattened pixel view.
if not hasattr(Image.Image, 'get_flattened_data'):
    Image.Image.get_flattened_data = Image.Image.getdata

ROOT = Path(__file__).resolve().parent.parent
OUTPUT = ROOT / 'addon/Resources/Heroes/Parts'
SLOTS = ('Skin', 'Hat', 'Visor')


def grow(mask, size):
    return np.asarray(Image.fromarray(mask.astype('uint8') * 255).filter(ImageFilter.MaxFilter(size))) > 0


def largest(mask):
    im = Image.new('RGBA', (mask.shape[1],mask.shape[0]))
    im.putalpha(Image.fromarray(mask.astype('uint8')*255))
    found = components(im, include_pixels=True)
    result = np.zeros_like(mask)
    if found:
        for i in found[0]['pixels']:
            result[i//im.width,i%im.width] = True
    return result


def split(image, kind, pose):
    p = np.asarray(image)
    r, g, b, a = (p[:, :, i].astype('int16') for i in range(4))
    yy, xx = np.indices(a.shape)
    opaque = a > 0
    bounds = components(image)[0]['bounds']
    top = bounds[1]
    suit = ((b > 36) & (b > r * 1.2) & (b > g * 1.25)) if kind == 'Super' else ((np.maximum.reduce([r,g,b])-np.minimum.reduce([r,g,b]) < 15) & (np.maximum.reduce([r,g,b]) > 30))
    crown = suit & (yy < top + 32) & (yy >= top)
    xs = np.where(crown)[1]
    center = (int(xs.min()) + int(xs.max())) / 2
    back = pose in ('Climb', 'ClimbDown')
    face_area = (xx > center - 15) & (xx < center + 100) & (yy >= top + 14) & (yy < top + 115)
    glass = ((g > 65) & (b > 65) & (g > r * 1.04) & (b > r * 1.04)) if kind == 'Super' else ((r > 100) & (b > 130) & (b > g * 1.05) & (g > 70))
    glass = largest(glass & face_area & opaque) if not back else np.zeros_like(opaque)
    if back:
        visor = np.zeros_like(opaque)
    else:
        # Retain the white reflection and the black rim, excluding the helmet.
        gy,gx = np.where(glass)
        reflection = (xx >= gx.min()) & (xx <= gx.max()) & (yy >= gy.min()) & (yy <= gy.max()) & (r > 175) & (g > 175) & (b > 175)
        glass |= reflection
        visor = glass | (grow(glass, 19) & (np.maximum.reduce([r,g,b]) < 65))
        visor &= opaque
    region = (xx > center - 65) & (xx < center + 85) & (yy < top + (122 if back else 100)) & (yy >= top - 5)
    if back:
        # The central backpack is a skin part; only the helmet roof/sides belong
        # to the hat. The detached raised hands remain skin in every pose.
        region &= ~((xx > center - 40) & (xx < center + 43) & (yy > top + 51))
    helmet = largest(suit & region & ~visor)
    helmet |= grow(helmet, 23) & region & (np.maximum.reduce([r,g,b]) < 65)
    helmet &= opaque & ~visor
    skin = opaque & ~helmet & ~visor
    exclusive = (skin, helmet, visor)
    # Duplicate only fully opaque pixels along internal seams. Identical opaque
    # overlap is lossless and prevents bilinear filtering exposing hairline gaps.
    masks = [m | (grow(m, 5) & opaque & (a == 255) & ((np.maximum.reduce([r,g,b]) < 30) if i == 2 else True)) for i,m in enumerate(exclusive)]
    pieces = []
    for mask in masks:
        rgba = p.copy()
        rgba[~mask] = 0
        pieces.append(Image.fromarray(rgba))
    reconstructed = Image.new('RGBA', image.size)
    for piece in pieces:
        reconstructed.alpha_composite(piece)
    # Compare visible RGBA; fully transparent source RGB is not meaningful.
    actual = np.asarray(reconstructed)
    assert np.array_equal(actual[opaque], p[opaque]), (kind, pose, 'reconstruction differs')
    assert np.array_equal(actual[:, :, 3], p[:, :, 3]), (kind, pose, 'alpha differs')
    return pieces


def main():
    check = '--check' in sys.argv
    def write(path, data):
        if check:
            assert path.read_bytes() == data, 'Stale generated asset: ' + str(path)
        else:
            path.write_bytes(data)
    OUTPUT.mkdir(parents=True, exist_ok=True)
    report = {'source': 'Existing bundled MoreCosmic and zipline images', 'heroes': {}}
    contact = Image.new('RGBA', (1200, 750), (60, 70, 75, 255))
    for row, (kind, folder) in enumerate((('Super', 'HOb85tfub'), ('Evil', '0Wg0o9Ic'))):
        base = ROOT / 'addon/MoreCosmic/hats/tWg4uMeMb' / folder
        atlas = Image.new('RGBA', (1024, 4096))
        x = y = shelf = 0
        lines, sources, expected = [], {}, {}
        for pose, path in [(p, base / (p + '.png')) for p in ('Main','Move','Climb','ClimbDown','EnterVent')] + [('Zipline', ROOT / f'addon/Resources/Heroes/{kind}Zipline.png')]:
            raw = path.read_bytes()
            sources[str(path.relative_to(ROOT)).replace('\\','/')] = hashlib.sha256(raw).hexdigest()
            strip = Image.open(path).convert('RGBA')
            for index in range(strip.width // 300):
                frame = strip.crop((index*300, 0, (index+1)*300, 375))
                expected[f'{pose}:{index}'] = frame
                pieces = split(frame, kind, pose)
                for slot, part in zip(SLOTS, pieces):
                    box = part.getbbox()
                    if box is None:
                        lines.append(f'{pose}:{index}|{slot}|0|0|0|0|0|0')
                        continue
                    crop = part.crop(box); width, height = crop.size
                    if x + width + 2 > atlas.width:
                        x = 0; y += shelf + 4; shelf = 0
                    assert y + height + 2 < atlas.height
                    atlas.paste(crop, (x+2,y+2))
                    lines.append(f'{pose}:{index}|{slot}|{x+2}|{y+2}|{width}|{height}|{box[0]}|{box[1]}')
                    x += width + 4; shelf = max(shelf, height)
                if pose == 'Main':
                    for col, part in enumerate([frame] + pieces):
                        contact.alpha_composite(part,(col*300,row*375))
        height = y+shelf+4
        atlas = atlas.crop((0,0,1024,height))
        # Exercise the on-disk rectangles and original-canvas offsets used by
        # the game loader, not just the in-memory masks before atlas packing.
        for pose, source in expected.items():
            actual = Image.new('RGBA',(300,375))
            for line in lines:
                f = line.split('|')
                if f[0] != pose: continue
                ax,ay,aw,ah,left,top = map(int,f[2:])
                if aw and ah: actual.alpha_composite(atlas.crop((ax,ay,ax+aw,ay+ah)),(left,top))
            original = np.asarray(source); rebuilt = np.asarray(actual)
            visible = original[:,:,3] > 0
            assert np.array_equal(original[visible],rebuilt[visible]), (kind,pose,'packed reconstruction')
            assert np.array_equal(original[:,:,3],rebuilt[:,:,3]), (kind,pose,'packed alpha')
        encoded = io.BytesIO(); atlas.save(encoded,format='PNG')
        write(OUTPUT / f'{kind}.png',encoded.getvalue())
        write(OUTPUT / f'{kind}.txt', ('\n'.join(lines)+'\n').encode('utf8'))
        report['heroes'][kind] = {'frames': len(lines)//3, 'pieces':len(lines), 'atlas':[1024,height], 'sources':sources, 'losslessReconstruction':True}
    write(ROOT / 'docs/artwork/hero-parts.json', (json.dumps(report,ensure_ascii=False,indent=2)+'\n').encode('utf8'))
    if not check: contact.save(ROOT / 'dist/hero-parts-inspect.png')
    print(json.dumps(report,indent=2))


if __name__ == '__main__':
    main()
