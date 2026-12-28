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
    def __init__(self, pose='Main', offset=(0, 0), angle=0, pivot=(0, 0)):
        self.image = Image.new('RGBA',(300*SCALE,375*SCALE))
        self.draw = ImageDraw.Draw(self.image)
        self.pose = pose
        self.dx, self.dy = offset
        self.pivot = pivot
        self.cos, self.sin = math.cos(math.radians(angle)), math.sin(math.radians(angle))

    def xy(self,x,y):
        if self.pose == 'EnterVent': y = 164+(y-116)*.72
        if self.sin:
            cx, cy = self.pivot
            u, v = x - cx, y - cy
            x, y = cx + u*self.cos - v*self.sin, cy + u*self.sin + v*self.cos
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


# One native Run cycle. Each row gives the rigid upper-body translation,
# then the near and far leg (hip X, ankle X, sole Y, toe angle in degrees).
# Sole heights are in canvas space so planted feet stay on the idle baseline.
# The near leg trails on the first bound and leads on the second.
RUN = (
    ((5, -12), (137, 110, 277,  48), (181, 207, 283, -34)),
    ((6, -19), (135, 101, 267,  59), (182, 216, 276, -43)),
    ((6, -15), (135, 100, 270,  57), (181, 213, 284, -36)),
    ((5,  -5), (136, 104, 281,  50), (181, 200, 301, -20)),
    ((3,   7), (137, 117, 297,  29), (178, 179, 308,   0)),
    ((3,   5), (143, 140, 299,  10), (167, 158, 308,   6)),
    ((6, -13), (159, 190, 289, -30), (144, 123, 278,  43)),
    ((7, -22), (165, 207, 282, -39), (139, 107, 263,  57)),
    ((6, -17), (166, 211, 288, -35), (138, 103, 265,  56)),
    ((4,  -5), (162, 200, 304, -17), (139, 108, 279,  47)),
    ((2,   8), (155, 177, 308,   0), (141, 120, 299,  32)),
    ((3,   5), (145, 151, 308,   8), (168, 178, 302, -17)),
)


def run_leg(d, p, leg, near):
    hip, x, sole, angle = leg
    c = math.cos(math.radians(angle))
    s = math.sin(math.radians(angle))
    # Local boot coordinates rotate with the ankle. The leg curves into the
    # cuff, keeping the same short, round silhouette even on the back kick.
    x -= d.dx
    y = sole - d.dy - 4 - 14*c - 11*abs(s)

    def boot(u, v):
        return f'{x+c*u-s*v:.2f} {y+s*u+c*v:.2f}'

    outline = (f'M {hip-18} 253 C {hip-18} 266 {boot(-17,-12)} {boot(-17,0)} '
               f'C {boot(-17,10)} {boot(-13,14)} {boot(-2,14)} '
               f'C {boot(12,14)} {boot(18,11)} {boot(18,2)} '
               f'C {boot(18,-10)} {hip+18} 266 {hip+18} 253')
    d.path(outline, p['shadow'])
    d.path(f'M {boot(-13,-1)} C {boot(-6,1)} {boot(6,1)} {boot(13,-1)} '
           f'C {boot(14,8)} {boot(12,10)} {boot(0,10)} '
           f'C {boot(-12,10)} {boot(-13,9)} {boot(-13,-1)} Z',
           p['trim'] if near else p['trimshade'], None)


def run_cape(d, p, index):
    # The fold follows the shoulders one frame later, the hem two frames
    # later. Both offsets wrap around the same twelve-frame loop.
    fold = 194 + RUN[index-1][0][1] - d.dy
    tip = 200 + RUN[index-2][0][1] - d.dy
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


def front(kind, slot, pose, index):
    moving = pose == 'Move'
    p = PALETTES[kind]
    d = Drawing(pose, RUN[index][0] if moving else (0, 0))
    if slot == 'Skin':
        if moving:
            run_cape(d, p, index)
        else:
            d.path('M 115 181 C 92 190 93 231 76 254 C 69 270 59 283 53 289 C 74 302 96 296 115 281 C 131 263 140 216 128 185 Z',p['cape'])
            d.path('M 110 202 C 103 240 96 270 73 287 C 94 290 108 274 118 248 L 129 198 Z',p['fold'],None)
        d.path('M 110 175 C 92 171 81 180 81 193 L 81 253 C 81 268 90 272 111 271 L 121 249 L 121 189 Z',p['shadow'])
        d.path('M 86 190 C 87 181 99 180 109 183 L 109 195 L 86 198 Z',p['light'],None)
        # Full underlying bean: the helmet is independently drawable/removable.
        if moving:
            _, near, far = RUN[index]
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


# ClimbUp has 13 samples at 24 Hz. Canvas-space palms are independent
# from the shoulders. Opposite boots take the weight on each pull.
# (body offset, left palm, right palm, left boot lift, right boot lift)
CLIMB = (
    (( 0,  0), (58, 224), (218,  48),  0, 30),
    (( 2,  1), (56, 232), (216,  44),  0, 31),
    (( 4,  0), (54, 226), (218,  40),  0, 29),
    (( 6, -3), (54, 188), (233,  78),  1, 23),
    (( 5, -5), (58, 131), (257, 128),  5, 12),
    (( 2, -7), (79,  76), (262, 177), 26,  0),
    ((-2, -3), (98,  51), (261, 213), 31,  0),
    ((-4,  0), (101, 46), (260, 230), 30,  0),
    ((-6,  1), (99,  43), (259, 231), 29,  0),
    ((-7, -1), (88,  68), (260, 202), 24,  1),
    ((-6, -4), (59, 115), (257, 146), 13,  6),
    ((-4, -7), (54, 170), (241,  91),  0, 28),
    ((-2, -4), (55, 205), (226,  60),  0, 32),
)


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
        offset, left, right, lift_l, lift_r = (7, 37), (97, 101), (233, 101), 0, 0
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
        sway = CLIMB[index-2][0][0]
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
    d.hand(*left, p, height=60)
    d.hand(*right, p, True, height=60)
    return d.finish()


def zipline(kind, slot, index):
    p = PALETTES[kind]
    phase = index * math.tau / 12
    # Swing under the fixed palm. The knees and the trailing cloth each lag
    # the torso, so the boots can settle without moving the zipline grip.
    d = Drawing(angle=3.8 * math.sin(phase), pivot=(220, 55))
    if slot == 'Skin':
        tip = 196 + round(15 * math.sin(phase * 2 - 1.5))
        fold = 210 + round(11 * math.sin(phase * 2 - .6))
        d.path(f'M 110 163 C 81 160 64 {fold} 24 {tip} '
               f'C 34 {tip+15} 37 {tip+30} 26 {tip+48} '
               f'C 61 {tip+58} 88 {fold+37} 126 232 Z', p['cape'])
        d.path(f'M 101 195 C 74 {fold+7} 59 {tip+32} 39 {tip+16} '
               f'C 58 {tip+42} 67 {fold+13} 104 213 Z', p['fold'], None)
        d.path(f'M 108 210 C 89 {fold+10} 69 {tip+57} 32 {tip+45} '
               f'C 55 {tip+51} 98 {fold+35} 119 228 Z', p['fold'], None)
        d.path('M 99 165 C 79 164 65 174 68 191 L 80 234 C 85 249 104 244 118 234 Z', p['shadow'])
        d.path('M 75 183 C 78 175 90 173 101 173 L 102 184 L 74 193 Z', p['light'], None)
        # Far foot tucks upward ahead of the near foot.
        far = round(7 * math.sin(phase - .7))
        near = round(8 * math.sin(phase - 1.5))
        d.path(f'M 159 223 L 202 {205+far} C 220 {195+far} 248 {221+far} 229 {236+far} '
               f'L 184 258 L 153 248 Z', p['shadow'])
        d.path(f'M 206 {208+far} C 217 {201+far} 241 {220+far} 226 {232+far} '
               f'L 219 {235+far} L 203 {210+far} Z', p['trimshade'], None)
        d.path('M 96 175 C 82 151 94 127 123 122 C 152 116 172 136 179 162 L 201 227 C 210 260 175 277 143 265 C 120 256 108 222 96 175 Z', p['suit'])
        d.path(f'M 139 236 C 169 225 178 {246+near} 191 {245+near} L 215 {234+near} '
               f'C 236 {224+near} 248 {258+near} 230 {266+near} L 193 {282+near} '
               f'C 167 {291+near} 147 265 139 236', p['shadow'])
        d.path(f'M 210 {241+near} L 218 {238+near} C 232 {231+near} 242 {256+near} 227 {262+near} '
               f'L 222 {264+near} Z', p['trim'], None)
        d.path('M 118 223 L 195 204 L 199 216 L 123 235 Z', p['trim'], INK, 5)
        d.path('M 173 204 C 186 200 192 218 179 222 C 166 225 161 208 173 204 Z', p['trim'], INK, 5)
        d.hand(220, 55, p, True, height=52)
    elif slot == 'Hat':
        d.path('M 96 176 C 81 152 94 128 123 122 C 153 116 173 137 179 162 L 184 182 C 155 197 123 196 104 189 Z', p['suit'])
        d.path('M 105 143 C 117 128 144 126 160 141 C 139 135 123 138 108 150 Z', p['light'], None)
    else:
        glass = 'M 131 153 C 149 144 180 145 194 155 C 207 163 213 182 202 195 C 191 208 164 214 144 205 C 130 199 121 184 123 171 C 124 162 127 157 131 153 Z'
        d.path(glass, p['glass'])
        d.path('M 128 176 C 141 195 176 205 205 187 C 202 202 179 211 158 205 C 142 202 133 193 128 184 Z', p['glassdark'], None)
        d.path('M 137 156 C 149 151 175 152 187 159 C 194 165 186 169 179 167 L 140 167 C 132 166 130 161 137 156 Z', p['shine'], None)
        d.path(glass, None)
    return d.finish()


def render(kind,slot,pose,index):
    if pose in ('Climb','ClimbDown'): return rear(kind,slot,pose,index)
    if pose=='Zipline': return zipline(kind,slot,index)
    return front(kind,slot,pose,index)
