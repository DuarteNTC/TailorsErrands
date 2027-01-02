"""
Cuts the design of the window, design/window.png, into what the plugin draws: page.png, parts.png and parts.json in TailorsErrands/Data.

    pip install numpy opencv-python
    python tools/make_art.py

The design shows the window with six looks, in front of a library. page.png is the window without the library and without everything that changes: texts,
cards, search box. It also gets a second medal, made of the first one and of the scissors on the page, and a small one for the settings. parts.png has the cards without photo and texts,
the lit up buttons, the marks, the right side of the page for the atelier, and so on. parts.json says for each part where it is in parts.png, its size,
and where it belongs in the design, or 0, 0 if it has no fixed place.
All places in here were measured in the design. Colours are in the order of OpenCV: blue, green, red.
"""
import json
from pathlib import Path

import cv2
import numpy as np

ROOT = Path(__file__).resolve().parent.parent
DATA = ROOT / 'TailorsErrands' / 'Data'
WINDOW = 24, 5, 1468, 1009  # x, y, width, height. The same as in Art.cs.

DESIGN = cv2.imread(str(ROOT / 'design' / 'window.png')).astype(np.float32)
H, W = DESIGN.shape[:2]
GREY = DESIGN.mean(axis=2)

# For each card: where its part ends (in the middle of the gaps), its photo, a box around its progress bar, and its pin. x0, y0, x1, y1.
CARDS = [(234, 311, 501, 599), (501, 311, 771, 599), (771, 311, 1037, 599), (234, 599, 501, 918), (501, 599, 771, 918), (771, 599, 1037, 918)]
PHOTOS = [(255, 333, 476, 506), (524, 335, 745, 507), (795, 335, 1013, 508), (255, 617, 477, 808), (528, 618, 746, 808), (796, 617, 1018, 808)]
BARS = [(250, 566, 484, 590), (522, 566, 752, 590), (792, 566, 1022, 590), (252, 878, 484, 902), (524, 878, 754, 902), (794, 878, 1024, 902)]
MEDAL = 148.5, 298.5, 64  # the one with the hanger: its middle and how far its ink goes
MEDAL_BELOW, TAG_BELOW = 143, 92  # how far the second medal is below the first, and the tag below its place in the design
SETTINGS = 148.5, 729, 45  # the small one, between the tag and the knot of the rope
PINS = [(356, 324.5), (632, 326), (901, 325.5), (362, 610), (634, 611), (906.5, 610.5)]
INK = np.float32([26, 21, 38])  # around everything

# The atelier needs room for the pieces to choose from. From here to the right it has a page of its own, without the drawings and the words.
SIDE = 966
SMALLER = .38  # the raccoon in the corner there
SMALL_CORNER = 1489, 990  # where the right and the lower end of the small raccoon are

parts = {}  # name: picture with alpha, x, y


# --- tools

def cut(picture, x0, y0, x1, y1):
    return picture[y0:y1, x0:x1].copy()


def blur(picture, much):
    return cv2.GaussianBlur(picture, (0, 0), much)


def square(side):
    return np.ones((side, side), np.uint8)


def cross():
    return cv2.getStructuringElement(cv2.MORPH_CROSS, (3, 3))


def mix(a, b, share):
    """b where share is 1, a where it is 0"""
    share = share if share.ndim == 3 else share[..., None]
    return a * (1 - share) + b * share


def ramp(value, start, end):
    """0 up to the start, 1 from the end on, and rising in between."""
    return np.clip((value - start) / (end - start), 0, 1).astype(np.float32)


def soft_box(w, h, margin, softness):
    box = np.zeros((h, w), np.float32)
    box[margin:h - margin, margin:w - margin] = 1
    return blur(box, softness)


def round_box(w, h, x0, y0, x1, y1, radius, fine=8):
    box = np.zeros((h * fine, w * fine), np.uint8)
    a, b, c, d = (int(round(v * fine)) for v in (x0, y0, x1, y1))
    r = int(radius * fine)
    cv2.rectangle(box, (a + r, b), (c - r, d), 255, -1)
    cv2.rectangle(box, (a, b + r), (c, d - r), 255, -1)
    for corner in ((a + r, b + r), (c - r, b + r), (a + r, d - r), (c - r, d - r)):
        cv2.circle(box, corner, r, 255, -1)
    return cv2.resize(box, (w, h), interpolation=cv2.INTER_AREA).astype(np.float32) / 255


def grain(sample, w, h, coarsest=7):
    """Noise that looks like the paper in the sample: the same frequencies in another order."""
    sample = sample - blur(sample, coarsest)
    sample -= sample.mean(axis=(0, 1))
    rows, columns = sample.shape[:2]
    window = np.outer(np.hanning(rows + 2)[1:-1], np.hanning(columns + 2)[1:-1])[..., None]
    padded = np.zeros((h, w, 3))
    padded[:rows, :columns] = sample * window / np.sqrt((window ** 2).mean())
    noise = np.fft.fft2(np.random.default_rng(7).standard_normal((h, w)))
    return np.stack([np.fft.ifft2(np.fft.fft2(padded[..., i]) * noise).real for i in range(3)], axis=2).astype(np.float32) / np.sqrt(rows * columns)


def fill(picture, known, softness):
    """Colours that run smoothly from the known pixels into all others."""
    share = known.astype(np.float32)
    weight = blur(share, softness)
    base = blur(picture * share[..., None], softness) / np.maximum(weight, 1e-6)[..., None]
    b = (weight > .25).astype(np.float32)
    a = base * b[..., None]
    finer = []
    while min(b.shape) > 4:
        finer.append((a, b))
        a, b = cv2.pyrDown(a), cv2.pyrDown(b)
    result = np.where(b[..., None] > .02, a / np.maximum(b, .02)[..., None], a.sum(axis=(0, 1)) / b.sum()).astype(np.float32)
    for a, b in reversed(finer):
        larger = cv2.pyrUp(result, dstsize=(b.shape[1], b.shape[0]))
        result = mix(larger, np.where(b[..., None] > 1e-3, a / np.maximum(b, 1e-3)[..., None], 0), np.clip(b, 0, 1))
    return blur(result, softness)


def regions(mask, connectivity=8):
    """A number for each pixel, and the number of pixels for each number. 0 is what is not in the mask."""
    _, label, stats, _ = cv2.connectedComponentsWithStats(mask.astype(np.uint8), connectivity=connectivity)
    return label, stats[:, cv2.CC_STAT_AREA]


def without_small(mask, smallest, connectivity=8):
    label, area = regions(mask, connectivity)
    area[0] = 0
    return (area >= smallest)[label]


def add(name, picture, alpha, x=0, y=0):
    parts[name] = np.dstack([np.clip(picture, 0, 255), np.clip(alpha, 0, 1) * 255]).round().astype(np.uint8), x, y


PAPER = cut(DESIGN, 700, 214, 1000, 254)  # empty paper
PAPER_GRAIN = grain(PAPER, W, H)


# --- the window without the library

def outline():
    """How solid the window is in each pixel, and its colours without what shines through at the edge."""
    # The library is blurred, the window is not.
    mean = cv2.blur(DESIGN, (5, 5))
    detail = np.sqrt(np.maximum(cv2.blur(DESIGN * DESIGN, (5, 5)) - mean * mean, 0)).max(axis=2)
    _, label = cv2.connectedComponents((detail < 5).astype(np.uint8), connectivity=4)
    outside = np.unique(np.concatenate([label[0], label[-1], label[:, 0], label[:, -1], label[655:690, 64:80].ravel()]))
    window = (~np.isin(label, outside[outside > 0])).astype(np.uint8)

    # Streaks in the library are thin and smooth. What is thin in the window is not smooth.
    thin = window & ~cv2.morphologyEx(window, cv2.MORPH_OPEN, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (25, 25))) & 1
    label, area = regions(thin, 4)
    core = cv2.erode(window, square(3)) > 0
    for i in range(1, len(area)):
        region = label == i
        inner = region & core
        if np.percentile(detail[inner if inner.any() else region], 75) < 14:
            window[region] = 0
    label, area = regions(window, 4)
    window = (label == 1 + np.argmax(area[1:])).astype(np.uint8)
    window |= ~without_small(1 - window, 40, 4) & (window == 0)
    window = cv2.erode(window, square(3), iterations=2)  # the 5x5 squares above see the edge 2 pixels early

    # Where the library is as dark as the ink around the window, the line ends too early. The ink is 4 to 5 pixels wide all around.
    lit = cv2.morphologyEx(((GREY > 58) & (window > 0)).astype(np.uint8), cv2.MORPH_OPEN, square(2))
    depth = cv2.distanceTransform(window, cv2.DIST_L2, 5)
    label, area = regions(lit)
    for i in range(1, len(area)):
        if area[i] < 400 and depth[label == i].min() < 2.5:  # no ink around it, so it belongs to the library
            bit = cv2.dilate((label == i).astype(np.uint8), square(3)) > 0
            window[bit] = lit[bit] = 0
    reach = np.full((H, W), 4.6, np.float32)
    reach[15:62, 352:408] = 2.6  # the sparkles
    window = ((window > 0) | (cv2.distanceTransform(1 - lit, cv2.DIST_L2, 5) < reach)).astype(np.uint8)
    # The strap at the left has hardly any ink, so its edge is drawn by hand.
    strap = [(46, 192), (48, 210), (49, 220), (50, 235), (51, 245), (51, 262), (51, 270), (53, 277), (57, 282), (64, 287), (69, 291), (72, 295), (84, 295), (84, 192)]
    cv2.fillPoly(window, [np.array(strap, np.int32)], 1)
    window |= ~without_small(1 - window, 60, 4) & (window == 0)

    window = (blur(window.astype(np.float32), 1.3) > .5).astype(np.uint8)
    alpha = np.clip((blur(window.astype(np.float32), .8) - .5) * 1.3 + .5, 0, 1)
    edge = cv2.distanceTransform(window, cv2.DIST_L2, 5) < 2.6
    return alpha, mix(DESIGN, INK, np.clip((GREY - 34) / 16, 0, 1) * edge)


def disc(x, y, radius):
    """1 inside of a circle, 0 outside, soft at the edge."""
    yy, xx = np.mgrid[0:H, 0:W]
    return np.clip(radius - np.hypot(xx - x, yy - y) + .5, 0, 1).astype(np.float32)


def shifted(picture, x, y):
    return cv2.warpAffine(picture, np.float32([[1, 0, x], [0, 1, y]]), (W, H), flags=cv2.INTER_LINEAR)


def filled(points):
    shape = np.zeros((H, W), np.uint8)
    cv2.fillPoly(shape, [np.array(points, np.int32)], 1)
    return shape


def scissors(x, y, tall):
    """The scissors of the page as a flat sign, like the hanger on its medal."""
    around = filled([(1050, 436), (1098, 436), (1100, 466), (1136, 466), (1136, 519), (1101, 519), (1091, 530), (1089, 541), (1075, 582), (1060, 598), (1050, 598)])
    ink = ((GREY < 142) & (around > 0)).astype(np.uint8)
    _, label = cv2.connectedComponents(1 - ink, connectivity=4)
    through = [label[469, 1075], label[495, 1110]]  # the two rings
    solid = (~np.isin(label, [label[0, 0], *through])).astype(np.float32)
    gap = np.zeros((H, W), np.uint8)  # the blade lies on the handle
    cv2.polylines(gap, [np.array([(1066, 524), (1073, 519), (1082, 515), (1088, 522), (1091, 531)], np.int32)], False, 1, 4, cv2.LINE_AA)
    solid *= 1 - (gap > 0)
    cv2.circle(solid, (1077, 532), 5, 0, -1, cv2.LINE_AA)
    times = tall / (595 - 441)
    small = cv2.GaussianBlur(solid, (0, 0), .45 / times)
    return np.clip(cv2.warpAffine(small, np.float32([[times, 0, x - 1093 * times], [0, times, y - 518 * times]]), (W, H), flags=cv2.INTER_LINEAR) * 1.15, 0, 1)


def gear(x, y, reach):
    """A gear as a flat sign, soft like the one with the scissors."""
    fine = 8
    x0, y0, side = int(x - reach - 4), int(y - reach - 4), int(2 * reach + 9)
    yy, xx = np.mgrid[0:side * fine, 0:side * fine].astype(np.float32) / fine + .5 / fine
    far, angle = np.hypot(xx + x0 - x, yy + y0 - y), np.arctan2(yy + y0 - y, xx + x0 - x)
    turn = np.abs((angle / (2 * np.pi) * 8) % 1 - .5) * 2 * np.pi / 8 * far  # how far from the middle of the gap between two teeth
    half = np.pi / 8 * reach
    tooth = (np.pi / 8 * far - turn) < half * (.62 - .2 * (far / reach))
    solid = ((far < reach * .76) | ((far < reach) & tooth)) & (far > reach * .32)
    soft = cv2.resize(blur(solid.astype(np.float32), fine * .7), (side, side), interpolation=cv2.INTER_AREA)
    sign = np.zeros((H, W), np.float32)
    sign[y0:y0 + side, x0:x0 + side] = soft
    return np.clip(sign * 1.1, 0, 1)


def with_sign(medal, shape):
    """Presses a flat sign into a medal without one."""
    rim = np.clip(blur(shifted(shape, .8, 1.2), .7) - shape, 0, 1)
    medal = medal * (1 + .7 * rim[..., None])
    return mix(medal, np.float32([31, 41, 74]) * (1 + .25 * (1 - blur(shape, 2.5)))[..., None], shape * .94)


def with_atelier(colours):
    """Hangs a second medal under the one with the hanger, with the scissors on it. The tag with the paw moves down to make room."""
    x, y, radius = MEDAL
    lower = y + MEDAL_BELOW
    tag = filled([(145, 408), (160, 408), (160, 420), (168, 425), (171, 434), (168, 446), (162, 451), (168, 454), (182, 476), (183, 484), (181, 505), (178, 530), (175, 553), (171, 562),
                  (165, 567), (157, 567), (140, 565), (112, 561), (106, 556), (106, 549), (110, 520), (113, 495), (116, 468), (120, 462), (138, 451), (133, 442), (132, 430), (137, 423), (145, 419)])

    # Where the tag was, the strap goes on like it does below the first medal.
    before = blur(cv2.dilate(tag, square(5)).astype(np.float32), 1)
    before[:470] = 0
    result = mix(colours, shifted(colours, 4, MEDAL_BELOW), before)

    # The tag, and the medal in front of its rope.
    result = mix(result, shifted(colours, 0, TAG_BELOW), shifted(blur(tag.astype(np.float32), .8), 0, TAG_BELOW))
    result = result * (1 - np.float32([.27, .25, .16]) * blur(disc(x + 8, lower + 5, radius), 1.8)[..., None])
    medal = colours.copy()
    field = disc(x, y, 36)
    sign = cv2.dilate(((blur(GREY, 6) - GREY > 9) & (field > 0)).astype(np.uint8), square(7))
    known = (disc(x, y, 38.5) > 0) & (sign == 0)
    around = 100, 250, 198, 348
    plain = fill(cut(medal, *around), cut(known, *around), 3) + grain(cut(DESIGN, 130, 318, 168, 330), 98, 98, 5)
    medal[around[1]:around[3], around[0]:around[2]] = mix(cut(medal, *around), plain, cut(blur(sign.astype(np.float32), 1), *around))
    result = mix(result, shifted(with_sign(medal, scissors(x, y, 61)), 0, MEDAL_BELOW), disc(x, lower, radius))

    # The small one is sewn on like a button, so it has nothing but its shade around it.
    sx, sy, small = SETTINGS
    times = small / radius
    less = cv2.warpAffine(blur(medal, .35), np.float32([[times, 0, sx - x * times], [0, times, sy - y * times]]), (W, H), flags=cv2.INTER_AREA)
    result = result * (1 - np.float32([.27, .25, .16]) * blur(disc(sx + 6, sy + 4, small), 1.8)[..., None])
    return mix(result, with_sign(less, gear(sx, sy, 22)), disc(sx, sy, small))


def page(colours):
    """The window without everything that changes."""
    changing, paper, not_paper = (np.zeros((H, W), bool) for _ in range(3))
    for x0, y0, x1, y1 in ((234, 310, 1040, 919), (282, 164, 664, 203), (399, 214, 668, 254), (236, 255, 1031, 312)):
        changing[y0:y1, x0:x1] = True
    changing[905:919, 1032:1040] = False  # the cloth under the raccoon
    changing[250:259, 236:384] = False  # the lower edge of the Sync button
    paper[158:926, 212:1050] = True
    paper &= cv2.dilate(changing.astype(np.uint8), square(3)) == 0
    for x0, y0, x1, y1 in ((238, 162, 279, 203), (212, 202, 1050, 209), (240, 208, 378, 260), (384, 226, 394, 243)):
        not_paper[y0:y1, x0:x1] = True
    not_paper |= cv2.dilate((blur(GREY, 20) - GREY > 14).astype(np.uint8), square(3)) > 0
    paper &= ~not_paper
    for x0, y0, x1, y1 in ((497, 330, 506, 905), (767, 330, 776, 905), (250, 599, 345, 601), (375, 599, 480, 601), (650, 599, 750, 601), (925, 599, 1020, 601)):
        paper[y0:y1, x0:x1] = True  # between the cards
    return mix(colours, fill(DESIGN, paper, 4) + PAPER_GRAIN, blur(changing.astype(np.float32), 1.5))


# --- the right side of the page for the atelier

def without_drawings(clean):
    """The paper at the right without leaves, mannequin, words and raccoon. Also only the colours of the paper, for everywhere."""
    tag = filled([(1344, 170), (1484, 170), (1484, 300), (1440, 300), (1344, 276)]) > 0
    side = np.zeros((H, W), bool)
    for x0, y0, x1, y1 in ((1036, 209, 1413, 926), (1082, 190, 1330, 209), (1413, 740, 1418, 772)):
        side[y0:y1, x0:x1] = True
    side &= ~tag
    paper = np.zeros_like(DESIGN) + np.median(cut(DESIGN, 1040, 700, 1060, 760).reshape(-1, 3), axis=0)
    soft = blur(DESIGN, 1)
    for off in (26, 15, 11, 10):  # what is not close to smooth paper is a drawing
        known = cv2.erode(((np.abs(soft - paper).max(axis=2) < off) & side).astype(np.uint8), square(7)) > 0
        known = without_small(known, 60)
        paper = fill(DESIGN, known, 14)
    result = mix(clean, paper + PAPER_GRAIN, blur((side & ~known).astype(np.float32), 1.5))
    y, x = np.mgrid[0:H, 0:W]
    shade = ramp(x, SIDE + 14, 1030) * (x < 1060) * ramp(y, 740, 800) * (1 - ramp(y, 921, 927))  # of the raccoon, on the paper next to it
    return mix(result, paper + PAPER_GRAIN, shade), paper


def raccoon():
    """Which pixels are the raccoon in the corner with everything it lies on."""
    on_paper = [(1435, 794), (1428, 795), (1398, 783), (1384, 735), (1370, 690), (1322, 618), (1290, 612), (1130, 612), (1118, 700), (1048, 760), (1036, 880), (1014, 914), (1016, 933)]
    on_leather = [
        (1016, 938), (1019, 944), (1026, 948), (1040, 952), (1055, 953), (1066, 953), (1078, 955), (1083, 956), (1091, 960), (1103, 966), (1115, 972), (1125, 976), (1138, 982), (1150, 986),
        (1161, 988), (1175, 987), (1185, 985), (1193, 982), (1196, 983), (1197, 986), (1200, 991), (1206, 996), (1214, 998), (1221, 996), (1225, 992), (1228, 984), (1231, 977), (1235, 971),
        (1240, 963), (1247, 959), (1257, 958), (1268, 960), (1280, 963), (1292, 966), (1305, 968), (1318, 967), (1332, 965), (1345, 960), (1358, 954), (1370, 946), (1379, 938), (1386, 930),
        (1390, 927), (1396, 927), (1405, 928), (1415, 934), (1428, 940), (1440, 941), (1450, 937), (1454, 930), (1452, 920), (1444, 912), (1438, 905), (1437, 894), (1443, 892), (1455, 887),
        (1465, 882), (1474, 875), (1479, 867), (1483, 857), (1482, 842), (1479, 831), (1480, 824), (1484, 815), (1486, 806), (1484, 799), (1477, 793), (1466, 789), (1455, 790), (1443, 791)]
    around = filled(on_paper + on_leather) > 0
    # On the paper the line is only roughly around it. There the paper ends at the ink.
    label, _ = regions(around & (blur(GREY, .6) > 98), 4)
    line = np.zeros((H, W), np.uint8)
    cv2.polylines(line, [np.array(on_paper[2:-2], np.int32)], False, 1, 5)
    paper = np.unique(label[line > 0])
    solid = around & ~np.isin(label, paper[paper > 0])
    label, area = regions(solid, 4)
    solid = label == 1 + np.argmax(area[1:])
    solid |= ~without_small(~solid, 400, 4)
    solid = cv2.morphologyEx(solid.astype(np.uint8), cv2.MORPH_OPEN, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (11, 11)))
    return blur(solid.astype(np.float32), 1.2) > .5


def lower_edge():
    """The lowest row of the leather in each column, also under the raccoon."""
    return blur(np.interp(np.arange(W), [1000, 1100, 1240, 1330, 1440], [970.3, 971.5, 973.5, 970.5, 969.2])[None], 12)[0]


def with_edges(picture, solid, colours, alpha, under):
    """The edges of the paper and of the leather go on where the raccoon was, like they do next to it. For the colours and for how solid it is."""
    y, x = np.mgrid[0:H, 0:W].astype(np.float32)

    def put(from_x, from_y, share):
        nonlocal picture, solid
        from_x, from_y = from_x.astype(np.float32), from_y.astype(np.float32)
        picture = mix(picture, cv2.remap(colours, from_x, from_y, cv2.INTER_CUBIC, borderMode=cv2.BORDER_REPLICATE), share)
        solid = solid * (1 - share) + cv2.remap(alpha, from_x, from_y, cv2.INTER_LINEAR) * share

    # The right edge of the paper. Further up only the stitches, because a drawing was close to them.
    at_paper = ramp(x, 1398, 1406) * (x < 1437) * (y < 940)
    below = ramp(y, 776, 782)
    put(x - 4, y - 472, at_paper * below)
    put(x - 4, y - 214, at_paper * (1 - ramp(x, 1423, 1426)) * ramp(y, 738, 746) * (1 - below))

    # The leather at the right. It gets wider towards the corner.
    right = cv2.GaussianBlur(np.interp(y[:, 0], [785, 830, 860, 880, 890, 900], [1472, 1473, 1475.5, 1478.5, 1482, 1486])[:, None], (0, 0), 4).astype(np.float32)
    from_y = y - 107
    at_leather = ramp(x, 1435, 1438) * np.maximum(1 - ramp(y, 884, 900), under)  # further down the corner itself can be seen in the design
    put(1437 + (x - 1437) * (1472 - 1437) / (right - 1437), np.where(from_y > 788, 2 * 788 - from_y, from_y), at_leather * below)
    outer = ramp(x, 1460, 1462) * ramp(y, 738, 744) * (1 - ramp(y, 884, 900))
    picture = mix(picture, INK, np.clip(x - (right - 3.6), 0, 1) * outer)
    solid = solid * (1 - outer) + np.clip(right - x + .9, 0, 1) * outer

    # The lower edge.
    columns, edge = np.arange(W), lower_edge()
    lowest = np.array([np.nonzero(column > .5)[0].max(initial=0) for column in alpha.T])
    there = np.polyval(np.polyfit(columns[425:880], lowest[425:880], 3), np.clip(columns - 576, 425, 880))
    put(x - 576, there[None] + (y - edge[None]) / 1.065, ramp(x, 1002, 1008) * ramp(y, 921, 927) * (1 - ramp(x, 1398, 1404)))
    return picture, solid


def add_side(clean, alpha, colours):
    result, paper = without_drawings(clean)
    large = raccoon()
    under = blur(cv2.dilate(large.astype(np.uint8), square(9)).astype(np.float32), 1.2)
    above_edge = np.clip(lower_edge()[None] - np.arange(H)[:, None] + .5, 0, 1)
    on_paper = under * (np.arange(W) < 1436)
    result, solid = with_edges(mix(result, paper + PAPER_GRAIN, on_paper), alpha * (1 - under) + above_edge * under, colours, alpha, under)

    # The raccoon in small. The ink around it is as wide as elsewhere.
    y, x = np.nonzero(large)
    move = np.float32([[SMALLER, 0, SMALL_CORNER[0] - x.max() * SMALLER], [0, SMALLER, SMALL_CORNER[1] - y.max() * SMALLER]])

    def smaller(picture):
        return cv2.warpAffine(blur(picture, .42 / SMALLER), move, (W, H), flags=cv2.INTER_CUBIC)

    shape = blur(large.astype(np.float32), .7)
    small = smaller(shape)
    picture = smaller(colours * shape[..., None]) / np.maximum(small, 1e-3)[..., None]
    picture += (picture - blur(picture, 1)) * .5
    away = cv2.distanceTransform((~large).astype(np.uint8), cv2.DIST_L2, 5)
    ink = np.clip(smaller(np.clip(1.7 / SMALLER - away + .5, 0, 1)), 0, 1)
    result = result * (1 - .2 * np.float32([1, .9, .75]) * blur(shifted(ink, -3, 3), 3)[..., None])
    result = mix(mix(result, INK, ink), picture, np.clip(small, 0, 1))
    x, y, w, h = WINDOW
    around = SIDE, y, x + w, y + h
    add('page-atelier', cut(result, *around), cut(np.maximum(solid, ink), *around), SIDE, y)


# --- the cards

def find_bar(x0, y0, x1, y1):
    _, _, stats, _ = cv2.connectedComponentsWithStats((DESIGN[y0:y1, x0:x1, 2] < 165).astype(np.uint8))
    x, y, w, h, _ = stats[1 + np.argmax(stats[1:, cv2.CC_STAT_AREA])]
    return x0 + x, y0 + y, x0 + x + w, y0 + y + h


def curve(x, y):
    x, y = x / 300, y / 300
    return np.stack([np.ones_like(x), x, y, x * y, x * x, y * y], axis=-1)


def empty_cards():
    """The cards without characters, texts and progress. Also how open each pixel is for a photo, the bars, and the background of the photos."""
    bars = [find_bar(*box) for box in BARS]
    cards = DESIGN.copy()
    holes = np.zeros((H, W), np.float32)
    photo_grain = grain(cut(DESIGN, 255, 345, 320, 425), W, H, 5)
    backgrounds = []
    yy, xx = np.mgrid[0:H, 0:W]
    for i, (x0, y0, x1, y1) in enumerate(PHOTOS):
        # The background is a smooth curve. What is not on it is the character.
        x, y = np.meshgrid(np.arange(x0 + 4, x1 - 4), np.arange(y0 + 4, y1 - 6))
        pixels = DESIGN[y, x]
        on_curve = (x < x0 + 48) | (x > x1 - 48)
        for _ in range(6):
            factors = np.linalg.lstsq(curve(x[on_curve].astype(float), y[on_curve].astype(float)), pixels[on_curve], rcond=None)[0]
            off = np.abs(cv2.GaussianBlur(pixels - curve(x.astype(float), y.astype(float)) @ factors, (0, 0), 1)).max(axis=2)
            on_curve = off < 7
        character = without_small(off >= 7, 25).astype(np.uint8)
        character = cv2.dilate(cv2.morphologyEx(character, cv2.MORPH_CLOSE, square(9)), square(9))
        mask = np.zeros((H, W), np.uint8)
        mask[y0 + 4:y1 - 6, x0 + 4:x1 - 4] = character
        mask[np.hypot(xx - PINS[i][0], yy - PINS[i][1]) < 13.5] = 0  # the pin hangs into the photo
        x, y = np.meshgrid(np.arange(x0 - 8, x1 + 8), np.arange(y0 - 8, y1 + 8))
        background = np.zeros((H, W, 3), np.float32)
        background[y0 - 8:y1 + 8, x0 - 8:x1 + 8] = curve(x.astype(float), y.astype(float)) @ factors
        backgrounds.append(cv2.resize(cut(background, x0 - 8, y0 - 8, x1 + 8, y1 + 8), (238, 190)))
        columns = np.nonzero(mask[y1 - 14:y1 - 6].any(axis=0))[0]
        left, right = max(columns.min(), x0 + 14), min(columns.max() + 1, x1 - 14)
        mask[y1 - 12:y1 - 3, left - 3:right + 3] = 1
        cards = mix(cards, background + photo_grain, blur(mask.astype(np.float32), 1.2))
        if i == 4:  # the scythe also crosses the upper edge
            for x in range(590, 616):
                cards[y0 - 3:y0 + 9, x] = cards[y0 - 3:y0 + 9, 587 - (x - 590) % 6] * (1 - (x - 590) / 25) + cards[y0 - 3:y0 + 9, 618 + (x - 590) % 6] * (x - 590) / 25

        # The character stands on the lower edge. There the edge continues like it is left and right of the character.
        line = np.zeros(W)
        inner = np.arange(x0 + 2, x1 - 2)
        for x in inner:
            column = DESIGN[y1 - 6:y1 + 6, x, 1]
            light = np.nonzero(column > 158)[0]
            line[x] = y1 - 6 + (light[0] - (column[light[0]] - 158) / max(1, column[light[0]] - column[light[0] - 1]) if len(light) and light[0] > 0 else 6)
        line[inner] = np.polyval(np.polyfit(inner, line[inner], 4), inner)
        steps = np.arange(-9, 5.01, .25)

        def across(columns):
            return np.mean([[[np.interp(line[x] + t, np.arange(y1 - 20, y1 + 10), DESIGN[y1 - 20:y1 + 10, x, c]) for c in range(3)] for t in steps] for x in columns], axis=0)

        edge_left, edge_right = across(range(max(x0 + 4, left - 16), left - 3)), across(range(right + 3, min(x1 - 4, right + 16)))
        for x in range(left - 3, right + 3):
            share = np.clip((x - left) / (right - left), 0, 1)
            edge = edge_left * (1 - share) + edge_right * share
            for y in range(int(line[x] - 8), int(line[x] + 5)):
                t = y - line[x]
                colour = np.array([np.interp(t, steps, edge[:, c]) for c in range(3)]) + (photo_grain[y, x] if t < -1 else 0)
                share_y = np.clip((t + 7) / 2, 0, 1)
                cards[y, x] = cards[y, x] * (1 - share_y) + colour * share_y

        # The hole for a photo. The thin ink around it belongs to the card.
        near = (np.abs(blur(cards - background, .8)).max(axis=2) < 13).astype(np.uint8)
        hole = np.zeros((H, W), np.uint8)
        hole[y0 - 3:y1 + 3, x0 - 3:x1 + 3] = near[y0 - 3:y1 + 3, x0 - 3:x1 + 3]
        _, label = cv2.connectedComponents(hole, connectivity=4)
        hole = (label == label[(y0 + y1) // 2, x0 + 30]).astype(np.uint8)
        hole = cv2.dilate(cv2.morphologyEx(hole, cv2.MORPH_CLOSE, square(5)), cross())
        ink = np.clip((np.abs(blur(cards - background, .5)).max(axis=2) - 7) / 12, 0, 1) * ((cv2.erode(hole, square(7)) == 0) & (background.sum(axis=2) > 0))
        _, label = cv2.connectedComponents(((ink > .25) | (hole == 0)).astype(np.uint8), connectivity=4)
        ink *= cv2.dilate((label == label[0, 0]).astype(np.uint8), square(3)) > 0
        holes = np.maximum(holes, blur(hole.astype(np.float32), .7) * (1 - ink))

        # The texts.
        tx0, ty0, tx1, ty1 = x0 - 3, int(line[inner].max()) + 4, x1 + 4, bars[i][1] - 1
        grey = cut(GREY, tx0, ty0, tx1, ty1)
        letters = cv2.dilate((blur(cv2.dilate(grey, np.ones((15, 15))), 5) - grey > 16).astype(np.uint8), square(7))
        known, mask = np.zeros((H, W), bool), np.zeros((H, W), np.float32)
        known[ty0:ty1, tx0:tx1] = letters == 0
        mask[ty0:ty1, tx0:tx1] = letters
        around = tx0 - 20, ty0 - 18, tx1 + 20, ty1 + 18
        clean = fill(cut(DESIGN, *around), cut(known, *around), 3) + cut(PAPER_GRAIN, *around)
        cards[around[1]:around[3], around[0]:around[2]] = mix(cut(cards, *around), clean, cut(blur(mask, 1), *around))

    # Three of the bars are empty in the design. The others look like them.
    for full, empty in ((0, 1), (4, 3), (5, 3)):
        x0, y0, x1, y1 = bars[full][0] - 3, bars[full][1] - 3, bars[full][2] + 3, bars[full][3] + 3
        a, b, c, d = bars[empty]
        other = cv2.resize(cut(DESIGN, a - 3, b - 3, c + 3, d + 3), (x1 - x0, y1 - y0), interpolation=cv2.INTER_CUBIC)
        cards[y0:y1, x0:x1] = mix(cut(cards, x0, y0, x1, y1), other, soft_box(x1 - x0, y1 - y0, 2, 1))
    return cards, holes, bars, np.mean(backgrounds, axis=0)


def add_cards(cards, holes, background):
    for i, (x0, y0, x1, y1) in enumerate(CARDS):
        solid = np.zeros((H, W), np.float32)
        solid[y0:y1, x0:x1] = 1
        solid = blur(solid, 1.6)
        solid[908:, 1030:] = 0  # there the cloth under the raccoon begins
        around = x0 - 4, y0 - 4, x1 + 4, y1 + 4
        add(f'card{i + 1}', cut(cards, *around), cut(solid * (1 - holes), *around), x0 - 4, y0 - 4)
    background = cv2.resize(background.astype(np.float32), (240, 206), interpolation=cv2.INTER_CUBIC)
    add('photo', background + grain(cut(DESIGN, 255, 345, 320, 425), 240, 206, 5), np.ones((206, 240)))


def add_large_card(cards, holes):
    """The fourth card, pulled longer and wider around an upright photo, for an open look. A note for messages is made of its edge."""
    cards, holes = cards.copy(), holes.copy()
    pin = cut(cards, 344, 594, 380, 628)
    y, x = np.mgrid[594:628, 344:380]
    pin_shape = np.clip(13.2 - np.hypot(x - 362, y - 610.3), 0, 1)
    for x in range(344, 381):  # takes the pin away
        share, k = (x - 344) / 37, (x - 344) % 14
        cards[594:628, x] = cards[594:628, 341 - k] * (1 - share) + cards[594:628, 383 + k] * share
        holes[594:628, x] = holes[594:628, 341 - k] * (1 - share) + holes[594:628, 383 + k] * share

    def put_pin(picture, x, y):
        shape = pin_shape[max(0, -y):]
        there = picture[max(0, y):y + 34, x:x + 36]
        there[:] = mix(there, pin[max(0, -y):], shape)
        return shape

    x0, y0, x1, y1 = 230, 596, 503, 918
    wider, longer = 63, 285
    card, hole = cut(cards, x0, y0, x1, y1), cut(holes, x0, y0, x1, y1)
    h, w = hole.shape
    new_w, new_h = w + wider, h + longer
    from_x = np.interp(np.arange(new_w), [0, 40, 235 + wider, new_w - 1], [0, 40, 235, w - 1]).astype(np.float32)
    from_y = np.interp(np.arange(new_h), [0, 40, 196 + longer, new_h - 1], [0, 40, 196, h - 1]).astype(np.float32)
    from_x, from_y = np.tile(from_x, (new_h, 1)), np.tile(from_y[:, None], (1, new_w))
    large = cv2.remap(card, from_x, from_y, cv2.INTER_CUBIC)
    large_hole = cv2.remap(hole, from_x, from_y, cv2.INTER_LINEAR)
    shape = put_pin(large, new_w // 2 - 20, -2)
    large_hole[:32, new_w // 2 - 20:new_w // 2 + 16] *= 1 - shape
    add('look', large, soft_box(new_w, new_h, 4, 1.6) * (1 - large_hole), x0, y0 - 284)

    note_w, note_h = 560, 262
    from_x = np.interp(np.arange(note_w), [0, 30, note_w - 31, note_w - 1], [0, 30, w - 31, w - 1]).astype(np.float32)
    from_y = np.interp(np.arange(note_h), [0, 14, note_h - 60, note_h - 1], [0, 14, h - 60, h - 1]).astype(np.float32)
    note = cv2.remap(card, np.tile(from_x, (note_h, 1)), np.tile(from_y[:, None], (1, note_w)), cv2.INTER_CUBIC)
    paper = np.median(card[230:262, 40:230].reshape(-1, 3), axis=0) + grain(PAPER, note_w, note_h)
    note = mix(note, paper, blur(round_box(note_w, note_h, 21, 19, note_w - 21, note_h - 17, 9), 1.5))
    put_pin(note, note_w // 2 - 18, -2)
    add('note', note, soft_box(note_w, note_h, 4, 1.6))


# --- everything else on the page

def add_search():
    picture = DESIGN.copy()
    rows = np.arange(264, 304)
    right = DESIGN[rows, 712:1000].mean(axis=1)
    left = right + (DESIGN[rows, 283:289].mean(axis=1) - right).mean(axis=0) * .6
    share = np.linspace(0, 1, 432)[None, :, None]
    paper = cv2.GaussianBlur((left[:, None] * (1 - share) + right[:, None] * share).astype(np.float32), (1, 5), 0) + PAPER_GRAIN[:40, :432]
    ends = np.clip(np.minimum(np.arange(432) / 6, (431 - np.arange(432)) / 16), 0, 1)
    picture[264:304, 286:718] = mix(cut(picture, 286, 264, 718, 304), paper, soft_box(432, 40, 3, 1.5) * ends)
    add('search', cut(picture, 236, 256, 1030, 312), soft_box(794, 56, 3, 1.2), 236, 256)


def add_marks():
    """The green mark, and others with the arrows of the Sync button and the cross of the window."""
    x0, y0, side = 400, 217, 35
    centre_x, centre_y, radius = 417.3 - x0, 234.4 - y0, 14.9
    mark = cut(DESIGN, x0, y0, x0 + side, y0 + side)
    y, x = np.mgrid[0:side, 0:side]
    away = np.hypot(x - centre_x, y - centre_y)
    shape = np.clip(radius - away + .5, 0, 1)
    tick = np.clip((mark[..., 2] - 120) / 115, 0, 1) * (away < 12.5)
    covered = (cv2.dilate((tick > .05).astype(np.uint8), square(3)) > 0) | (away > radius + .2)
    blank = np.where(covered[..., None], fill(mark, ~covered & (away < radius), 2), mark)

    def sign(box, dark, light, size):
        green = cut(DESIGN, *box)[..., 1]
        picture = np.clip((green - dark) / (light - dark), 0, 1)
        picture = cv2.resize(picture, None, fx=size / max(picture.shape), fy=size / max(picture.shape), interpolation=cv2.INTER_AREA)
        h, w = picture.shape
        return cv2.warpAffine(picture, np.float32([[1, 0, centre_x - (w - 1) / 2], [0, 1, centre_y - (h - 1) / 2]]), (side, side), flags=cv2.INTER_LINEAR)

    def draw(name, colour, sign):
        light = blank.mean(axis=2, keepdims=True)
        middle = light[away < 11].mean()
        light = np.where(away[..., None] > 12.5, np.minimum(light, middle * .8), light)
        shadow = 1 - .45 * np.clip(blur(sign, 1.6) * 1.3, 0, 1)
        add(name, mix(light / middle * np.float32(colour) * shadow[..., None], np.float32([190, 235, 253]), sign), shape, x0, y0)

    arrows, x_sign = sign((263, 220, 290, 248), 95, 205, 19.5), sign((1398, 61, 1428, 90), 110, 190, 13.5)
    gold, grey = (58, 143, 203), (106, 112, 139)
    add('mark-good', mark, shape, x0, y0)
    draw('mark-elsewhere', gold, tick)
    draw('mark-old', gold, arrows)
    draw('mark-none', grey, x_sign)
    draw('mark-wait', grey, arrows)


def add_bars(cards, bar):
    """The bar of the first card: as full as it is in the design, and completely full."""
    x0, y0, x1, y1 = bar[0] - 2, bar[1] - 2, 432, bar[3] + 2
    w, h, fine = x1 - x0, y1 - y0, 8
    points = [(263, 571.6), (425.2, 571.6), (428.6, 578.2), (425.2, 584.6), (263, 584.6), (259, 582.5), (257.3, 578.2), (259, 573.7)]
    shape = np.zeros((h * fine, w * fine), np.uint8)
    cv2.fillPoly(shape, [np.array([(int((x - x0 + .5) * fine), int((y - y0 + .5) * fine)) for x, y in points])], 255)
    filled = cut(DESIGN, x0, y0, x1, y1)
    add('fill', filled, blur(cv2.resize(shape, (w, h), interpolation=cv2.INTER_AREA).astype(np.float32) / 255, .5), x0, y0)

    empty = cut(cards, x0, y0, bar[2] + 2, y1)
    w = empty.shape[1]
    from_x = np.interp(np.arange(w), [0, 12, w - 1], [0, 12, 166]).astype(np.float32)
    colours = cv2.remap(filled, np.tile(from_x, (h, 1)), np.tile(np.arange(h, dtype=np.float32)[:, None], (1, w)), cv2.INTER_LINEAR)
    full = mix(empty, colours, round_box(w, h, 3.6, 3.4, w - 4.4, h - 3.4, (h - 6.8) / 2))
    add('full', full, round_box(w, h, 1.5, 1.5, w - 2.5, h - 1.7, (h - 3.2) / 2), x0, y0)


def lit(picture, much=.2):
    return picture * (1 + much * .7) + 255 * much * .35


def add_buttons():
    """The buttons of the page lit up, for the mouse, and two without words."""
    for name, (x0, y0, x1, y1), radius in (('paste', (1097.5, 79.5, 1230.5, 139.5), 13), ('import', (1250.5, 80, 1380, 140), 13), ('sync', (243.5, 211.5, 374, 255.5), 15)):
        a, b, c, d = int(x0) - 3, int(y0) - 3, int(x1) + 4, int(y1) + 4
        add(f'{name}-lit', lit(cut(DESIGN, a, b, c, d)), blur(round_box(c - a, d - b, x0 - a, y0 - b, x1 - a, y1 - b, radius), .6), a, b)
    close = cut(DESIGN, 1392, 55, 1434, 97)
    shape = np.clip((close[..., 1] - 95) / 70, 0, 1)
    add('close-lit', np.full_like(close, 255) * [.9, .97, 1], blur(cv2.dilate(shape, np.ones((2, 2))), .5), 1392, 55)

    def without_words(box, steps, much):
        picture = DESIGN.copy()
        x0, y0, x1, y1 = box
        around = x0 - 20, y0 - 14, x1 + 20, y1 + 14
        for off, grow in steps:
            here = cut(picture, *around)
            usual = np.median(cut(picture, *box).reshape(-1, 3), axis=0).mean()
            inside = np.zeros(here.shape[:2], np.uint8)
            inside[14:-14, 20:-20] = 1
            words = cv2.dilate((np.abs(here.mean(axis=2) - usual) > off).astype(np.uint8) & inside, square(grow)) & inside
            known = np.zeros(words.shape, bool)
            known[8:-8, 8:-8] = words[8:-8, 8:-8] == 0
            clean = fill(here, known, 2.5) + PAPER_GRAIN[:here.shape[0], :here.shape[1]] * much
            picture[around[1]:around[3], around[0]:around[2]] = mix(here, clean, blur(words.astype(np.float32), .9))
        return picture

    def smaller(picture):
        return cv2.resize(picture, None, fx=.76, fy=.76, interpolation=cv2.INTER_AREA)

    cream = smaller(cut(without_words((1274, 92, 1360, 132), ((26, 7), (14, 5)), 1), 1246, 75, 1385, 145))
    shape = smaller(round_box(139, 70, 2.6, 2.8, 136.4, 67.6, 15))
    add('cream', cream, shape)
    add('cream-lit', lit(cream, .12), shape)
    purple = cut(without_words((262, 218, 353, 251), ((20, 7), (12, 5)), .6), 240, 208, 378, 260)
    shape = round_box(138, 52, 2.4, 2.4, 135, 48.6, 17)
    add('purple', purple, shape)
    add('purple-lit', lit(purple), shape)


def add_medals(colours):
    """The medals lit up, for the mouse. Those that open a part of the book also in the shade, for the one that is not open."""
    x, y, radius = MEDAL
    for name, (x, y, radius) in (('hanger', MEDAL), ('scissors', (x, y + MEDAL_BELOW, radius)), ('settings', SETTINGS)):
        reach = radius + 2
        a, b, c, d = int(x - reach), int(y - reach), int(x + reach) + 1, int(y + reach) + 1
        medal, shape = cut(colours, a, b, c, d), cut(disc(x, y, radius), a, b, c, d)
        add(f'{name}-lit', lit(medal), shape, a, b)
        if name != 'settings':
            add(f'{name}-shade', medal * .74, shape, a, b)


def add_line():
    """The line under the link, as ink without the paper."""
    x0, y0, x1, y1 = 231, 199, 1064, 211
    grey = cut(GREY, x0, y0, x1, y1)
    paper = (grey[:2].mean(axis=0) + grey[-2:].mean(axis=0)) / 2
    ink = np.clip((cv2.blur(paper[None], (61, 1)) - grey - 5) / 90, 0, 1)
    ink[:3] = ink[-3:] = 0
    add('line', np.full(grey.shape + (3,), [62, 88, 132]), ink * 1.15, x0, y0)


def write_page(clean, alpha):
    x, y, w, h = WINDOW
    picture = cut(np.dstack([np.clip(clean, 0, 255), alpha * 255]), x, y, x + w, y + h).round().astype(np.uint8)
    picture[picture[..., 3] == 0] = 0
    cv2.imwrite(str(DATA / 'page.png'), picture, [cv2.IMWRITE_PNG_COMPRESSION, 9])


def write_parts():
    width, x, y, tall = 1100, 0, 0, 0
    places = {}
    for name in sorted(parts, key=lambda name: -parts[name][0].shape[0]):
        h, w = parts[name][0].shape[:2]
        if x + w > width:
            x, y, tall = 0, y + tall + 2, 0
        places[name] = x, y
        x += w + 2
        tall = max(tall, h)
    sheet = np.zeros((y + tall, width, 4), np.uint8)
    for name, (x, y) in places.items():
        picture = parts[name][0].copy()
        picture[picture[..., 3] == 0] = 0
        sheet[y:y + picture.shape[0], x:x + picture.shape[1]] = picture
    cv2.imwrite(str(DATA / 'parts.png'), sheet, [cv2.IMWRITE_PNG_COMPRESSION, 9])
    entries = (f'  "{name}": {[int(n) for n in (*places[name], picture.shape[1], picture.shape[0], x, y)]}' for name, (picture, x, y) in sorted(parts.items()))
    (DATA / 'parts.json').write_text('{\n' + ',\n'.join(entries) + '\n}\n', newline='\n')


if __name__ == '__main__':
    ALPHA, COLOURS = outline()
    COLOURS = with_atelier(COLOURS)
    PAGE = page(COLOURS)
    write_page(PAGE, ALPHA)
    add_side(PAGE, ALPHA, COLOURS)
    CLEAN, HOLES, EMPTY_BARS, BACKGROUND = empty_cards()
    add_cards(CLEAN, HOLES, BACKGROUND)
    add_large_card(CLEAN, HOLES)
    add_search()
    add_marks()
    add_bars(CLEAN, EMPTY_BARS[0])
    add_buttons()
    add_medals(COLOURS)
    add_line()
    write_parts()
    print(f'{len(parts)} parts and the page written to {DATA}')
