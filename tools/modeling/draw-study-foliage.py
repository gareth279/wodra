"""Build deterministic cutout textures for radiata-like pine, tussock and fern."""
from pathlib import Path
from math import cos, sin, pi
from random import Random
from PIL import Image, ImageChops, ImageDraw

target = Path(__file__).resolve().parents[2] / "src/IndoorCycling.Game/Assets/World/VisualStudy"
rng = Random(695)
size = 640

def canvas():
    image = Image.new("RGBA", (size, size))
    return image, ImageDraw.Draw(image)

def tint(base, light):
    return tuple(int(max(0, min(255, c * light))) for c in base)

image, d = canvas()
# Branch whorls rise above a long, tapering trunk. Paint rear boughs first.
d.polygon([(304,636),(321,634),(331,14),(327,12)], fill=(97,76,56))
for tier in range(42):
    y = 480 - 11 * tier
    reach = (1-tier/46)**.65 * (226 + 22*sin(tier*.9))
    for angle in sorted([rng.uniform(0,2*pi) for _ in range(7)], key=sin):
        x = 319 + tier*.23
        dx, dy = cos(angle)*reach, sin(angle)*reach*.19
        d.line([(x,y-9),(x+dx*.54,y+14+dy*.5),(x+dx,y+dy)], fill=(76,69,48), width=3)
        for tuft in range(40):
            t = rng.uniform(.12,1)
            cx, cy = x+dx*t, y+dy*t+18*sin(pi*t)
            span = (1-t*.7)*(21+reach*.07)
            shade = rng.uniform(.72,1.22) + sin(angle)*.08 - (1-t)*.22
            for k in range(7):
                ox = rng.uniform(-span,span)
                oy = rng.uniform(-15,7)
                d.polygon([(cx+ox-5,cy+oy),(cx+ox+rng.uniform(-6,6),cy+oy-rng.uniform(5,18)),
                           (cx+ox+6,cy+oy+2)], fill=tint((74,96,62),shade+k*.014))
image.save(target/"pine.png")

image, d = canvas()
for blade in range(245):
    x=320+rng.gauss(0,54)
    reach=rng.uniform(-300,300)
    height=rng.uniform(145,570)*(1-abs(reach)/1150)
    pts=[(x+reach*t**1.45,635-height*t+abs(reach)*.45*t*t) for t in (0,.3,.6,.84,1)]
    d.polygon(pts+[(a+10*(1-i/4),b) for i,(a,b) in reversed(list(enumerate(pts)))],
              fill=tint((132,141,82),rng.uniform(.5,1.35)))
image.save(target/"tussock.png")

# One pinna or needle spray per UV island. Arch these in 3D to carry highlights
# and self-shadow from different directions at riding distance.
rng = Random(69517)
for species in ("bough","frond"):
    image,d=canvas()
    woody=species=="bough"
    for i in range(105):
        t=i/104
        cx=320+14*sin(t*7)
        y=630-613*t
        span=(sin(pi*t)**.74)*(239 if woody else 285)
        d.line([(cx,y+6),(cx+1,y-4)],fill=(91,79,48),width=max(2,int(7*(1-t))))
        if i%3 and not woody: continue
        for side in (-1,1):
            tipx=cx+span*side*rng.uniform(.83,1.0)
            tipy=y-28-span*.31
            d.polygon([(cx,y),(cx+side*span*.42,y-8),(tipx,tipy),
                       (cx+side*span*.34,y-21)],fill=tint((71,96,57),rng.uniform(.72,1.05)))
            for j in range(2,26):
                u=j/26
                bx=cx+(tipx-cx)*u
                by=y+(tipy-y)*u
                length=(1-u)**.62*(27 if woody else 20)+3
                for angle in (-1,1):
                    d.polygon([(bx,by+2),(bx+side*(length+2),by+angle*length*.68-7),
                               (bx+side*5,by-3)],fill=tint((69,91,52) if woody else (85,115,65),rng.uniform(.69,1.16)))
    image.save(target/(species+".png"))

# Low, full garden hedge. Use the leafy middle of the CC0 crown, leaving its trunk out.
tree = Image.open(target/"broadleaf.png").convert("RGBA")
leafy = tree.crop((163,90,473,356))
hedge = Image.new("RGBA",(512,256))
for y in range(190,-81,-42):
    for x in range(-60,540,70):
        cluster=leafy.resize((rng.randint(112,155),rng.randint(99,127)),Image.Resampling.LANCZOS)
        if rng.random()<.5: cluster=cluster.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
        if y < -20: continue
        hedge.alpha_composite(cluster,(x+rng.randint(-10,10),y+rng.randint(-8,8)))
# Retain individual leaf clusters at the top and both ends of the cutout.
outline = Image.new("L", hedge.size)
d = ImageDraw.Draw(outline)
for x in range(39,477,8):
    radius = rng.randint(22,35)
    top = 13 + int(7*cos(x*.043)) + rng.randint(-5,6)
    d.ellipse((x-radius,top,x+radius,top+2*radius),fill=255)
    d.rectangle((x-radius,top+radius,x+radius,255),fill=255)
hedge.putalpha(ImageChops.multiply(hedge.getchannel("A"),outline))
hedge.save(target/"hedge.png")
