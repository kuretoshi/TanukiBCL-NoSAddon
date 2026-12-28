"""Render independently authored hero parts as standard MoreCosmic costumes.

Source geometry is in hero_part_art.py; no bitmap segmentation/cropping. The
legacy full-body definitions are composites of these same parts for API/pose
compatibility. Existing NoS resources and the approved hand are reused.
"""
from pathlib import Path
import hashlib
import io
import json
import sys
import numpy as np
from PIL import Image, ImageFilter
from hero_part_art import CLIMB, DESCENT_HANDS, HERO_PPU, NATIVE_PPU, PALETTES, RUN, front, render, ride
from zipline_layout import components

if not hasattr(Image.Image,'get_flattened_data'):
    Image.Image.get_flattened_data=Image.Image.getdata
ROOT=Path(__file__).resolve().parent.parent
SLOTS=('Skin','Hat','Visor')
POSES={'Main':1,'Move':12,'Climb':13,'ClimbDown':6,'EnterVent':1,'Zipline':12}
FREE_FPS = 12


# Measurements of the installed normal body at 100 PPU. Ignore the grey
# ground shadow. Foot span uses the lowest 30 native pixels of the legs.
WALK_HEAD = (115,120,114,104,74,74,126,129,123,103,74,74)
WALK_HEIGHT = (177,177,177,177,163,163,192,191,192,191,170,170)
WALK_SPAN = (165,166,166,165,96,97,129,130,129,130,61,61)


def pixels(native):
    return round(native*HERO_PPU/NATIVE_PPU)


def visible_bounds(tile):
    return tile.getchannel('A').point(lambda a:255 if a>=128 else 0).getbbox()


def check_run(kind, frames, merged):
    # Native idle and the two extreme strides must match after the PPU
    # conversion, not merely look similar in unscaled source PNGs.
    assert len(RUN) == POSES['Move']
    assert len({hashlib.sha256(f.tobytes()).digest() for f in merged['Move']}) == len(RUN)
    _,top,_,bottom = visible_bounds(merged['Main'][0])
    assert (top,bottom-top) == (118,pixels(191)), (kind, 'idle',top,bottom)
    body = front(kind,'Skin','Main',0,body_only=True)
    l,_,r,_ = visible_bounds(body.crop((0,226,300,227)))
    assert r-l == pixels(113), (kind,'chest width',r-l)
    l,t,r,b = visible_bounds(frames['Visor']['Main'][0])
    assert (r-l,b-t) == (pixels(87),pixels(61)), (kind,'glass',r-l,b-t)

    tops,spans,heights = [],[],[]
    for i, ((dx, dy), _, _) in enumerate(RUN):
        for slot in ('Hat', 'Visor'):
            idle = frames[slot]['Main'][0]
            expected = Image.new('RGBA', idle.size)
            expected.paste(idle, (dx, dy))
            assert frames[slot]['Move'][i].tobytes() == expected.tobytes(), (kind, i, slot, 'head alignment')
        frame = merged['Move'][i]
        assert len(components(frame)) == 1, (kind, i, 'detached part')
        _,t,_,b = visible_bounds(frame)
        tops.append(t)
        heights.append(b-t)
        # Render the two vector legs alone, so a long cape cannot inflate
        # the measured stride. The bottom boot must also be visible in-game.
        legs = front(kind,'Skin','Move',i,legs_only=True)
        assert visible_bounds(legs)[3] == b, (kind,i,'sole covered')
        left,_,right,_ = visible_bounds(legs.crop((0,b-pixels(30),300,b)))
        spans.append(right-left)
        assert abs(224.278125 - t - WALK_HEAD[i]*HERO_PPU/NATIVE_PPU) <= .51, (kind,i,'head',t)
        assert b-t == pixels(WALK_HEIGHT[i]), (kind,i,'height',b-t)
        assert right-left == pixels(WALK_SPAN[i]), (kind,i,'stride',right-left)
        if i in (1,7):
            rgba = np.asarray(legs)
            def boot_x(key):
                color = list(bytes.fromhex(PALETTES[kind][key][1:]))
                _,x = np.nonzero((rgba[:,:,:3] == color).all(axis=2))
                return x.mean()
            spread = boot_x('trim') - boot_x('trimshade')
            assert (spread < -85 if i == 1 else spread > 85), (kind, i, 'foot order', spread)
    assert max(tops)-min(tops) == pixels(55) and max(spans) == pixels(166)
    return {'idleHeight':bottom-top, 'chestWidth':pixels(113), 'visor':[pixels(87),pixels(61)],
            'walkHeadY':tops, 'walkSpan':spans, 'walkHeight':heights}


def check_travel(kind, merged):
    assert len(CLIMB) == POSES['Climb']
    for pose in ('Climb', 'ClimbDown', 'Zipline'):
        tiles = merged[pose]
        assert len({hashlib.sha256(f.tobytes()).digest() for f in tiles}) == POSES[pose], (kind, pose, 'duplicate frames')
        for i, frame in enumerate(tiles):
            parts = components(frame, include_pixels=pose != 'Zipline')
            if pose == 'Zipline':
                # The game owns the grip. No second hand may be baked in.
                assert len(parts)==1 and not frame.crop((0,0,300,100)).getbbox(), (kind,i,'duplicate grip')
                _,t,_,b = parts[0]['bounds']
                assert b-t==pixels(191), (kind,i,'ride height',b-t)
                continue
            expected = DESCENT_HANDS if pose == 'ClimbDown' else CLIMB[i][1:3]
            assert len(parts) == 1 + len(expected), (kind, pose, i, 'hands must be separate')
            hands = sorted(p['bounds'] for p in parts[1:])
            for (x, y), (l, t, r, b) in zip(expected, hands):
                assert abs((l+r)/2-x) <= 1 and abs((t+b)/2-y) <= 1, (kind, pose, i, 'grip moved')
                assert (r-l,b-t) == (pixels(84),pixels(92)), (kind, pose, i, 'palm size')
            body = np.zeros((375,300),dtype=np.uint8)
            body.flat[parts[0]['pixels']] = 255
            clearance = np.asarray(Image.fromarray(body).filter(ImageFilter.MaxFilter(9)))
            assert not any(clearance.flat[p['pixels']].any() for p in parts[1:]), (kind, pose, i, 'palm too close')
            if pose == 'ClimbDown':
                # Check grips, helmet, pack and boots, excluding the cloth
                # passing along the left side and just below the pack.
                for box in ((0, 0, 300, 139), (135, 139, 195, 268), (0, 294, 300, 375)):
                    assert tiles[0].crop(box).tobytes() == frame.crop(box).tobytes(), (kind, pose, i, 'slide drift')
            elif pose == 'Climb' and i in (1, 7):
                alpha = np.asarray(frame)[:, :, 3]
                left, right = [np.nonzero(alpha[:, x:x+22] >= 128)[0].max() for x in (117, 176)]
                assert (left-right >= 20 if i == 1 else right-left >= 20), (kind, i, 'ladder footfall')


def main():
    check='--check' in sys.argv
    def write(path,data):
        if check:
            assert path.read_bytes()==data,'Stale generated asset: '+str(path)
        elif not path.exists() or path.read_bytes()!=data:
            path.parent.mkdir(parents=True,exist_ok=True)
            path.write_bytes(data)
    def save(path,frames):
        strip=Image.new('RGBA',(300*len(frames),375))
        for i,frame in enumerate(frames): strip.paste(frame,(300*i,0))
        encoded=io.BytesIO();strip.save(encoded,format='PNG');write(path,encoded.getvalue())
    definition_path=ROOT/'addon/MoreCosmic/Contents.json'
    definition=json.loads(definition_path.read_text(encoding='utf-8-sig'))
    names={kind+'Hero'+slot+suffix for kind in ('Super','Evil') for slot in SLOTS for suffix in ('','Zipline')}
    for category in ('Hats','Visors'):
        definition[category]=[item for item in definition.get(category,[]) if not(item.get('Author')=='TanukiBCL' and item.get('Name') in names)]
    source_paths=['scripts/hero_part_art.py','docs/artwork/hero-hands-game.png','docs/artwork/hero-hands-game.json']
    def source_hash(name):
        data=(ROOT/name).read_bytes()
        if Path(name).suffix in ('.py','.json'):data=data.replace(b'\r\n',b'\n')
        return hashlib.sha256(data).hexdigest()
    report={'format':'Standard MoreCosmic Hats/Visors','artwork':'Independent complete vector parts; no segmentation of previous full-body artwork','canvas':[300,375],'nativePivot':[.53,.575],'pixelsPerUnit':HERO_PPU,'textHashLineEndings':'LF','sources':{name:source_hash(name) for name in source_paths},'heroes':{}}
    report['descentHands'] = DESCENT_HANDS
    report['ride'] = [ride(i) for i in range(POSES['Zipline'])]
    contact=Image.new('RGBA',(1200,750),(56,65,70,255))
    animations={}
    for row,(kind,folder) in enumerate((('Super','HOb85tfub'),('Evil','0Wg0o9Ic'))):
        driver = next(item for item in definition['Hats'] if item['Author']=='TanukiBCL' and item['Name']==kind+'Hero')
        driver['FPS'] = FREE_FPS
        driver['Climb']['Length'] = POSES['Climb']
        driver['ClimbDown']['Length'] = POSES['ClimbDown']
        frames={slot:{pose:[] for pose in POSES} for slot in SLOTS};merged={pose:[] for pose in POSES}
        for pose,count in POSES.items():
            for i in range(count):
                whole=Image.new('RGBA',(300,375))
                for slot in SLOTS:
                    frame=render(kind,slot,pose,i);bounds=frame.getchannel('A').getbbox()
                    if bounds:
                        assert 0<bounds[0]<bounds[2]<300 and 0<bounds[1]<bounds[3]<375,(kind,slot,pose,i,'clipped artwork')
                    else: assert slot=='Visor' and pose in ('Climb','ClimbDown')
                    frames[slot][pose].append(frame);whole.alpha_composite(frame)
                merged[pose].append(whole)
            base=ROOT/'addon/MoreCosmic/hats/tWg4uMeMb'/folder
            legacy=ROOT/f'addon/Resources/Heroes/{kind}Zipline.png' if pose=='Zipline' else base/(pose+'.png')
            save(legacy,merged[pose])
        measurements = check_run(kind, frames, merged)
        measurements['rideHeight'] = [visible_bounds(f)[3]-visible_bounds(f)[1] for f in merged['Zipline']]
        check_travel(kind, merged)
        for col,frame in enumerate([merged['Main'][0]]+[frames[s]['Main'][0] for s in SLOTS]): contact.alpha_composite(frame,(300*col,375*row))
        animations[kind]=merged
        for slot in SLOTS:
            category='Visors' if slot=='Visor' else 'Hats';directory='visors' if slot=='Visor' else 'hats';address=f'TanukiHeroParts/{kind}{slot}'
            item={'Name':kind+'Hero'+slot,'Author':'TanukiBCL','Package':'TanukiHeroes','IsHidden':True,'Adaptive':False,'FPS':FREE_FPS}
            if category=='Hats': item.update(Bounce=False,HideHands=slot=='Skin')
            for pose,count in POSES.items():
                save(ROOT/f'addon/MoreCosmic/{directory}/{address}/{pose}.png',frames[slot][pose])
                image={'Address':f'{address}/{pose}.png'}
                if count>1: image.update(Length=count)
                if pose in ('Move', 'Climb'): image.update(AnimSync=1)
                if pose=='Zipline':
                    helper={'Name':kind+'Hero'+slot+'Zipline','Author':'TanukiBCL','Package':'TanukiHeroes','IsHidden':True,'Adaptive':False,'FPS':FREE_FPS,'Main':image}
                    if category=='Hats': helper.update(Bounce=False,HideHands=slot=='Skin')
                else: item[pose]=image
            item['ExitVent']=dict(item['EnterVent']);item['Exile']=dict(item['Main'])
            helper['Climb']=dict(item['Climb']);helper['ClimbDown']=dict(item['ClimbDown'])
            definition[category].extend([item,helper])
        # Decode native strips to prove all three parts actually overlap/align with
        # the legacy full-body driver, without holes from bitmap segmentation.
        for pose,count in POSES.items():
            for i in range(count):
                actual=Image.new('RGBA',(300,375))
                for slot in SLOTS:
                    directory='visors' if slot=='Visor' else 'hats'
                    with Image.open(ROOT/f'addon/MoreCosmic/{directory}/TanukiHeroParts/{kind}{slot}/{pose}.png') as strip:
                        assert strip.size==(300*count,375)
                        actual.alpha_composite(strip.crop((300*i,0,300*(i+1),375)))
                assert actual.tobytes()==merged[pose][i].tobytes(),(kind,pose,i,'stored composition')
        report['heroes'][kind]={'frames':sum(POSES.values()),'pieces':len(SLOTS)*sum(POSES.values()),'poses':POSES,'completeParts':True,'nativeAnchorsVerified':True,'measurements':measurements}
    identities=set()
    for category in ('Hats','Visors'):
        for item in definition[category]:
            identity=(category,item['Author'],item['Name']);assert identity not in identities;identities.add(identity)
            if item['Package']!='TanukiHeroes' or item['Author']!='TanukiBCL': continue
            assert 'Main' in item and (category!='Hats' or 'Climb' in item)
            assert item['Adaptive'] is False and item['IsHidden'] is True and item['FPS']==FREE_FPS
            for pose in ('Climb', 'ClimbDown', 'Move', 'Main'):
                if pose not in item: continue
                expected = 'Zipline' if pose=='Main' and item['Name'].endswith('Zipline') else pose
                assert item[pose].get('Length',1)==POSES[expected], (item['Name'],pose)
                assert item[pose].get('AnimSync',0)==int(pose in ('Move','Climb')), (item['Name'],pose)
            if category=='Hats': assert item['Bounce'] is False
            for image in (v for v in item.values() if isinstance(v,dict) and 'Address' in v):
                path=Path(image['Address']);assert not path.is_absolute() and '..' not in path.parts
                with Image.open(ROOT/'addon/MoreCosmic'/category.lower()/path) as strip:assert strip.size==(300*image.get('Length',1),375)
    write(definition_path,(json.dumps(definition,ensure_ascii=False,indent=2)+'\n').encode('utf8'))
    write(ROOT/'docs/artwork/hero-parts.json',(json.dumps(report,ensure_ascii=False,indent=2)+'\n').encode('utf8'))
    if not check:
        (ROOT/'dist').mkdir(exist_ok=True)
        contact.save(ROOT/'dist/hero-independent-parts.png')
        for kind,merged in animations.items():
            for pose in ('Move','Climb','ClimbDown','Zipline'):
                # GIF delays are centiseconds. Round cumulative time, so each
                # animation loop keeps its native duration to the nearest tick.
                fps = 24 if pose in ('Move','Climb') else FREE_FPS
                ticks = [round(i*100/fps) for i in range(POSES[pose]+1)]
                duration = [10*(b-a) for a,b in zip(ticks,ticks[1:])]
                merged[pose][0].save(ROOT/f'dist/hero-{kind.lower()}-{pose.lower()}.gif',save_all=True,append_images=merged[pose][1:],duration=duration,loop=0,disposal=2)
        for name in ('Super.png','Super.txt','Evil.png','Evil.txt'):
            old=ROOT/'addon/Resources/Heroes/Parts'/name
            if old.exists():old.unlink()
    print('PASS both heroes: 14 definitions, 36 part strips, 90 poses, native idle, all 12 strides, ladder grips, ride height and native hand clearance.')


if __name__=='__main__':main()
