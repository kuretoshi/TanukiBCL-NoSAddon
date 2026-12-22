"""Independent, editable vector artwork for the three native hero parts.

No segmentation of the former full-body bitmaps. Each part has complete filled
surfaces and overlapping seams. Native NoS guide: 300x375, idle y=116..308.
"""
import math
import re
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
SCALE = 4
INK = '#10111a'
PALETTES = {
    'Super': dict(suit='#175af3', shadow='#1036a1', light='#4684ff', cape='#ee3041', fold='#ac1738', trim='#ffd439', trimshade='#e09a20', glass='#9ddfec', glassdark='#438fae', shine='#e7fbff'),
    'Evil': dict(suit='#45414d', shadow='#272331', light='#696270', cape='#a847d9', fold='#642187', trim='#ee57d8', trimshade='#a527b5', glass='#d8b1f1', glassdark='#9666b4', shine='#f6eaff')
}


class Drawing:
    def __init__(self, pose='Main'):
        self.image = Image.new('RGBA',(300*SCALE,375*SCALE))
        self.draw = ImageDraw.Draw(self.image)
        self.pose = pose

    def xy(self,x,y):
        if self.pose == 'EnterVent': y = 164+(y-116)*.72
        return x*SCALE,y*SCALE

    def path(self, data, fill, stroke=INK, width=8):
        tokens = re.findall(r'[MLCZ]|-?\d+(?:\.\d+)?',data)
        points=[]; i=0; current=(0,0)
        while i < len(tokens):
            command=tokens[i]; i+=1
            if command in ('M','L'):
                current=(float(tokens[i]),float(tokens[i+1]));i+=2;points.append(self.xy(*current))
            elif command == 'C':
                a,b,c=[(float(tokens[i+j]),float(tokens[i+j+1])) for j in (0,2,4)];i+=6
                for step in range(1,25):
                    t=step/24;s=1-t
                    points.append(self.xy(s*s*s*current[0]+3*s*s*t*a[0]+3*s*t*t*b[0]+t*t*t*c[0],s*s*s*current[1]+3*s*s*t*a[1]+3*s*t*t*b[1]+t*t*t*c[1]))
                current=c
            elif command == 'Z': points.append(points[0])
            else: raise ValueError(command)
        if fill: self.draw.polygon(points,fill=fill)
        if stroke:
            self.draw.line(points,fill=stroke,width=round(width*SCALE),joint='curve')

    def hand(self, cx, cy, palette, flip=False, height=74):
        # Actual game ClimbDownHands palms, matching the provided ladder guide.
        # Select its left/right hand, never the unrelated NoS thumbs-up emote.
        pair=Image.open(ROOT/'docs/artwork/hero-hands-game.png').convert('RGBA')
        x=pair.width//2 if flip else 0
        hand=pair.crop((x,0,x+pair.width//2,pair.height))
        hand=hand.crop(hand.getchannel('A').getbbox())
        colors=[]
        target=tuple(int(palette['trim'][i:i+2],16) for i in (1,3,5))
        shadow=tuple(int(palette['trimshade'][i:i+2],16) for i in (1,3,5))
        for r,g,b,a in hand.getdata():
            if max(r,g,b)>64:
                r,g,b=[min(255,round((target[i]*r+shadow[i]*b)/255)) for i in range(3)]
            colors.append((r,g,b,a))
        hand.putdata(colors)
        width=round(height*hand.width/hand.height)
        hand=hand.resize((width*SCALE,height*SCALE),Image.Resampling.LANCZOS)
        self.image.alpha_composite(hand,(round((cx-width/2)*SCALE),round((cy-height/2)*SCALE)))

    def finish(self):
        return self.image.resize((300,375),Image.Resampling.LANCZOS)


def front(kind, slot, pose, index):
    p=PALETTES[kind];d=Drawing(pose)
    phase=index*math.tau/12 if pose == 'Move' else 0
    stride=round(math.sin(phase)*6); leftlift=round(max(0,math.cos(phase))*6) if pose=='Move' else 0
    rightlift=round(max(0,-math.cos(phase))*6) if pose=='Move' else 0
    if slot == 'Skin':
        wave=round(math.sin(phase)*9)
        d.path(f'M 115 181 C 92 190 93 231 76 254 C 69 270 {59+wave} 283 {53+wave} 289 C 74 302 96 296 115 281 C 131 263 140 216 128 185 Z',p['cape'])
        d.path(f'M 110 202 C 103 240 96 270 {73+wave} 287 C 94 290 108 274 118 248 L 129 198 Z',p['fold'],None)
        d.path('M 110 175 C 92 171 81 180 81 193 L 81 253 C 81 268 90 272 111 271 L 121 249 L 121 189 Z',p['shadow'])
        d.path('M 86 190 C 87 181 99 180 109 183 L 109 195 L 86 198 Z',p['light'],None)
        # Full underlying bean: the helmet is independently drawable/removable.
        d.path(f'M 109 174 C 109 139 122 119 153 119 C 182 117 205 134 206 161 L 208 261 C 208 276 {208+stride} {291-rightlift} {201+stride} {300-rightlift} C {193+stride} {306-rightlift} {177+stride} {306-rightlift} {173+stride} {299-rightlift} L 171 278 L 149 278 L {148-stride} {300-leftlift} C {141-stride} {307-leftlift} {120-stride} {307-leftlift} {115-stride} {300-leftlift} C 109 286 108 255 108 231 Z',p['suit'])
        d.path('M 119 145 C 111 176 115 224 121 254 C 141 266 179 266 203 254 L 204 272 C 178 280 137 278 114 270 C 109 226 110 168 119 145 Z',p['shadow'],None)
        d.path(f'M {119-stride} {290-leftlift} L {144-stride} {290-leftlift} L {143-stride} {298-leftlift} C {134-stride} {301-leftlift} {124-stride} {300-leftlift} {119-stride} {297-leftlift} Z',p['trim'],None)
        d.path(f'M {177+stride} {290-rightlift} L {202+stride} {288-rightlift} L {200+stride} {298-rightlift} C {191+stride} {301-rightlift} {183+stride} {301-rightlift} {178+stride} {298-rightlift} Z',p['trim'],None)
        d.path('M 112 249 C 140 256 176 258 205 249 L 205 260 C 175 269 139 266 112 260 Z',p['trim'],INK,5)
        d.path('M 176 246 C 188 246 189 264 177 265 C 166 266 165 247 176 246 Z',p['trim'],INK,5)
        d.path('M 177 215 L 194 225 L 177 240 L 160 226 Z',p['trim'],INK,5)
        d.path('M 177 219 L 187 225 L 166 225 Z','#fff0a0' if kind=='Super' else '#ffb0ed',None)
    elif slot == 'Hat':
        d.path('M 109 181 C 108 142 122 119 153 119 C 183 117 205 134 206 161 L 208 199 C 178 208 140 205 109 198 Z',p['suit'])
        d.path('M 127 133 C 114 158 119 182 124 199 L 113 196 C 108 164 115 141 127 133 Z',p['shadow'],None)
        d.path('M 133 131 C 152 122 178 126 190 139 C 169 133 152 132 133 138 Z',p['light'],None)
    else:
        d.path('M 152 151 C 171 143 203 145 216 156 C 229 166 228 186 218 197 C 205 209 174 211 154 203 C 141 198 136 185 138 171 C 140 161 144 155 152 151 Z',p['glass'])
        d.path('M 142 176 C 154 193 193 200 221 183 C 221 198 202 204 183 205 C 164 205 148 198 144 190 Z',p['glassdark'],None)
        d.path('M 158 158 C 172 153 194 156 202 162 C 208 168 200 171 193 168 C 180 164 170 168 159 167 C 151 166 151 162 158 158 Z',p['shine'],None)
        d.path('M 152 151 C 171 143 203 145 216 156 C 229 166 228 186 218 197 C 205 209 174 211 154 203 C 141 198 136 185 138 171 C 140 161 144 155 152 151 Z',None)
    return d.finish()


def rear(kind,slot,pose,index):
    p=PALETTES[kind];d=Drawing();down=pose=='ClimbDown';dy=25 if down else 0
    if slot=='Visor': return d.finish()
    # Back-view body uses the guide's centered backpack and short feet.
    if slot=='Skin':
        d.path('M 114 177 C 100 193 93 234 80 271 C 106 287 139 282 167 273 C 195 261 208 210 201 180 Z',p['cape'])
        body=Drawing()
        body.path('M 111 168 C 112 134 127 117 157 117 C 190 117 206 138 207 171 L 210 258 C 211 282 202 300 190 301 L 174 301 L 170 278 L 148 278 L 146 302 C 134 310 116 303 114 294 C 108 267 107 211 111 168 Z',p['suit'])
        body.path('M 125 178 C 142 170 180 171 192 180 C 202 192 202 236 198 253 C 193 266 136 268 123 256 C 115 242 115 190 125 178 Z',p['shadow'])
        body.path('M 125 187 C 145 181 177 181 193 188 L 194 200 C 173 194 144 193 124 200 Z',p['light'],None)
        body.path('M 117 292 L 142 292 L 141 301 L 123 301 Z',p['trim'],None)
        body.path('M 177 291 L 199 290 L 193 299 L 178 299 Z',p['trim'],None)
        shifted=body.image
        d.image.alpha_composite(shifted,(0,dy*SCALE))
        if down:
            d.hand(102,111,p);d.hand(222,111,p,True)
        else:
            d.hand(217 if index==0 else 104,51,p,index==0)
            d.hand(99 if index==0 else 221,211,p,index!=0)
    else:
        cap=Drawing()
        cap.path('M 111 172 C 112 137 127 117 157 117 C 189 117 206 138 207 172 C 183 161 138 160 111 172 Z',p['suit'])
        cap.path('M 127 136 C 145 124 177 126 190 140 C 165 132 144 132 127 142 Z',p['light'],None)
        d.image.alpha_composite(cap.image,(0,dy*SCALE))
    return d.finish()


def zipline(kind,slot,index):
    p=PALETTES[kind];d=Drawing()
    if slot=='Skin':
        wave=round(math.sin(index*math.pi/2)*8)
        d.path(f'M 104 169 C 82 190 73 223 {38+wave} 247 C 63 268 88 267 114 251 L 151 198 Z',p['cape'])
        d.path('M 96 172 C 80 169 70 179 71 192 L 81 237 C 84 247 99 246 112 238 Z',p['shadow'])
        d.path('M 96 175 C 82 151 94 127 123 122 C 152 116 172 136 179 162 L 192 219 C 209 207 221 214 226 226 C 229 234 220 242 209 249 L 184 265 C 168 272 148 267 137 258 L 112 237 Z',p['suit'])
        d.path('M 151 233 C 175 223 190 231 195 243 L 220 238 C 231 237 235 251 225 258 L 190 277 C 178 279 166 269 154 260 Z',p['suit'])
        d.path('M 207 217 L 219 216 C 230 224 225 235 219 240 L 207 247 L 201 233 Z',p['trim'],INK,5)
        d.path('M 215 241 L 225 241 C 235 250 228 257 218 262 L 208 268 L 203 253 Z',p['trim'],INK,5)
        d.path('M 121 216 L 176 205 L 180 216 L 128 231 Z',p['trim'],INK,5)
        d.path('M 149 182 L 168 187 L 155 204 L 137 195 Z',p['trim'],INK,5)
        d.hand(220,55,p,True,height=52)
    elif slot=='Hat':
        d.path('M 96 176 C 81 152 94 128 123 122 C 153 116 173 137 179 162 L 184 182 C 155 197 123 196 104 189 Z',p['suit'])
        d.path('M 105 143 C 117 128 144 126 160 141 C 139 135 123 138 108 150 Z',p['light'],None)
    else:
        d.path('M 131 153 C 149 144 180 145 194 155 C 207 163 213 182 202 195 C 191 208 164 214 144 205 C 130 199 121 184 123 171 C 124 162 127 157 131 153 Z',p['glass'])
        d.path('M 128 176 C 141 195 176 205 205 187 C 202 202 179 211 158 205 C 142 202 133 193 128 184 Z',p['glassdark'],None)
        d.path('M 137 156 C 149 151 175 152 187 159 C 194 165 186 169 179 167 L 140 167 C 132 166 130 161 137 156 Z',p['shine'],None)
        d.path('M 131 153 C 149 144 180 145 194 155 C 207 163 213 182 202 195 C 191 208 164 214 144 205 C 130 199 121 184 123 171 C 124 162 127 157 131 153 Z',None)
    return d.finish()


def render(kind,slot,pose,index):
    if pose in ('Climb','ClimbDown'): return rear(kind,slot,pose,index)
    if pose=='Zipline': return zipline(kind,slot,index)
    return front(kind,slot,pose,index)
