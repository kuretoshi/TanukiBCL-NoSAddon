"""Independent, editable vector artwork for the three native hero parts.

No segmentation of the former full-body bitmaps. Each part has complete filled
surfaces and overlapping seams. Native NoS guide: 300x375, idle y=118..334.
"""
import math
import re
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
SCALE = 4
NATIVE_PPU = 100
HERO_PPU = 112.875
INK = '#10111a'
PALETTES = {
    'Super': dict(suit='#175af3', shadow='#1036a1', light='#4684ff', cape='#ee3041', fold='#ac1738', trim='#ffd439', trimshade='#e09a20', glass='#9ddfec', glassdark='#438fae', shine='#e7fbff'),
    'Evil': dict(suit='#45414d', shadow='#272331', light='#696270', cape='#a847d9', fold='#642187', trim='#ee57d8', trimshade='#a527b5', glass='#d8b1f1', glassdark='#9666b4', shine='#f6eaff')
}


class Drawing:
    def __init__(self, pose=None, offset=(0, 0), slot='Skin', tuck=0):
        self.image = Image.new('RGBA',(300*SCALE,375*SCALE))
        self.draw = ImageDraw.Draw(self.image)
        self.pose = pose
        self.dx, self.dy = offset
        self.front = pose in ('Main','Move','Zipline')
        self.space = 'glass' if slot == 'Visor' else 'body'
        self.tuck = tuck if slot == 'Skin' else 0

    def body_point(self,x,y):
        # Fit the 100 PPU body to the 112.875 PPU costume without widening
        # the visor. Compress the waist below the rigid helmet on footfall.
        return (166 + (x-157.5)*1.205,
                123 + (y-119)*1.11 - self.tuck * min(1, max(0, (y-200)/60)))

    def xy(self,x,y):
        if self.pose == 'EnterVent': y = 164+(y-116)*.72
        if self.front:
            if self.space == 'body':
                x,y = self.body_point(x,y)
            elif self.space == 'glass':
                x,y = 141 + (x-133)*1.012, 150 + (y-146)*.98
            elif self.space == 'cloth':
                x,y = 25+(x-12)*.9, y+10
        return (x+self.dx)*SCALE,(y+self.dy)*SCALE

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
            self.draw.line(points,fill=stroke,width=round(width*SCALE*(HERO_PPU/NATIVE_PPU if self.front else 1)),joint='curve')

    def hand(self, cx, cy, palette, flip=False):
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
        # The native hand and the MoreCosmic hat have different PPU.
        # Match world size on the supersampled canvas before rounding.
        w,h = (int(v * SCALE * HERO_PPU / NATIVE_PPU) for v in hand.size)
        hand=hand.resize((w,h),Image.Resampling.LANCZOS)
        self.image.alpha_composite(hand,(cx*SCALE-w//2,cy*SCALE-h//2))

    def finish(self):
        return self.image.resize((300,375),Image.Resampling.LANCZOS)


# Native Walk at 24 Hz, measured against the body pivot without its floor
# shadow. The two footfalls and passes are different on each half-cycle.
# (head translation, near leg, far leg). Leg coordinates are the local hip
# and the canvas-space boot center X, sole Y, and toe angle in degrees.
RUN = (
    ((5, -24), (137,  98, 291,  48), (181, 233, 296, -34)),
    ((6, -29), (135,  96, 288,  59), (182, 233, 290, -43)),
    ((6, -22), (135,  96, 293,  57), (181, 233, 298, -36)),
    ((5, -11), (136,  97, 307,  50), (181, 232, 309, -20)),
    ((3,  23), (137, 135, 317,  29), (178, 189, 325,   0)),
    ((3,  23), (143, 137, 319,  10), (167, 195, 327,   6)),
    ((6, -36), (159, 213, 301, -30), (144, 112, 281,  43)),
    ((7, -39), (165, 218, 297, -39), (139, 113, 273,  57)),
    ((6, -33), (166, 218, 304, -35), (138, 117, 284,  56)),
    ((4, -10), (162, 220, 326, -17), (139, 110, 298,  47)),
    ((2,  23), (155, 173, 333,   0), (141, 151, 317,  32)),
    ((3,  23), (145, 159, 335,   8), (168, 175, 323, -17)),
)


def run_leg(d, p, leg, near):
    hip, x, sole, angle = leg
    c = math.cos(math.radians(angle))
    s = math.sin(math.radians(angle))
    # Articulate the boots independently from the torso compression.
    hip_x, hip_y = d.body_point(hip, 254)
    x -= d.dx
    y = sole - d.dy - 5 - 17*c - 14*abs(s)

    def boot(u, v):
        return f'{x+c*u-s*v:.2f} {y+s*u+c*v:.2f}'

    d.space = 'boots'
    outline = (f'M {hip_x-21} {hip_y} C {hip_x-21} {hip_y+16} {boot(-21,-13)} {boot(-21,0)} '
               f'C {boot(-21,12)} {boot(-15,17)} {boot(-2,17)} '
               f'C {boot(15,17)} {boot(21,13)} {boot(21,2)} '
               f'C {boot(21,-12)} {hip_x+21} {hip_y+16} {hip_x+21} {hip_y}')
    d.path(outline, p['shadow'])
    d.path(f'M {boot(-16,-2)} C {boot(-6,1)} {boot(6,1)} {boot(16,-2)} '
           f'C {boot(17,9)} {boot(13,12)} {boot(0,12)} '
           f'C {boot(-12,12)} {boot(-17,8)} {boot(-16,-2)} Z',
           p['trim'] if near else p['trimshade'], None)
    d.space = 'body'


def run_cape(d, p, index):
    # The cloth trails the shoulder while the tip lags by two frames.
    if d.pose == 'Zipline':
        phase = index * math.tau / 12
        fold = 191 + round(12 * math.sin(phase*2))
        tip = 180 + round(17 * math.sin(phase*2-1.1))
    else:
        fold = 198 + .48 * (RUN[index-1][0][1] - d.dy)
        tip = 211 + .55 * (RUN[index-2][0][1] - d.dy)
    d.space = 'cloth'
    d.path(f'M 118 182 C 88 166 72 {fold-5} 49 {fold} '
           f'C 34 {fold+3} 25 {tip+1} 12 {tip} '
           f'C 27 {tip+13} 30 {tip+27} 22 {tip+44} '
           f'C 39 {tip+51} 51 {fold+55} 69 {fold+51} '
           f'C 87 {fold+47} 96 251 118 254 Z', p['cape'])
    d.path(f'M 103 220 C 72 {fold+20} 56 {tip+52} 28 {tip+41} '
           f'C 44 {tip+47} 56 {fold+50} 69 {fold+47} '
           f'C 87 {fold+43} 96 247 113 250 Z', p['fold'], None)
    d.path(f'M 98 191 C 79 {fold-13} 56 {fold+22} 31 {tip+11} '
           f'C 60 {tip+30} 75 {fold-2} 98 211 Z', p['fold'], None)
    d.space = 'body'


def ride(index):
    # Swing from the original pooled grip. Keep the full head-to-sole
    # extent as the far knee rises and the two boots swing forward.
    phase = index * math.tau / 12
    dx, dy = round(12*math.sin(phase)), round(4*math.sin(phase-.5))
    swing = round(12*math.sin(phase-.9))
    near = (139, 171+dx+swing, 336+dy, -19)
    far = (180, 235+dx+swing, 321+dy+round(6*math.sin(phase-1.5)), -36)
    return (dx,dy), near, far


def front(kind, slot, pose, index, *, legs_only=False, body_only=False):
    moving = pose in ('Move','Zipline')
    p = PALETTES[kind]
    offset, near, far = ride(index) if pose == 'Zipline' else RUN[index] if moving else ((0,0), None, None)
    tuck = 0
    if pose == 'Move':
        height = max(near[2],far[2]) - (118+offset[1])
        tuck = round(max(0,216-height)*.58)
    d = Drawing(pose, offset, slot, tuck)
    # The exporter measures the same outlines without the cape or pack.
    if legs_only:
        run_leg(d, p, far, False)
        run_leg(d, p, near, True)
        return d.finish()
    if slot == 'Skin':
        if not body_only:
            if moving:
                run_cape(d, p, index)
            else:
                d.path('M 115 181 C 92 190 93 231 76 254 C 69 270 59 283 53 289 C 74 302 96 296 115 281 C 131 263 140 216 128 185 Z',p['cape'])
                d.path('M 110 202 C 103 240 96 270 73 287 C 94 290 108 274 118 248 L 129 198 Z',p['fold'],None)
            d.path('M 110 175 C 92 171 81 180 81 193 L 81 253 C 81 268 90 272 111 271 L 121 249 L 121 189 Z',p['shadow'])
            d.path('M 86 190 C 87 181 99 180 109 183 L 109 195 L 86 198 Z',p['light'],None)
        # Full underlying bean: the helmet is independently drawable/removable.
        if moving:
            run_leg(d, p, far, False)
            d.path('M 109 174 C 109 139 122 119 153 119 C 182 117 205 134 206 161 L 208 245 C 208 269 193 278 160 278 C 121 278 108 265 108 233 Z',p['suit'])
            d.path('M 119 145 C 111 176 115 224 121 254 C 141 266 179 266 203 254 C 199 282 118 280 114 252 C 111 226 110 168 119 145 Z',p['shadow'],None)
            run_leg(d, p, near, True)
        else:
            d.path('M 109 174 C 109 139 122 119 153 119 C 182 117 205 134 206 161 L 208 261 C 208 276 208 291 201 300 C 193 306 177 306 173 299 L 171 278 L 149 278 L 148 300 C 141 307 120 307 115 300 C 109 286 108 255 108 231 Z',p['suit'])
            d.path('M 119 145 C 111 176 115 224 121 254 C 141 266 179 266 203 254 L 204 272 C 178 280 137 278 114 270 C 109 226 110 168 119 145 Z',p['shadow'],None)
            d.path('M 119 290 L 144 290 L 143 298 C 134 301 124 300 119 297 Z',p['trim'],None)
            d.path('M 177 290 L 202 288 L 200 298 C 191 301 183 301 178 298 Z',p['trim'],None)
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


# ClimbUp has 13 samples at 24 Hz. The shoulders shift around x=150
# to leave a visible gap beside each full-size glove during the pull.
# (body offset, left palm, right palm, left boot lift, right boot lift)
CLIMB = (
    ((  6,  1), (53, 224), (235,  61),  0, 30),
    ((  7,  2), (53, 232), (233,  59),  0, 31),
    ((  7,  1), (53, 218), (233,  58),  0, 29),
    ((  4, -2), (53, 167), (238,  61),  1, 23),
    (( -3, -5), (56, 106), (246,  83),  5, 12),
    ((-17, -6), (56,  69), (246, 134), 26,  0),
    ((-21, -3), (64,  59), (246, 194), 31,  0),
    ((-22,  0), (67,  58), (246, 225), 30,  0),
    ((-22,  1), (66,  59), (246, 231), 29,  0),
    ((-21, -1), (61,  62), (246, 194), 24,  1),
    ((-16, -4), (53,  82), (246, 138), 13,  6),
    (( -2, -6), (53, 124), (246,  80),  0, 28),
    ((  4, -4), (53, 185), (243,  65),  0, 32),
)
DESCENT_HANDS = ((97, 93), (233, 93))


def ladder_boot(d, p, side, lift, baseline):
    x = 158 + side * (27 + lift // 5)
    bottom = baseline - round(lift * .8) - d.dy
    d.path(f'M {x-18} 222 L {x-18} {bottom-15} '
           f'C {x-18} {bottom-3} {x-14} {bottom} {x} {bottom} '
           f'C {x+14} {bottom} {x+18} {bottom-4} {x+18} {bottom-15} '
           f'L {x+18} 222 Z', p['shadow'])
    d.path(f'M {x-14} {bottom-17} C {x-7} {bottom-14} {x+6} {bottom-14} {x+14} {bottom-17} '
           f'C {x+14} {bottom-6} {x+11} {bottom-4} {x} {bottom-4} '
           f'C {x-11} {bottom-4} {x-14} {bottom-6} {x-14} {bottom-17} Z',
           p['trimshade'] if lift > 18 else p['trim'], None)


def rear(kind, slot, pose, index):
    p = PALETTES[kind]
    down = pose == 'ClimbDown'
    if slot == 'Visor':
        return Drawing().finish()
    if down:
        offset, left, right, lift_l, lift_r = (7, 37), *DESCENT_HANDS, 0, 0
    else:
        offset, left, right, lift_l, lift_r = CLIMB[index]
    d = Drawing(offset=offset)
    if slot == 'Hat':
        d.path('M 108 151 C 108 116 126 94 158 94 C 191 94 208 116 208 151 C 182 142 135 142 108 151 Z', p['suit'])
        d.path('M 118 132 C 122 107 153 96 176 106 C 151 104 130 118 118 132 Z', p['light'], None)
        return d.finish()

    # Contact remains on the same rung while the shoulders rise.
    for side, lift in ((-1, lift_l), (1, lift_r)):
        ladder_boot(d, p, side, lift, 334 if down else 297)
    d.path('M 108 151 C 108 114 126 94 158 94 C 191 94 208 114 208 151 L 210 225 C 210 254 197 262 158 262 C 119 262 106 254 106 225 Z', p['suit'])
    d.path('M 111 211 C 135 233 182 235 205 211 L 205 233 C 202 267 115 267 111 233 Z', p['shadow'], None)
    if down:
        # One continuous length of cloth behind the pack. The updraft
        # lifts the loose corner a beat after the fold near the shoulder.
        wave = round(9 * math.sin(index * math.tau / 6))
        curl = round(12 * math.sin((index-1) * math.tau / 6))
        d.path(f'M 123 157 C 94 171 89 {152+wave} 73 {140+wave} '
               f'C 56 {127+wave} 43 {140+curl} 24 {122+curl} '
               f'C 34 {146+curl} 18 {167+curl} 31 {188+curl} '
               f'C 61 {184+curl} 65 {209+wave} 88 {225+wave} '
               'C 115 247 164 252 207 244 L 202 157 Z', p['cape'])
        d.path(f'M 106 201 C 77 {180+wave} 78 {153+wave} 35 {144+curl} '
               f'C 62 {165+curl} 56 {182+wave} 106 201 Z', p['fold'], None)
        d.path(f'M 34 {183+curl} C 78 {165+curl} 78 {218+wave} 132 213 '
               'L 201 226 L 202 240 C 166 246 118 242 92 '
               f'{222+wave} C 67 {207+wave} 63 {181+curl} 34 {183+curl} Z', p['fold'], None)
    else:
        # The fabric lags the weight transfer by two frames.
        sway = round((CLIMB[index-2][0][0] + 8) * .45)
        a, b = 252 + sway, 252 - sway
        d.path(f'M 115 154 C 100 180 109 216 {100+sway} {a} '
               f'C 126 {a+10} 146 244 161 251 C 185 258 197 {b+8} {216+sway} {b} '
               'C 206 220 217 181 202 154 Z', p['cape'])
        d.path(f'M 128 178 L {110+sway} {a-2} C 130 {a+2} 150 229 160 250 L 191 244 L 204 242 L 187 175 Z', p['fold'], None)
    # The pack and its top flap stay visible from behind.
    d.path('M 119 166 C 122 153 192 153 197 166 C 203 182 203 218 197 230 C 191 242 125 242 119 230 C 114 217 114 182 119 166 Z', p['shadow'])
    d.path('M 122 168 C 134 159 182 159 194 168 L 196 181 C 173 177 143 177 121 181 Z', p['light'], None)
    d.path('M 122 181 C 142 178 174 178 195 181', None, INK, 5)
    d.path('M 147 179 L 169 179 L 168 190 L 148 190 Z', p['trim'], INK, 4)
    d.hand(*left, p)
    d.hand(*right, p, True)
    return d.finish()


def render(kind,slot,pose,index):
    if pose in ('Climb','ClimbDown'): return rear(kind,slot,pose,index)
    return front(kind,slot,pose,index)
