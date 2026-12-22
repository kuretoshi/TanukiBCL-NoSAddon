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
from PIL import Image
from hero_part_art import render
from zipline_layout import components

if not hasattr(Image.Image,'get_flattened_data'):
    Image.Image.get_flattened_data=Image.Image.getdata
ROOT=Path(__file__).resolve().parent.parent
SLOTS=('Skin','Hat','Visor')
POSES={'Main':1,'Move':12,'Climb':2,'ClimbDown':1,'EnterVent':1,'Zipline':4}


def main():
    check='--check' in sys.argv
    def write(path,data):
        if check:
            assert path.read_bytes()==data,'Stale generated asset: '+str(path)
        else:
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
    report={'format':'Standard MoreCosmic Hats/Visors','artwork':'Independent complete vector parts; no segmentation of previous full-body artwork','canvas':[300,375],'nativePivot':[.53,.575],'pixelsPerUnit':112.875,'textHashLineEndings':'LF','sources':{name:source_hash(name) for name in source_paths},'heroes':{}}
    contact=Image.new('RGBA',(1200,750),(56,65,70,255))
    animations={}
    for row,(kind,folder) in enumerate((('Super','HOb85tfub'),('Evil','0Wg0o9Ic'))):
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
                if pose=='Zipline':
                    parts=components(whole);hand=max((p for p in parts[1:] if p['bounds'][3]<parts[0]['bounds'][1]),key=lambda p:p['area'])['bounds']
                    assert abs((hand[0]+hand[2])/2-220)<=1 and abs((hand[1]+hand[3])/2-55)<=1,'Zipline grip moved'
            base=ROOT/'addon/MoreCosmic/hats/tWg4uMeMb'/folder
            legacy=ROOT/f'addon/Resources/Heroes/{kind}Zipline.png' if pose=='Zipline' else base/(pose+'.png')
            save(legacy,merged[pose])
        # Native guide height/feet are held for idle; walking head/visor never stretch.
        b=merged['Main'][0].getchannel('A').point(lambda a:255 if a>=128 else 0).getbbox()
        assert abs(b[1]-116)<=2 and abs(b[3]-308)<=2,(kind,'native idle vertical alignment',b)
        for slot in ('Hat','Visor'):
            assert all(frame.tobytes()==frames[slot]['Main'][0].tobytes() for frame in frames[slot]['Move']), 'Walking stretches head/visor'
        assert len({hashlib.sha256(f.tobytes()).digest() for f in merged['Move']})==12,'Repeated walk frames'
        for col,frame in enumerate([merged['Main'][0]]+[frames[s]['Main'][0] for s in SLOTS]): contact.alpha_composite(frame,(300*col,375*row))
        animations[kind]=merged
        for slot in SLOTS:
            category='Visors' if slot=='Visor' else 'Hats';directory='visors' if slot=='Visor' else 'hats';address=f'TanukiHeroParts/{kind}{slot}'
            item={'Name':kind+'Hero'+slot,'Author':'TanukiBCL','Package':'TanukiHeroes','IsHidden':True,'Adaptive':False,'FPS':1}
            if category=='Hats': item.update(Bounce=False,HideHands=slot=='Skin')
            for pose,count in POSES.items():
                save(ROOT/f'addon/MoreCosmic/{directory}/{address}/{pose}.png',frames[slot][pose])
                image={'Address':f'{address}/{pose}.png'}
                if count>1: image.update(Length=count,AnimSync=1)
                if pose=='Zipline':
                    helper={'Name':kind+'Hero'+slot+'Zipline','Author':'TanukiBCL','Package':'TanukiHeroes','IsHidden':True,'Adaptive':False,'FPS':1,'Main':image}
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
        report['heroes'][kind]={'frames':21,'pieces':63,'completeParts':True,'nativeAnchorsVerified':True}
    identities=set()
    for category in ('Hats','Visors'):
        for item in definition[category]:
            identity=(category,item['Author'],item['Name']);assert identity not in identities;identities.add(identity)
            if item['Name'] not in names or item['Author']!='TanukiBCL': continue
            assert 'Main' in item and (category!='Hats' or 'Climb' in item)
            assert item['Adaptive'] is False and item['IsHidden'] is True and item['FPS']==1
            if category=='Hats': assert item['Bounce'] is False
            for image in (v for v in item.values() if isinstance(v,dict) and 'Address' in v):
                path=Path(image['Address']);assert not path.is_absolute() and '..' not in path.parts
                with Image.open(ROOT/'addon/MoreCosmic'/category.lower()/path) as strip:assert strip.size==(300*image.get('Length',1),375)
    write(definition_path,(json.dumps(definition,ensure_ascii=False,indent=2)+'\n').encode('utf8'))
    write(ROOT/'docs/artwork/hero-parts.json',(json.dumps(report,ensure_ascii=False,indent=2)+'\n').encode('utf8'))
    if not check:
        contact.save(ROOT/'dist/hero-independent-parts.png')
        for kind,merged in animations.items():
            for pose in ('Move','Climb','Zipline'):
                merged[pose][0].save(ROOT/f'dist/hero-{kind.lower()}-{pose.lower()}.gif',save_all=True,append_images=merged[pose][1:],duration=90 if pose=='Move' else 240,loop=0,disposal=2)
        for name in ('Super.png','Super.txt','Evil.png','Evil.txt'):
            old=ROOT/'addon/Resources/Heroes/Parts'/name
            if old.exists():old.unlink()
    print('PASS independent NoS hero parts: 12 standard definitions, 36 PNG strips, 42 poses, complete layers, native height/feet, rigid walking head, unclipped art and fixed zipline grip.')


if __name__=='__main__':main()
