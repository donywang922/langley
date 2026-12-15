"""Small, repeatable textures for the room and a shared furniture atlas."""

from pathlib import Path
import struct
import zlib

import numpy as np

BED_BAND_ROWS = (0, 103, 205, 307, 410, 512)


def png(path, rgb):
    pixels = np.uint8(np.clip(rgb, 0, 255))
    height, width = pixels.shape[:2]

    def chunk(tag, data):
        return struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data))

    rows = b''.join(b'\x00' + row.tobytes() for row in pixels)
    path.write_bytes(b'\x89PNG\r\n\x1a\n' +
                     chunk(b'IHDR', struct.pack('>2I5B', width, height, 8, 2, 0, 0, 0)) +
                     chunk(b'IDAT', zlib.compress(rows, 9)) + chunk(b'IEND', b''))


def coords(width, height):
    return np.meshgrid(np.arange(width) / width, np.arange(height) / height)


def color(rgb, detail):
    return np.array(rgb, dtype=float) + detail[..., None]


def wood(x, y, rgb, joined, knots, rng):
    wave = np.sin(2 * np.pi * (7 * y + .13 * np.sin(2 * np.pi * x)))
    grain = y + .011 * wave + .008 * np.sin(2 * np.pi * (2 * x + 3 * y))
    detail = 7 * np.sin(2 * np.pi * grain * 27) + 4 * np.sin(2 * np.pi * grain * 69)
    for index, (cx, cy, strength) in enumerate(knots):
        radius = np.hypot((x - cx) * 4.6, (y - cy) * 12)
        detail += strength * (-.75 + .40 * np.cos(radius * 34 + index)) * np.exp(-radius * radius * 2)
    if joined:
        detail += np.take([3, -5, 5, -2, 4, -3, 3], (y * 7).astype(int))
        detail -= 9 * (np.mod(y * 7, 1) < .017)
    return color(rgb, detail + rng.normal(0, 1.8, x.shape))


def bed_textures(folder):
    rng = np.random.default_rng(20992)
    pine = np.empty((512, 1024, 3))
    knots = (
        ((.24,.38,.16),(.49,.77,.14)),
        ((.18,.61,.086),(.55,.20,.13)),
        ((.75,.31,.107),),
        ((.40,.47,.16),(.84,.80,.068)),
    )
    for band, (start, end) in enumerate(zip(BED_BAND_ROWS, BED_BAND_ROWS[1:])):
        x, y = coords(1024, end-start)
        grain = y + .086*np.sin(2*np.pi*(1.07*x + .22*y + .16*band))
        grain += .018*np.sin(2*np.pi*(2.8*x + .57*y))
        if band == 4:
            grain = np.hypot((x - .69)*1.06, (y+.19)*.88)
        phase = 2*np.pi*(15*grain + .31*np.sin(2*np.pi*grain*3.1))
        latewood = np.cos(phase)
        detail = 6*latewood - 33*np.maximum(0, latewood)**7
        detail += 5*np.sin(2*np.pi*41*grain) + 3*np.sin(2*np.pi*67*grain)
        if band < 4:
            joint = x + .019*(1-np.abs(np.mod(y*8.5,1)*2-1))
            detail += np.where(joint > .77-.071*band, 13, 0) - np.where(joint > .36+.049*band, 16, 0)
            for cx, cy, extent in knots[band]:
                dx,dy = x-cx,y-cy
                distortion = .10*np.sin(23*dx) + .065*np.sin(44*dx+cy*8) + .036*np.sin(9*y+56*dx)
                distance = np.hypot(.40*np.tanh(7*dx),.76*(dy-distortion))
                phase = 2*np.pi*(distance*9.5 + .14*np.sin(distance*31 + 22*dx))
                rings = np.cos(phase)
                knot = 9*rings - 59*np.maximum(0,rings)**6 - 10 - 21*np.exp(-distance*distance*64)
                mask = np.exp(-(dx/extent)**4-(dy/.59)**4)
                detail = detail*(1-.90*mask) + knot*mask
        pine[start:end] = color((198-band*2, 162-band*3, 109-band*3), detail + rng.normal(0,1.05,x.shape))
    png(folder / 'BedPine.png', pine)

    x,y = coords(256,256)
    col,row = (x*8).astype(int),(y*8).astype(int)
    dark_check = (col+row)%2 == 0
    stripes = np.mod((x+y*np.where(row%2==0,1,-1))*65,1)
    yarn = 2.2*np.cos(2*np.pi*96*x) + 1.7*np.cos(2*np.pi*112*y)
    weave = np.where(dark_check, -9 - 36*(stripes < .44), -3*(stripes < .27))
    png(folder / 'BedSheet.png', color((211,209,201), weave + yarn + rng.normal(0,1.45,x.shape)))


def resample(surface, width, height):
    """Average downsampled pixels and interpolate upsampled pixels."""
    for axis, size in enumerate((height, width)):
        rows = np.moveaxis(surface, axis, 0)
        count = len(rows)
        if count > size:
            bounds = np.linspace(0, count, size+1)
            indices = bounds.astype(int)
            total = np.concatenate((np.zeros_like(rows[:1]), np.cumsum(rows, axis=0)))
            partial = (bounds-indices)[:, None, None] * rows[np.minimum(indices,count-1)]
            rows = np.diff(total[indices]+partial, axis=0) * (size/count)
        elif count < size:
            positions = np.clip((np.arange(size)+.5)*count/size-.5, 0, count-1)
            indices = positions.astype(int)
            blend = (positions-indices)[:, None, None]
            rows = rows[indices]*(1-blend) + rows[np.minimum(indices+1,count-1)]*blend
        surface = np.moveaxis(rows, 0, axis)
    return surface


def wood_crop(image, left, right, top=.025, bottom=.975):
    height, width = image.shape[:2]
    strip = image[round(top*height):round(bottom*height), round(left*width):round(right*width)]
    return np.rot90(strip)


def apply_reference_textures(folder, references, read_image):
    """Place the supplied surfaces in the existing atlases without changing the UV layout."""
    def supplied(key):
        return read_image(references / '参考图片' / '17_材质贴图参考' / f'Gemini_Generated_Image_{key}.jpeg')

    jointed = supplied('g29r3cg29r3cg29r')
    hickory = supplied('vbdh8avbdh8avbdh')
    knotty = supplied('2f3xcf2f3xcf2f3x')
    printed = supplied('9lp2nc9lp2nc9lp2')
    atlas_path = folder / 'JoineryAtlas.png'
    bed_path = folder / 'BedPine.png'
    atlas = read_image(atlas_path)
    bed = read_image(bed_path)

    # Keep Tile 0 (IKEA LAGKAPTEN white desk/cabinet/trim) a clean bright white,
    # clearly one step softer than the ultra-bright cool-white matte PLA feet (Tile 12).
    white_tile = atlas[0:256, 0:256]
    white_tile = np.array((230, 230, 224)) + (white_tile - white_tile.mean(axis=(0, 1)))
    atlas[0:256, 0:256] = np.clip(white_tile, 0, 255)

    # Keep Tile 7 (white vinyl blinds) clean neutral bright white.
    blinds_tile = atlas[256:512, 768:1024]
    blinds_tile = np.array((242, 243, 241)) + (blinds_tile - blinds_tile.mean(axis=(0, 1)))
    atlas[256:512, 768:1024] = np.clip(blinds_tile, 0, 255)

    # Tile 13 (row 3, col 1): IKEA LAGKAPTEN white PVC edge-banding hairline seam & worn chips.
    # Packed as 4 horizontal bands (b in [0..0.25], [0.25..0.5], [0.5..0.75], [0.75..1.0]) so
    # the 1.41 m front edge uses 3 unique 0.47 m segments (~2 mm/px) + 1 clean unworn band for
    # the left/right/back edges. Inside each band, t=0..0.16 is the 1 mm micro-chamfer,
    # t=0.24 is the hairline laminate seam (~2 mm from edge), and t=0.24..1.0 is top laminate.
    edge_rng = np.random.default_rng(8411)
    inner_sz = 232
    tile13 = np.empty((inner_sz, inner_sz, 3), dtype=float)
    tile13[:] = (230.0, 230.0, 224.0)
    tile13 += edge_rng.normal(0.0, 0.55, (inner_sz, inner_sz, 1))

    # Per-band chip definitions: (u_center, u_half_len, depth_in_t, darkness)
    band_chips = (
        # Band 0: left front section near bed (subtle light wear)
        ((0.28, 0.011, 0.065, 0.72), (0.74, 0.014, 0.080, 0.78)),
        # Band 1: center keyboard / wrist-rest zone (matching real edge wear photo)
        ((0.11, 0.012, 0.075, 0.80), (0.24, 0.009, 0.055, 0.68),
         (0.41, 0.019, 0.110, 0.92), (0.63, 0.025, 0.125, 0.96),
         (0.84, 0.014, 0.085, 0.82)),
        # Band 2: right front section near mouse / PC
        ((0.22, 0.013, 0.070, 0.74), (0.66, 0.010, 0.060, 0.70)),
        # Band 3: side & back edges (clean factory hairline seam, no chips)
        (),
    )
    uu = np.linspace(0.0, 1.0, inner_sz)[None, :]
    for band_idx, chips in enumerate(band_chips):
        b_lo = band_idx * 0.25 + 0.03
        b_hi = (band_idx + 1) * 0.25 - 0.03
        # Image row 0 is b=1.0 (top), row inner_sz-1 is b=0.0 (bottom)
        iy_all = np.arange(inner_sz)[:, None]
        b_coord = 1.0 - iy_all / (inner_sz - 1.0)
        t = (b_coord - b_lo) / (b_hi - b_lo)
        in_band = (t >= 0.0) & (t <= 1.0)

        # Slightly brighter/cooler PVC edge-banding strip (t < 0.24)
        pvc_mask = in_band & (t < 0.24)
        tile13 = np.where(pvc_mask[..., None], tile13 + np.array((2.5, 2.5, 3.0)), tile13)

        # Subtle continuous hairline glue seam at t = 0.24 (~0.4 mm wide)
        wobble = 0.004 * np.sin(2 * np.pi * (3.0 * uu + 0.31 * band_idx))
        dist_seam = np.abs(t - (0.24 + wobble))
        seam_var = 0.78 + 0.22 * np.sin(2 * np.pi * (7.0 * uu + 0.17 * band_idx))
        seam_strength = np.exp(-0.5 * (dist_seam / 0.019) ** 2) * in_band * seam_var
        seam_tint = np.array((184.0, 182.0, 174.0))
        tile13 = tile13 * (1.0 - 0.75 * seam_strength[..., None]) + seam_tint * (0.75 * seam_strength[..., None])

        # Irregular worn laminate chips right along the seam (extending slightly onto top face)
        for uc, uh, depth_t, strength in chips:
            du = (uu - uc) / uh
            in_u = np.abs(du) < 1.0
            # Asymmetric jagged chip silhouette along the seam
            profile = np.clip(1.0 - du * du, 0.0, 1.0) ** 0.7
            jagged = 0.72 + 0.28 * np.sin(19.0 * du + uc * 37.0)
            chip_depth = depth_t * profile * jagged
            dt = t - (0.232 + wobble)
            inside_chip = in_band & in_u & (dt >= -0.016) & (dt <= chip_depth)
            # Soft anti-aliased edge at the chip boundary + crisp dark shadow rim + fibreboard core
            rim = np.exp(-0.5 * (np.minimum(np.abs(dt + 0.012), np.abs(dt - chip_depth)) / 0.014) ** 2)
            core = np.clip((dt + 0.016) / np.maximum(1e-4, chip_depth + 0.016), 0.0, 1.0)
            chip_rgb = (np.array((156.0, 148.0, 136.0)) * (1.0 - 0.45 * rim[..., None]) +
                        np.array((98.0, 93.0, 86.0)) * (0.45 * rim[..., None]))
            alpha = (inside_chip.astype(float) * strength * np.clip(profile * 2.2, 0.0, 1.0)
                     * (1.0 - 0.22 * core))[..., None]
            tile13 = tile13 * (1.0 - alpha) + chip_rgb * alpha

    tile13_padded = np.pad(np.clip(tile13, 0, 255), ((12, 12), (12, 12), (0, 0)), mode='edge')
    atlas[768:1024, 256:512] = tile13_padded

    # Keep Wall.png and Ceiling.png clean neutral white/light-grey drywall & popcorn ceiling.
    for tex_name, target_rgb in (('Wall.png', (226, 227, 225)), ('Ceiling.png', (236, 237, 235))):
        tex_path = folder / tex_name
        if tex_path.exists():
            surf = read_image(tex_path)
            surf = np.array(target_rgb) + (surf - surf.mean(axis=(0, 1)))
            png(tex_path, surf)

    # Use the layer lines as a subtle surface detail on the white matte PLA printed feet.
    layers = printed[32:2016,224:1824]
    layers = np.array((253,254,255)) + .15*(layers-layers.mean(axis=(0,1)))

    # Columbia Forest Hickory riser board: pale, muted ashy-taupe light hickory
    # (calibrated directly against real desk close-ups; no reddish-orange cast).
    hick = wood_crop(hickory,.17,.40)
    hick_dev = hick - hick.mean(axis=(0,1))
    hick_gray = (hick_dev @ np.array((.299,.587,.114)))[..., None]
    hick = np.array((206,182,152)) + .48*(.45*hick_dev + .55*hick_gray)

    # Alexandria Moulding knotty pine sewing desk: pale natural unfinished pine.
    pine = wood_crop(knotty,.09,.52,.04,.98)
    pine_dev = pine - pine.mean(axis=(0,1))
    pine_gray = (pine_dev @ np.array((.299,.587,.114)))[..., None]
    pine = np.array((205,178,139)) + .62*(.65*pine_dev + .35*pine_gray)

    for index, surface in ((1,hick),
                           (2,pine),
                           (12,layers)):
        row, col = divmod(index,4)
        inner = resample(surface,232,232)
        tile = np.pad(inner,((12,12),(12,12),(0,0)),mode='edge')
        atlas[row*256:(row+1)*256,col*256:(col+1)*256] = np.clip(tile, 0, 255)

    # Each band is one long board. The bed UVs reserve the fifth band for end grain.
    # IKEA TARVA unfinished pine: natural pale pine matching real headboard photos.
    boards = (wood_crop(jointed,.060,.107), wood_crop(jointed,.171,.218),
              wood_crop(jointed,.393,.441), wood_crop(jointed,.616,.664))
    for index, board in enumerate(boards):
        start, end = BED_BAND_ROWS[index:index+2]
        resampled = resample(board,1024,end-start)
        dev = resampled - resampled.mean(axis=(0,1))
        dev_gray = (dev @ np.array((.299,.587,.114)))[..., None]
        bed[start:end] = np.clip(np.array((190,161,122)) + .82*(.72*dev + .28*dev_gray), 0, 255)
    # Keep end-grain band (band 4) matched to the calibrated TARVA pine tone.
    end_band = bed[BED_BAND_ROWS[4]:BED_BAND_ROWS[5]]
    end_dev = end_band - end_band.mean(axis=(0,1))
    bed[BED_BAND_ROWS[4]:BED_BAND_ROWS[5]] = np.clip(np.array((182,153,115)) + .85*end_dev, 0, 255)

    png(atlas_path, atlas)
    png(bed_path, bed)
    surface_photos(folder, references, read_image)


def periodic_surface(image):
    """Remove the slow correction required to make opposite edges meet."""
    height,width = image.shape[:2]
    boundary = np.zeros_like(image)
    boundary[0] = image[-1]-image[0]
    boundary[-1] = -boundary[0]
    delta = image[:,-1]-image[:,0]
    boundary[:,0] += delta
    boundary[:,-1] -= delta
    laplace = 2*(np.cos(2*np.pi*np.arange(height)/height)[:,None] +
                 np.cos(2*np.pi*np.arange(width)/width)[None,:] - 2)
    laplace[0,0] = 1
    correction = np.fft.fft2(boundary,axes=(0,1))/laplace[...,None]
    return image - np.fft.ifft2(correction,axes=(0,1)).real


def blur_periodic(height, radius):
    y = np.fft.fftfreq(height.shape[0])[:,None]
    x = np.fft.rfftfreq(height.shape[1])[None,:]
    smooth = np.exp(-2*np.pi**2*radius**2*(x*x+y*y))
    return np.fft.irfft2(np.fft.rfft2(height)*smooth, s=height.shape, axes=(0,1))


def normal_texture(path, relief, strength):
    dx = np.roll(relief,-1,axis=1)-np.roll(relief,1,axis=1)
    dy = np.roll(relief,-1,axis=0)-np.roll(relief,1,axis=0)
    normal = np.stack((-dx*strength,dy*strength,np.ones_like(dx)),axis=-1)
    normal /= np.linalg.norm(normal,axis=-1,keepdims=True)
    png(path,128 + 127*normal)


def bed_sheet_surfaces(folder, supplied):
    clean = periodic_surface(supplied)
    src_h, src_w = clean.shape[:2]
    size = 512
    u, v = coords(size, size)
    # The source print is rotated 45 deg with fundamental frequency (±6, ±6).
    # Sampling along the rotated lattice extracts an exact periodic 2x2 check tile.
    xs = ((.25 + (u + v) / 6.0) % 1.0) * src_w
    ys = ((.25 + (v - u) / 6.0) % 1.0) * src_h
    x0 = np.floor(xs).astype(int) % src_w
    y0 = np.floor(ys).astype(int) % src_h
    x1 = (x0 + 1) % src_w
    y1 = (y0 + 1) % src_h
    fx = (xs - np.floor(xs))[..., None]
    fy = (ys - np.floor(ys))[..., None]
    tile = (clean[y0, x0] * (1 - fx) * (1 - fy) +
            clean[y0, x1] * fx * (1 - fy) +
            clean[y1, x0] * (1 - fx) * fy +
            clean[y1, x1] * fx * fy)

    dev = tile - tile.mean(axis=(0, 1))
    dev_gray = (dev @ np.array((.299, .587, .114)))[..., None]
    dev_neutral = .35 * dev + .65 * dev_gray
    sheet = np.array((232.0, 232.0, 228.0)) + .56 * dev_neutral
    png(folder / 'BedSheet.png', sheet)

    # Subtle woven cotton micro-relief aligned with the 2x2 (8 cm) tile.
    wu, wv = coords(256, 256)
    weave = .65 * np.cos(2 * np.pi * 32 * wu) * np.cos(2 * np.pi * 32 * wv)
    weave += .35 * np.sin(2 * np.pi * (32 * wu - 32 * wv))
    normal_texture(folder / 'BedSheetNormal.png', weave, .08)

    # Seamless multi-scale cotton crease detail normal (tiled at ~0.65 m in Unity).
    rng = np.random.default_rng(7712)
    xx, yy = coords(size, size)
    height = np.zeros((size, size), dtype=float)
    layers = (
        (26, (.11, .24), (.014, .028), (.55, 1.05)),
        (60, (.045, .115), (.007, .014), (.25, .52)),
        (10, (.18, .30), (.050, .085), (.40, .75)),
    )
    for count, len_range, wid_range, amp_range in layers:
        for _ in range(count):
            cx, cy = rng.uniform(0, 1), rng.uniform(0, 1)
            ang = rng.uniform(0, np.pi)
            length = rng.uniform(*len_range)
            width = rng.uniform(*wid_range)
            amp = rng.uniform(*amp_range) * rng.choice((-1.0, 1.0))
            bend = rng.uniform(-.16, .16)
            ca, sa = np.cos(ang), np.sin(ang)
            fold = np.zeros((size, size), dtype=float)
            for ox in (-1.0, 0.0, 1.0):
                for oy in (-1.0, 0.0, 1.0):
                    dx = xx - cx + ox
                    dy = yy - cy + oy
                    u_c = dx * ca + dy * sa
                    v_c = -dx * sa + dy * ca + bend * (u_c * u_c) / max(length, .05)
                    fold += np.exp(-np.sqrt((v_c / width) ** 2 + .35)) * np.exp(-.5 * (u_c / length) ** 2)
            height += amp * fold

    # Gentle low-frequency periodic warp so creases read as organic washed cotton.
    ky = np.fft.fftfreq(size)[:, None] * size
    kx = np.fft.fftfreq(size)[None, :] * size
    band = np.exp(-.5 * ((np.hypot(kx, ky) - 4.0) / 2.0) ** 2) * (np.hypot(kx, ky) > .5)
    wx = np.fft.ifft2(np.fft.fft2(rng.normal(0, 1, (size, size))) * band).real
    wy = np.fft.ifft2(np.fft.fft2(rng.normal(0, 1, (size, size))) * band).real
    wx /= (wx.std() + 1e-8)
    wy /= (wy.std() + 1e-8)
    py_idx, px_idx = np.meshgrid(np.arange(size), np.arange(size), indexing='ij')
    sx = (px_idx + wx * 4.5) % size
    sy = (py_idx + wy * 4.5) % size
    ix0, iy0 = np.floor(sx).astype(int) % size, np.floor(sy).astype(int) % size
    ix1, iy1 = (ix0 + 1) % size, (iy0 + 1) % size
    afx, afy = sx - np.floor(sx), sy - np.floor(sy)
    height = (height[iy0, ix0] * (1 - afx) * (1 - afy) + height[iy0, ix1] * afx * (1 - afy) +
              height[iy1, ix0] * (1 - afx) * afy + height[iy1, ix1] * afx * afy)
    height = (height - height.mean()) / (height.std() + 1e-8)
    height = blur_periodic(height, 1.0)
    normal_texture(folder / 'BedSheetCreaseNormal.png', height, 2.2)


def surface_photos(folder, references, read_image):
    supplied = read_image(references/'参考图片'/'17_材质贴图参考'/'Gemini_Generated_Image_gfwm6xgfwm6xgfwm.jpeg')
    bed_sheet_surfaces(folder, supplied)

    photo = read_image(references/'参考图片'/'16_房间细节'/'地毯俯拍.jpg')
    tile = periodic_surface(resample(photo[38:906,182:1050],512,512))
    gray = tile @ np.array((.2126,.7152,.0722))
    detail = gray-blur_periodic(gray,22)
    carpet = np.array((156,149,134)) + np.clip(detail,-43,38)[...,None]*.64
    png(folder/'Carpet.png',carpet)
    tufts = blur_periodic(np.clip(detail,-28,27),.85)
    normal_texture(folder/'CarpetNormal.png',tufts,.095)
    lo, hi = np.percentile(tufts, (2, 98))
    carpet_h = np.clip((tufts - lo) / max(1e-5, hi - lo), 0.0, 1.0) ** 0.85
    png(folder/'CarpetHeight.png', np.repeat((carpet_h * 255.0)[..., None], 3, axis=-1))

    wall = read_image(folder/'Wall.png').mean(axis=-1)
    normal_texture(folder/'WallNormal.png',blur_periodic(wall,.62),.11)


def generate(folder):
    folder = Path(folder)
    folder.mkdir(parents=True, exist_ok=True)
    rng = np.random.default_rng(20261211)
    x, y = coords(256, 256)
    grain = rng.normal(0, 1, x.shape)
    carpet = grain * 9 + np.roll(grain, 1, axis=0) * 3 + np.roll(grain, -1, axis=1) * 3
    carpet += 2.1 * np.sin(2 * np.pi * (13 * x + 17 * y))
    png(folder / 'Carpet.png', color((153, 149, 139), carpet))

    plaster = np.abs(grain) * 3 - 2 + np.roll(grain, 1, axis=0) * 2
    popcorn = plaster + 11 * (np.roll(grain, 1, axis=1) * .45 + grain * .30 + np.roll(grain, 1, axis=0) * .25)
    popcorn += 7 * np.maximum(0, np.sin(2 * np.pi * 41 * x) * np.sin(2 * np.pi * 47 * y))
    png(folder / 'Wall.png', color((226, 227, 225), plaster * .55))
    png(folder / 'Ceiling.png', color((236, 237, 235), popcorn))

    atlas = np.empty((1024, 1024, 3))
    tiles = [
        color((230, 230, 224), plaster * .15),
        wood(x, y, (206, 182, 152), False, [(.37, .64, 25)], rng),
        wood(x, y, (205, 178, 139), True, [(.16, .29, 31), (.71, .75, 38), (.89, .45, 24)], rng),
        wood(x, y, (178, 132, 80), False, [(.7, .62, 31)], rng),
        color((158, 158, 156), grain * 1.2),
        color((86, 84, 82), grain * .5),
        color((206, 207, 204), grain * 1.2 + 1.1 * np.sin(2 * np.pi * (42*x + 47*y))),
        color((242, 243, 241), grain * .42),
        color((196, 197, 196), 2.4 * np.sin(2 * np.pi * y * 22)),
        color((221, 226, 239), grain * .28),
        color((112, 128, 121), grain * .40),
        color((206, 207, 204), grain * .50),
    ]
    for index in range(16):
        row, col = divmod(index, 4)
        tile = tiles[index] if index < len(tiles) else tiles[0]
        # Sample inside a padded tile, including after trilinear downsampling.
        tile = np.pad(tile[12:-12, 12:-12], ((12, 12), (12, 12), (0, 0)), mode='edge')
        atlas[row*256:(row+1)*256, col*256:(col+1)*256] = tile
    png(folder / 'JoineryAtlas.png', atlas)

    x, y = coords(512, 256)
    u, v = (x - .47) * 1.8, (y + .038) * 1.03
    radius = np.hypot(u, v)
    a = np.arctan2(v, u)
    spikes = 1 - np.abs(np.mod(a * 12 / np.pi, 1) * 2 - 1)
    mat = np.full((256, 512, 3), (164, 183, 179), dtype=float)
    mat[radius < .33 + .175*spikes] = (36, 39, 48)
    mat[radius < .327 + .145*spikes] = (223, 187, 121)
    mat[radius < .31 + .096*spikes] = (157, 65, 55)
    mat[radius < .277] = (218, 207, 169)
    mat[radius < .258] = (53, 72, 84)
    mat[radius < .224 + .022*spikes] = (131, 161, 158)
    mat[radius < .148 + .018*spikes] = (168, 83, 63)
    mat[radius < .107] = (220, 191, 120)
    edge = np.minimum.reduce([x * 2, (1-x)*2, y, 1-y])
    mat[edge < .052] = (40, 44, 53)
    diamonds = np.abs(np.mod(x * 20, 1) * 2 - 1)*.027 + np.abs(edge-.028)
    mat[(edge < .052) & (diamonds < .016)] = (179, 74, 66)
    png(folder / 'EntryMat.png', mat + rng.normal(0, 3, x.shape)[..., None])
    bed_textures(folder)
