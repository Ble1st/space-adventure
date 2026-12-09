# Planet im Panorama verkleinern (Skalierung, ohne Zufall): Scheibe radial gestaucht, freigewordene Fläche mit Himmel aus einem
# planetenfreien Nachbarbereich (Längenversatz) gefüllt, weich in den Originalhimmel übergeblendet.
import sys, numpy as np
from PIL import Image
src, dst, u0, v0, rold, rnew = sys.argv[1], sys.argv[2], float(sys.argv[3]), float(sys.argv[4]), float(sys.argv[5]), float(sys.argv[6])
im = np.asarray(Image.open(src).convert('RGB')).astype(np.float32)
H, W, _ = im.shape
def d(u, v):
    lon = 2*np.pi*u; lat = np.pi*(0.5 - v)
    return np.stack([np.cos(lat)*np.sin(lon), np.sin(lat), np.cos(lat)*np.cos(lon)], -1)
def sample(S):
    lon = np.arctan2(S[...,0], S[...,2]); lat = np.arcsin(np.clip(S[...,1], -1, 1))
    su = (lon/(2*np.pi)) % 1.0 * W - 0.5; sv = (0.5 - lat/np.pi)*H - 0.5
    x0 = np.floor(su).astype(int); y0f = np.floor(sv); y0 = np.clip(y0f.astype(int), 0, H-1)
    fx = (su-x0)[...,None]; fy = (sv-y0f)[...,None]
    x1 = (x0+1) % W; x0 = x0 % W; y1 = np.clip(y0+1, 0, H-1)
    return im[y0,x0]*(1-fx)*(1-fy) + im[y0,x1]*fx*(1-fy) + im[y1,x0]*(1-fx)*fy + im[y1,x1]*fx*fy
c = d(np.array(u0), np.array(v0))
uu, vv = np.meshgrid((np.arange(W)+0.5)/W, (np.arange(H)+0.5)/H)
D = d(uu, vv)
cosT = np.clip((D*c).sum(-1), -1, 1); th = np.arccos(cosT)
Ro, Rn = np.radians(rold), np.radians(rnew)
t = D - cosT[...,None]*c; t = t/np.maximum(np.linalg.norm(t, axis=-1, keepdims=True), 1e-9)
ts = th*Ro/Rn
P = sample(np.cos(ts)[...,None]*c + np.sin(ts)[...,None]*t)          # gestauchte Scheibe
shift = float(sys.argv[7])*Ro if len(sys.argv) > 7 else 2.6*Ro    # Himmel neben dem Planeten (Längenversatz)
if len(sys.argv) > 8 and sys.argv[8] == 'up':   # Himmel ober-/unterhalb (Drehung um die Achse quer zur Planetenrichtung)
    ax = np.cross(c, np.array([0.0, 1.0, 0.0])); ax = ax/np.linalg.norm(ax)
    K = np.array([[0,-ax[2],ax[1]],[ax[2],0,-ax[0]],[-ax[1],ax[0],0]]); R = np.eye(3)+np.sin(shift)*K+(1-np.cos(shift))*(K@K)
    Dr = D @ R.T
else:
    Dr = np.stack([D[...,0]*np.cos(shift)+D[...,2]*np.sin(shift), D[...,1], -D[...,0]*np.sin(shift)+D[...,2]*np.cos(shift)], -1)
B = sample(Dr)
a, b = Ro*1.08, Ro*1.35
w = np.clip((th-a)/(b-a), 0, 1); w = w*w*(3-2*w)
bg = B*(1-w)[...,None] + im*w[...,None]
px = np.pi/H                                                         # Kante ein Bildpunkt weich
e = np.clip((th - Rn)/px + 0.5, 0, 1)[...,None]
out = P*(1-e) + bg*e
Image.fromarray(np.clip(out,0,255).astype(np.uint8)).save(dst, quality=88)
