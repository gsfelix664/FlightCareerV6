#!/usr/bin/env python3
"""Gera os blueprints do Hangar (3 vistas em path data WPF/SVG) e as âncoras das categorias.

Uso: python gen_blueprints.py <saida.json>
Canvas 360x300: vista superior em cima (nariz à esquerda), lateral embaixo à esquerda, frontal à direita.
Cada silhueta é um dicionário de parâmetros em SPECS; MODELS liga o modelo do catálogo à silhueta.
"""
import json
import math
import sys

CY = 100.0          # eixo da vista superior
GROUND = 288.0      # chão das vistas lateral e frontal
FCX = 278.0         # centro da vista frontal


def f(v):
    return f"{v:.1f}".rstrip("0").rstrip(".")


def pt(p):
    return f"{f(p[0])},{f(p[1])}"


def poly(pts, close=True):
    return "M " + pt(pts[0]) + "".join(" L " + pt(p) for p in pts[1:]) + (" Z" if close else "")


def line(a, b):
    return poly([a, b], False)


def ellipse(x, y, rx, ry=None):
    ry = rx if ry is None else ry
    return (f"M {f(x - rx)},{f(y)} A {f(rx)},{f(ry)} 0 1 1 {f(x + rx)},{f(y)} "
            f"A {f(rx)},{f(ry)} 0 1 1 {f(x - rx)},{f(y)} Z")


def curve(start, *segs, close=True):
    d = "M " + pt(start)
    for s in segs:
        if len(s) == 1:
            d += " L " + pt(s[0])
        elif len(s) == 2:
            d += " Q " + " ".join(pt(p) for p in s)
        else:
            d += " C " + " ".join(pt(p) for p in s)
    return d + (" Z" if close else "")


def lerp(a, b, t):
    return a + (b - a) * t


class Drawing:
    def __init__(self):
        self.items = []

    def add(self, kind, d):
        self.items.append({"kind": kind, "d": d})

    def body(self, d):
        self.add("body", d)

    def thin(self, d):
        self.add("thin", d)

    def prop(self, d):
        self.add("prop", d)

    def dim(self, a, b):
        self.add("dim", line(a, b))
        vertical = abs(a[0] - b[0]) < .1
        for p in (a, b):
            self.add("dim", line((p[0] - 3, p[1]), (p[0] + 3, p[1])) if vertical else line((p[0], p[1] - 3), (p[0], p[1] + 3)))


# --------------------------------------------------------------------------- geometria da asa
def wing_le(w, s):
    """x do bordo de ataque na semi-envergadura s."""
    t = max(0.0, (s - w["root"]) / (w["span"] - w["root"]))
    return w["x"] + w["sweep"] * t


def wing_te(w, s):
    kink = w.get("kink")
    root_te, tip_te = w["x"] + w["cr"], w["x"] + w["sweep"] + w["ct"]
    t = max(0.0, (s - w["root"]) / (w["span"] - w["root"]))
    if kink:
        kt, kx = kink, root_te + w.get("kink_dx", 4)
        return lerp(root_te, kx, t / kt) if t <= kt else lerp(kx, tip_te, (t - kt) / (1 - kt))
    brk = w.get("taper_from")
    if brk:                                     # centro retangular e ponta afilada (Cessna)
        return root_te if t <= brk else lerp(root_te, tip_te, (t - brk) / (1 - brk))
    return lerp(root_te, tip_te, t)


def wing_outline(w, sign):
    root, span = w["root"], w["span"]
    steps = [root]
    brk = w.get("taper_from") or w.get("kink")
    if brk:
        steps.append(lerp(root, span, brk))
    steps.append(span - 3)
    le = [(wing_le(w, s), CY - sign * s) for s in steps]
    tip = [(wing_le(w, span) + 2, CY - sign * span), (wing_te(w, span) - 2, CY - sign * span)]
    te = [(wing_te(w, s), CY - sign * s) for s in reversed(steps)]
    if w.get("round"):
        a, b = le[-1], te[0]
        d = poly(le, False)
        d += f" C {pt((a[0] + 1, CY - sign * (span + 3)))} {pt((b[0] - 1, CY - sign * (span + 3)))} {pt(b)}"
        return d + "".join(" L " + pt(p) for p in te[1:]) + " Z"
    return poly(le + tip + te)


def control_surfaces(d, w, sign):
    root, span = w["root"], w["span"]
    for a, b, frac in ((.08, .56, .27), (.60, .93, .25)):
        s0, s1 = lerp(root, span, a), lerp(root, span, b)
        ss = [s0] + [lerp(root, span, k) for k in (w.get("taper_from"), w.get("kink")) if k and s0 < lerp(root, span, k) < s1] + [s1]
        hinge = [(wing_te(w, s) - (wing_te(w, s) - wing_le(w, s)) * frac, CY - sign * s) for s in ss]
        edge = [(wing_te(w, s), CY - sign * s) for s in reversed(ss)]
        d.thin(poly(hinge + edge, False))
    d.add("dim", poly([(wing_le(w, s) + (wing_te(w, s) - wing_le(w, s)) * .18, CY - sign * s)
                       for s in (root, lerp(root, span, .5), span - 3)], False))


# --------------------------------------------------------------------------- vista superior
def top_view(d, c):
    x0, x1, hw = c["x0"], c["x1"], c["hw"]
    nose, aft = c["nose"], c["aft"]
    w, ht = c["wing"], c["htail"]
    engines = c["engines"]

    for sign in (1, -1):
        d.body(wing_outline(w, sign))
        control_surfaces(d, w, sign)
        if w.get("winglet"):
            tipx = wing_le(w, w["span"])
            d.body(poly([(tipx + 3, CY - sign * w["span"]), (tipx + w["ct"] + 7, CY - sign * (w["span"] + 4)),
                         (tipx + w["ct"] + 11, CY - sign * (w["span"] + 4)), (tipx + w["ct"], CY - sign * w["span"])]))
        for k in w.get("fairings", []):       # carenagens dos trilhos de flape
            s = lerp(w["root"], w["span"], k)
            xt = wing_te(w, s)
            d.thin(curve((xt - 7, CY - sign * s), ((xt + 2, CY - sign * (s + 2.2)), (xt + 9, CY - sign * s)),
                         ((xt + 2, CY - sign * (s - 2.2)), (xt - 7, CY - sign * s))))

    # empenagem horizontal
    for sign in (1, -1):
        r, sp = ht["root"], ht["span"]
        pts = [(ht["x"], CY - sign * r), (ht["x"] + ht["sweep"], CY - sign * (sp - 2)), (ht["x"] + ht["sweep"] + 3, CY - sign * sp),
               (ht["x"] + ht["sweep"] + ht["ct"], CY - sign * sp), (ht["x"] + ht["cr"], CY - sign * r)]
        if ht.get("round"):
            hx, cr = ht["x"], ht["cr"]
            d.body(curve((hx + 3, CY - sign * r), ((hx - 4, CY - sign * sp * .75), (hx + cr * .25, CY - sign * (sp + 3)), (hx + cr * .7, CY - sign * sp)),
                         ((hx + cr * 1.15, CY - sign * sp * .8), (hx + cr * 1.1, CY - sign * sp * .3), (hx + cr, CY - sign * r))))
        else:
            d.body(poly(pts))
        d.thin(line((ht["x"] + ht["cr"] * .62, CY - sign * r), (ht["x"] + ht["sweep"] + ht["ct"] * .62, CY - sign * sp)))

    # motores de asa e traseiros
    for e in engines:
        if e["type"] in ("wing_prop", "wing_jet"):
            for sign in (1, -1):
                y = CY - sign * e["s"]
                ln, r = e["len"], e["r"]
                xa = wing_le(w, e["s"]) - e.get("ahead", ln * .55)
                if e["type"] == "wing_prop":
                    d.body(curve((xa, y - r * .45), ((xa + ln * .1, y - r), (xa + ln * .22, y - r), (xa + ln * .35, y - r)),
                                 ((xa + ln * .8, y - r * .7),), ((xa + ln, y),), ((xa + ln * .8, y + r * .7),),
                                 ((xa + ln * .35, y + r),), ((xa + ln * .22, y + r), (xa + ln * .1, y + r), (xa, y + r * .45))))
                    d.body(curve((xa, y - r * .45), ((xa - r * 1.1, y), (xa, y + r * .45))))
                    d.prop(line((xa - 2, y - e["prop"]), (xa - 2, y + e["prop"])))
                    d.thin(line((xa + ln * .22, y - r), (xa + ln * .22, y + r)))
                else:
                    d.body(curve((xa, y - r), ((xa + ln * .3, y - r * 1.25), (xa + ln * .7, y - r * 1.05), (xa + ln, y - r * .6)),
                                 ((xa + ln, y + r * .6),), ((xa + ln * .7, y + r * 1.05), (xa + ln * .3, y + r * 1.25), (xa, y + r))))
                    d.thin(line((xa + 3, y - r), (xa + 3, y + r)))
                    d.thin(line((xa + ln * .68, y - r * .98), (xa + ln * .68, y + r * .98)))
        elif e["type"] == "rear_jet":
            for sign in (1, -1):
                y = CY - sign * e["s"]
                xa, ln, r = e["x"], e["len"], e["r"]
                d.body(curve((xa, y - r), ((xa + ln * .35, y - r * 1.2), (xa + ln * .75, y - r), (xa + ln, y - r * .6)),
                             ((xa + ln, y + r * .6),), ((xa + ln * .75, y + r), (xa + ln * .35, y + r * 1.2), (xa, y + r))))
                d.thin(line((xa + 3, y - r), (xa + 3, y + r)))
                d.thin(poly([(xa + ln * .25, CY - sign * hw), (xa + ln * .35, y + sign * r), (xa + ln * .7, y + sign * r),
                             (xa + ln * .75, CY - sign * hw)], False))

    # fuselagem
    bulge = c.get("bulge", 0)
    mid = x0 + nose
    d.body(curve((x0, CY),
                 ((x0, CY - hw * .72), (x0 + nose * .4, CY - hw), (mid, CY - hw)),
                 ((aft, CY - hw),),
                 ((aft + (x1 - aft) * .45, CY - hw), (x1 - 22, CY - 2.4), (x1, CY - 1.8)),
                 ((x1 + 4, CY), (x1, CY + 1.8)),
                 ((x1 - 22, CY + 2.4), (aft + (x1 - aft) * .45, CY + hw), (aft, CY + hw)),
                 ((mid, CY + hw),),
                 ((x0 + nose * .4, CY + hw), (x0, CY + hw * .72), (x0, CY))))
    if bulge:
        d.thin(curve((mid, CY - hw), ((mid + 30, CY - hw - bulge), (aft - 30, CY - hw - bulge), (aft, CY - hw)), close=False))
        d.thin(curve((mid, CY + hw), ((mid + 30, CY + hw + bulge), (aft - 30, CY + hw + bulge), (aft, CY + hw)), close=False))

    # asa alta passa por cima da fuselagem
    if w["pos"] == "high":
        for sign in (1, -1):
            d.thin(line((wing_le(w, w["root"]), CY - sign * w["root"]), (wing_le(w, w["root"]), CY)))
            d.thin(line((wing_te(w, w["root"]), CY - sign * w["root"]), (wing_te(w, w["root"]), CY)))

    # motor no nariz
    for e in engines:
        if e["type"] == "nose_prop":
            d.body(curve((x0, CY - hw * .42), ((x0 - 13, CY - hw * .3), (x0 - 13, CY + hw * .3), (x0, CY + hw * .42))))
            d.prop(line((x0 - 6, CY - e["prop"]), (x0 - 6, CY + e["prop"])))
            d.thin(line((x0 + e["len"], CY - hw * .96), (x0 + e["len"], CY + hw * .96)))
            d.thin(line((x0 + e["len"] * .35, CY - hw * .45), (x0 + e["len"] * .8, CY - hw * .45)))
            d.thin(line((x0 + e["len"] * .35, CY + hw * .45), (x0 + e["len"] * .8, CY + hw * .45)))

    # cabine, janelas e portas
    ck = c["cockpit"]
    if c.get("style") == "airliner":
        d.thin(curve((x0 + ck, CY - hw * .78), ((x0 + ck - 9, CY - hw * .5), (x0 + ck - 9, CY + hw * .5), (x0 + ck, CY + hw * .78)),
                     ((x0 + ck + 4, CY + hw * .5),), ((x0 + ck - 2, CY), (x0 + ck + 4, CY - hw * .5))))
        d.thin(line((x0 + ck - 7, CY), (x0 + ck - 1, CY)))
    else:
        d.thin(poly([(x0 + ck, CY - hw * .7), (x0 + ck + 14, CY - hw * .9), (x0 + ck + 14, CY + hw * .9), (x0 + ck, CY + hw * .7)]))
    n, wa, wb = c["windows"]
    for i in range(n):
        x = lerp(wa, wb, i / max(1, n - 1))
        for sign in (1, -1):
            d.thin(ellipse(x, CY - sign * hw * .62, min(1.6, (wb - wa) / max(1, n) * .22 + .3)))
    for x in c.get("doors", []):
        for sign in (1, -1):
            d.thin(poly([(x, CY - sign * hw), (x, CY - sign * (hw - 4)), (x + 7, CY - sign * (hw - 4)), (x + 7, CY - sign * hw)], False))
    # deriva vista de cima
    fin = c["fin"]
    d.thin(poly([(fin["x"], CY), (fin["x"] + fin["sweep"], CY - 1.6), (x1 - 1, CY - 1), (x1 - 1, CY + 1), (fin["x"] + fin["sweep"], CY + 1.6)]))
    d.dim((x0, 196), (x1, 196))


# --------------------------------------------------------------------------- vista lateral
def side_view(d, c):
    x0, x1 = c["x0"], c["x1"]
    k = 176.0 / (x1 - x0)

    def X(x):
        return 14 + (x - x0) * k

    h = c["h"]
    gear = c["gear"]
    belly = GROUND - gear["clear"]
    top = belly - h
    nose_y = top + h * c.get("nose_drop", .62)
    w, ht, fin = c["wing"], c["htail"], c["fin"]
    tail_y = top + h * c.get("tail_y", .22)
    nx = X(x0)
    tx = X(x1)
    ck = X(x0 + c["cockpit"])
    aft = X(c["aft"])
    nose = X(x0 + c["nose"])

    if c.get("style") == "airliner":
        hump = c.get("hump")
        dome = c.get("dome")
        segs = [((nx, nose_y - h * .28), (ck - 6, top + h * .12), (ck, top + h * .08))]
        if dome:
            segs += [((ck + 6, top - dome * .9), (ck + 18, top - dome), (ck + 40, top - dome)),
                     ((aft - 38, top - dome),), ((aft - 14, top - dome), (aft - 6, top), (aft + 6, top))]
        elif hump:
            segs += [((ck + 4, top - hump), (ck + 12, top - hump), (ck + 22, top - hump)),
                     ((ck + 48, top - hump),), ((ck + 62, top - hump), (ck + 66, top), (ck + 78, top))]
        else:
            segs += [((ck + 8, top), (nose, top), (nose + 6, top))]
        segs += [((aft, top),), ((tx - 4, top + h * .06),), ((tx, top + h * .22),),
                 ((aft + (tx - aft) * .55, top + h * .62), (aft + 8, belly), (aft - 12, belly)),
                 ((nose + 4, belly),), ((nx + 8, belly), (nx, nose_y + h * .2), (nx, nose_y))]
        d.body(curve((nx, nose_y), *segs))
        d.thin(poly([(ck - 9, top + h * .30), (ck - 1, top + h * .14), (ck + 6, top + h * .14), (ck + 3, top + h * .32)]))
    elif c.get("style") == "bizjet" or c.get("style") == "turbo":
        d.body(curve((nx, nose_y),
                     ((nx + 8, top + h * .35), (ck - 10, top + h * .3), (ck, top + h * .28)),
                     ((ck + 14, top),), ((aft, top),), ((tx, tail_y),), ((tx, tail_y + 5),),
                     ((aft + (tx - aft) * .45, belly - h * .25), (aft + 4, belly), (aft - 14, belly)),
                     ((nose, belly),), ((nx + 10, belly), (nx, nose_y + h * .22), (nx, nose_y))))
        d.thin(poly([(ck + 2, top + h * .30), (ck + 14, top + h * .06), (ck + 22, top + h * .06), (ck + 20, top + h * .32)]))
    elif c.get("style") == "pod_boom":
        d.body(curve((nx, nose_y), ((nx + 4, top + h * .45), (ck - 12, top + h * .34), (ck, top + h * .28)),
                     ((ck + 14, top - 3), (ck + 40, top - 3), (ck + 52, top + h * .12)),
                     ((aft + 6, top + h * .42),), ((tx, tail_y + h * .2),), ((tx, tail_y + h * .34),),
                     ((aft + 4, top + h * .66),), ((ck + 40, belly + 2), (ck + 6, belly + 2), (nx + 14, belly - 2)),
                     ((nx + 4, belly - 5), (nx, nose_y + h * .18), (nx, nose_y))))
        d.thin(curve((ck, top + h * .32), ((ck + 14, top + h * .02), (ck + 34, top + h * .02), (ck + 44, top + h * .16)),
                     ((ck + 34, top + h * .5), (ck + 12, top + h * .52), (ck, top + h * .32))))
        d.thin(ellipse(ck + 56, top + h * .34, 6, 4))
        cowl = X(x0 + c["engines"][0]["len"])
        d.thin(line((cowl, top + h * .4), (cowl, belly)))
    else:                                       # avião leve
        cowl = X(x0 + c["engines"][0].get("len", 30)) if c["engines"][0]["type"] == "nose_prop" else ck
        roof_end = X(c.get("roof_end", w["x"] + w["cr"]))
        d.body(curve((nx, nose_y - h * .2),
                     ((nx + 3, top + h * .3), (nx + 10, top + h * .28), (cowl, top + h * .28)),
                     ((ck, top + h * .28),), ((ck + 14, top),), ((roof_end, top),), ((roof_end + 20, top + h * .34),),
                     ((tx, tail_y + h * .1),), ((tx + 1, tail_y + h * .3),),
                     ((aft, belly - h * .02), (cowl + 20, belly + 1), (cowl, belly)),
                     ((nx + 8, belly - 2), (nx, belly - h * .15), (nx, nose_y + h * .1))))
        d.thin(poly([(ck + 3, top + h * .30), (ck + 15, top + h * .06), (ck + 22, top + h * .06), (ck + 22, top + h * .33)]))
        d.thin(poly([(ck + 25, top + h * .06), (roof_end - 2, top + h * .06), (roof_end + 10, top + h * .33), (ck + 25, top + h * .33)]))
        d.thin(poly([(ck + 2, top + h * .38), (ck + 24, top + h * .38), (ck + 24, belly - h * .1), (ck + 6, belly - h * .1)]))
        d.thin(line((cowl, top + h * .28), (cowl, belly)))

    if c.get("pod"):
        a, b = X(c["pod"][0]), X(c["pod"][1])
        d.body(curve((a, belly), ((a + 2, belly + 9), (a + 10, belly + 9), (a + 18, belly + 9)), ((b - 16, belly + 9),), ((b - 4, belly + 7), (b, belly))))

    # janelas
    n, wa, wb = c["windows"]
    if c.get("style") in ("airliner", "bizjet", "turbo"):
        rows = [top + h * .38] + ([top - c["hump"] + h * .22] if c.get("hump") else [])
        for j, yy in enumerate(rows):
            nn = n if j == 0 else 6
            a, b = (X(wa), X(wb)) if j == 0 else (ck + 12, ck + 44)
            for i in range(nn):
                d.thin(ellipse(lerp(a, b, i / max(1, nn - 1)), yy, min(2.4, (b - a) / max(1, nn) * .26 + .2), min(2.4, h * .08)))
        for x in c.get("doors", []):
            d.thin(poly([(X(x), top + h * .22), (X(x) + 5, top + h * .22), (X(x) + 5, top + h * .72), (X(x), top + h * .72)]))

    # deriva
    fx, fcr, fsw, fh, fct = X(fin["x"]), fin["cr"] * k, fin["sweep"] * k, fin["h"], fin["ct"] * k
    base_y = top + h * c.get("fin_base", .12)
    tip_y = base_y - fh
    if fin.get("round"):
        d.body(curve((fx, base_y), ((fx + fsw * .5, tip_y + fh * .35), (fx + fsw * .6, tip_y - 2), (fx + fsw + fct * .5, tip_y)),
                     ((fx + fsw + fct * 1.5, tip_y + 3), (fx + fcr * 1.12, base_y - fh * .3), (fx + fcr, base_y + h * .08))))
    else:
        d.body(poly([(fx, base_y), (fx + fsw, tip_y), (fx + fsw + 3, tip_y - 1), (fx + fsw + fct, tip_y), (fx + fcr, base_y + h * .08)]))
    d.thin(line((fx + fsw + fct * .68, tip_y + 1), (fx + fcr * .74, base_y + 2)))
    if c["tail"] == "T":
        hx, hc = fx + fsw - 6, ht["cr"] * k + 6
        d.body(curve((hx, tip_y), ((hx + hc * .4, tip_y - 4), (hx + hc, tip_y - 1)), ((hx + hc, tip_y + 1),), ((hx + 4, tip_y + 2),)))
    elif c["tail"] == "conv":
        hx, hc = X(ht["x"]), ht["cr"] * k + 6
        yy = tail_y + h * .14
        d.body(curve((hx, yy), ((hx + hc * .4, yy - 3.5), (hx + hc, yy - 2)), ((hx + hc, yy + 1),), ((hx + 4, yy + 3),)))
    else:                                       # cauda em V
        d.thin(poly([(fx + 4, base_y + 2), (fx + fsw + 6, tip_y + 3)], False))

    # asa (perfil)
    wx, wc = X(w["x"]), w["cr"] * k
    if w["pos"] == "high":
        wy = top - 1
        d.body(curve((wx - 2, wy), ((wx + wc * .1, wy - 8), (wx + wc * .55, wy - 6), (wx + wc * 1.05, wy + 1)), ((wx + 2, wy + 3),)))
        if w.get("strut"):
            d.body(poly([(wx + wc * .3, wy + 2), (wx + wc * .15, belly - 2), (wx + wc * .28, belly - 2), (wx + wc * .43, wy + 2)]))
    else:
        wy = belly - h * (.22 if c.get("style") == "airliner" else .12)
        d.body(curve((wx - 4, wy), ((wx + wc * .2, wy - 5), (wx + wc * .7, wy - 1), (wx + wc * 1.25, wy + 2)), ((wx + 4, wy + 3),)))
    if w.get("winglet"):
        tipx = X(wing_le(w, w["span"]))
        d.body(poly([(tipx - 4, wy - 2), (tipx + 8, wy - 15), (tipx + 12, wy - 15), (tipx + 5, wy - 1)]))

    # motores
    for e in c["engines"]:
        if e["type"] == "nose_prop":
            py = nose_y - h * .08
            d.body(curve((nx, py - 5), ((nx - 11, py), (nx, py + 5))))
            r = e["prop"] * .95
            d.prop(curve((nx - 4, py), ((nx - 8, py - r * .6), (nx - 5, py - r)), ((nx - 2, py - r * .6), (nx - 4, py)),
                         ((nx - 6, py + r * .6), (nx - 3, py + r)), ((nx, py + r * .6), (nx - 4, py))))
            if e.get("exhaust"):
                d.thin(ellipse(X(x0 + e["len"] * .7), belly - h * .3, 4, 2))
        elif e["type"] in ("wing_prop", "wing_jet"):
            ln, r = e["len"] * k, e["side_r"]
            xa = X(wing_le(w, e["s"]) - e.get("ahead", e["len"] * .55))
            if e["type"] == "wing_jet":
                y = min(wy + r + 4, GROUND - r - 5)
                d.body(curve((xa, y - r), ((xa + ln * .35, y - r * 1.3), (xa + ln * .75, y - r), (xa + ln, y - r * .55)),
                             ((xa + ln, y + r * .5),), ((xa + ln * .7, y + r), (xa + ln * .3, y + r * 1.15), (xa, y + r * .85))))
                d.thin(line((xa + 3, y - r), (xa + 3, y + r * .92)))
                d.thin(line((xa + ln * .35, y - r * 1.15), (xa + ln * .75, wy)))
            else:
                y = wy + (r * .6 if w["pos"] == "high" else -r * .1)
                d.body(curve((xa, y - r * .6), ((xa + ln * .25, y - r * 1.1), (xa + ln * .7, y - r * .7), (xa + ln, y)),
                             ((xa + ln * .7, y + r * .8), (xa + ln * .25, y + r), (xa, y + r * .6))))
                d.body(curve((xa, y - r * .6), ((xa - 8, y), (xa, y + r * .6))))
                rp = e["side_prop"]
                d.prop(line((xa - 3, y - rp), (xa - 3, min(y + rp, GROUND - 3))))
        elif e["type"] == "rear_jet":
            xa, ln, r = X(e["x"]), e["len"] * k, e["side_r"]
            y = top + h * .3
            d.body(curve((xa, y - r), ((xa + ln * .35, y - r * 1.3), (xa + ln * .75, y - r), (xa + ln, y - r * .6)),
                         ((xa + ln, y + r * .6),), ((xa + ln * .75, y + r), (xa + ln * .35, y + r * 1.3), (xa, y + r))))
            d.thin(line((xa + 3, y - r), (xa + 3, y + r)))

    # trem
    wr = gear["r"]
    mains = X(gear["main_x"])
    xs = [(mains, True)]
    if gear["type"] == "tri":
        xs.append((X(gear["nose_x"]), False))
    else:
        d.body(line((X(x1 - 10), tail_y + h * .45), (X(x1 - 4), GROUND - 3)))
        d.body(ellipse(X(x1 - 4), GROUND - 3, 3))
    for gx, is_main in xs:
        count = gear.get("bogie", 1) if is_main else 1
        centers = [gx + (i - (count - 1) / 2) * wr * 2.05 for i in range(count)]
        d.body(line((gx - (2 if gear.get("fairing") else 0), belly - 1), (gx, GROUND - wr)))
        for cx in centers:
            d.body(ellipse(cx, GROUND - wr, wr))
            d.thin(ellipse(cx, GROUND - wr, wr * .4))
            if gear.get("fairing"):
                d.body(curve((cx - wr - 4, GROUND - wr * .7), ((cx - wr, GROUND - wr * 2.5), (cx + wr, GROUND - wr * 2.2), (cx + wr + 7, GROUND - wr * .9)),
                             ((cx + wr, GROUND - wr * .5),), ((cx - wr, GROUND - wr * .5),)))
    d.add("dim", line((6, GROUND), (196, GROUND)))


# --------------------------------------------------------------------------- vista frontal
def front_view(d, c):
    w, ht, fin, gear = c["wing"], c["htail"], c["fin"], c["gear"]
    kf = 74.0 / w["span"]
    h = c["h"]
    belly = GROUND - gear["clear"]
    top = belly - h
    rx = c["front_w"] / 2
    ry = h / 2
    cy = top + ry
    dome = c.get("dome") or 0
    wy = top + 1 if w["pos"] == "high" else belly - h * .2
    dih = w.get("dihedral", 4)
    th = w.get("thick", 4)

    for sign in (1, -1):
        root = FCX + sign * rx * .8
        tip = FCX + sign * 74
        droop = w.get("anhedral", 0)
        ytip = wy - dih + droop
        if w.get("crank"):
            kx = FCX + sign * 74 * w["crank"]
            d.body(poly([(root, wy - th / 2), (kx, wy - th / 2), (tip, ytip - 1), (tip, ytip + 1), (kx, wy + th / 2), (root, wy + th / 2)]))
        else:
            d.body(poly([(root, wy - th / 2), (tip, ytip - 1), (tip, ytip + 1), (root, wy + th / 2)]))
        if w.get("winglet"):
            d.body(poly([(tip, ytip), (tip + sign * 4, ytip - 12), (tip + sign * 6, ytip - 12), (tip + sign * 2, ytip + 1)]))
        if w.get("strut"):
            d.body(line((FCX + sign * rx * .85, belly - 3), (FCX + sign * 40, wy - dih * .5 + 2)))

    # cauda
    base = top + 2 - dome
    tip_y = base - fin["h"]
    hs = ht["span"] * kf
    if c["tail"] == "V":
        for sign in (1, -1):
            d.body(poly([(FCX + sign * 3, top + 3), (FCX + sign * hs * .9, tip_y + 6), (FCX + sign * (hs * .9 + 3), tip_y + 7), (FCX + sign * 7, top + 6)]))
    else:
        d.body(poly([(FCX - 1.8, base), (FCX - .8, tip_y), (FCX + .8, tip_y), (FCX + 1.8, base)]))
        yy = tip_y + 1 if c["tail"] == "T" else cy - ry * .35
        for sign in (1, -1):
            d.body(poly([(FCX + sign * (1 if c["tail"] == "T" else rx * .85), yy - 1), (FCX + sign * hs, yy - 3),
                         (FCX + sign * hs, yy - 1.5), (FCX + sign * (1 if c["tail"] == "T" else rx * .85), yy + 1.5)]))

    # fuselagem
    if dome:
        d.body(curve((FCX - rx, cy), ((FCX - rx - 4, top - dome * 1.25), (FCX + rx + 4, top - dome * 1.25), (FCX + rx, cy)),
                     ((FCX + rx, belly + 2), (FCX - rx, belly + 2), (FCX - rx, cy))))
        d.thin(ellipse(FCX, cy, rx * .86, ry * .86))
    elif c.get("hump"):
        d.body(curve((FCX - rx, cy), ((FCX - rx, top), (FCX - rx * .6, top - c["hump"]), (FCX, top - c["hump"])),
                     ((FCX + rx * .6, top - c["hump"]), (FCX + rx, top), (FCX + rx, cy)),
                     ((FCX + rx, belly + 1), (FCX - rx, belly + 1), (FCX - rx, cy))))
    elif c.get("style") is None:
        d.body(curve((FCX - rx * .8, top), ((FCX + rx * .8, top),), ((FCX + rx * 1.05, cy), (FCX + rx, belly), (FCX, belly)),
                     ((FCX - rx, belly), (FCX - rx * 1.05, cy), (FCX - rx * .8, top))))
    else:
        d.body(ellipse(FCX, cy, rx, ry))
    d.thin(poly([(FCX - rx * .66, top + h * .26), (FCX - rx * .55, top + h * .08), (FCX + rx * .55, top + h * .08),
                 (FCX + rx * .66, top + h * .26)]))
    d.thin(line((FCX, top + h * .08), (FCX, top + h * .26)))

    for e in c["engines"]:
        if e["type"] == "nose_prop":
            py = cy + ry * .2
            r = e["prop"] * .95
            d.body(ellipse(FCX, py, 4))
            for sign in (1, -1):
                d.prop(curve((FCX, py), ((FCX + 3, py + sign * r * .6), (FCX + 1, py + sign * r)),
                             ((FCX - 3, py + sign * r * .6), (FCX, py))))
            d.thin(ellipse(FCX - rx * .45, py + 1, 2.4, 1.6))
            d.thin(ellipse(FCX + rx * .45, py + 1, 2.4, 1.6))
        elif e["type"] in ("wing_prop", "wing_jet"):
            for sign in (1, -1):
                ex = FCX + sign * e["s"] * kf
                at = wy - dih * (e["s"] / w["span"])
                r = e["side_r"]
                if e["type"] == "wing_jet":
                    ey = min(at + r + 3, GROUND - r - 4)
                    for rr in (r, r * .76, r * .22):
                        d.add("body" if rr == r else "thin", ellipse(ex, ey, rr))
                    for i in range(8):
                        a = i * math.pi / 4
                        d.thin(line((ex + math.cos(a) * r * .22, ey + math.sin(a) * r * .22),
                                    (ex + math.cos(a + .35) * r * .76, ey + math.sin(a + .35) * r * .76)))
                    d.thin(line((ex, at), (ex, ey - r)))
                else:
                    ey = at + (r * .7 if w["pos"] == "high" else 0)
                    d.body(ellipse(ex, ey, r * .85))
                    d.thin(ellipse(ex, ey, r * .25))
                    rp = e["side_prop"]
                    d.prop(line((ex, ey - rp), (ex, min(ey + rp, GROUND - 3))))
                    d.prop(line((ex - rp, ey), (ex + rp, ey)))
        elif e["type"] == "rear_jet":
            for sign in (1, -1):
                ex = FCX + sign * (rx + e["side_r"] * .9)
                d.body(ellipse(ex, top + h * .3, e["side_r"]))
                d.thin(ellipse(ex, top + h * .3, e["side_r"] * .7))

    wr = gear["r"]
    track = gear["track"]
    for sign in (1, -1):
        gx = FCX + sign * track
        d.body(line((FCX + sign * min(track, rx * .75), belly - 2), (gx, GROUND - wr)))
        if gear.get("bogie", 1) > 1:
            for dx in (-wr * .7, wr * .7):
                d.body(ellipse(gx + dx, GROUND - wr, wr * .55, wr))
        else:
            d.body(ellipse(gx, GROUND - wr, wr * .6, wr))
        if gear.get("fairing"):
            d.body(curve((gx - wr, GROUND - wr), ((gx - wr, GROUND - wr * 2.6), (gx + wr, GROUND - wr * 2.6), (gx + wr, GROUND - wr))))
    if gear["type"] == "tri":
        d.body(line((FCX, belly), (FCX, GROUND - wr)))
        d.body(ellipse(FCX, GROUND - wr, wr * .45, wr * .9))
    d.add("dim", line((FCX - 76, GROUND), (FCX + 76, GROUND)))


# --------------------------------------------------------------------------- âncoras das categorias
def anchors(c):
    x0, x1, hw = c["x0"], c["x1"], c["hw"]
    w, ht = c["wing"], c["htail"]
    e = c["engines"][0]
    if e["type"] == "nose_prop":
        ex0, ex1, ey = x0 + 6, x0 + e["len"], CY
    elif e["type"] == "rear_jet":
        ex0, ex1, ey = e["x"] + 4, e["x"] + e["len"] - 4, CY - e["s"]
    else:
        a = wing_le(w, e["s"]) - e.get("ahead", e["len"] * .55)
        ex0, ex1, ey = a + 6, a + e["len"] - 6, CY - e["s"]

    def on_wing(s_frac, chord_frac, sign):
        s = lerp(w["root"], w["span"], s_frac)
        return (lerp(wing_le(w, s), wing_te(w, s), chord_frac), CY - sign * s)

    mx = c["gear"]["main_x"]
    a = {
        "core": ((ex0 + ex1) / 2, ey),
        "oil": (ex0, ey - 14),
        "hotsection": (ex1, ey),
        "ignition": (ex1, ey + 14),
        "fuel": on_wing(.38, .45, -1),
        "lights": on_wing(.94, .4, 1),
        "wings": on_wing(.55, .4, 1),
        "controls": (ht["x"] + ht["cr"] * .6, CY - ht["span"] * .62),
        "avionics": (x0 + c["cockpit"] - 8, CY),
        "instruments": (x0 + c["cockpit"] + 12, CY - hw),
        "electrical": (x0 + c["cockpit"] + 14, CY + hw),
        "equipment": (lerp(x0 + c["cockpit"], c["aft"], .62), CY),
        "doors": (lerp(x0 + c["cockpit"], c["aft"], .75), CY + hw + 6),
        "fuselage": (c["aft"] + 20, CY),
        "gear": (mx - 14, CY + c["gear"]["top_s"] + 14),
        "tires": (mx + 8, CY + c["gear"]["top_s"] + 8),
        "brakes": (mx + 2, CY + c["gear"]["top_s"] - 10),
    }
    order = list(a)
    pos = {k: [a[k][0], a[k][1]] for k in order}
    # afasta nós que se encostam (mínimo 21 entre centros)
    for _ in range(600):
        moved = False
        for i, p in enumerate(order):
            for q in order[i + 1:]:
                dx, dy = pos[q][0] - pos[p][0], pos[q][1] - pos[p][1]
                dist = math.hypot(dx, dy)
                if dist < 21:
                    if dist < .01:
                        dx, dy, dist = 1.0, .6, math.hypot(1, .6)
                    push = (21.05 - dist) / 2
                    ux, uy = dx / dist, dy / dist
                    pos[p][0] -= ux * push
                    pos[p][1] -= uy * push
                    pos[q][0] += ux * push
                    pos[q][1] += uy * push
                    moved = True
        for p in order:
            pos[p][0] = min(346, max(14, pos[p][0]))
            pos[p][1] = min(186, max(14, pos[p][1]))
        if not moved:
            break
    pos.update(view_anchors(c))
    return {k: {"x": round(v[0], 1), "y": round(v[1], 1)} for k, v in pos.items()}


def view_anchors(c):
    """Âncoras nas vistas de baixo: trem principal na lateral e cada motor na frontal (mesmas contas de side_view/front_view)."""
    w, gear, h = c["wing"], c["gear"], c["h"]
    k = 176.0 / (c["x1"] - c["x0"])
    belly = GROUND - gear["clear"]
    top = belly - h
    pos = {"gear_side": (14 + (gear["main_x"] - c["x0"]) * k, GROUND - gear["r"])}
    kf = 74.0 / w["span"]
    wy = top + 1 if w["pos"] == "high" else belly - h * .2
    pts = []
    for e in c["engines"]:
        if e["type"] == "nose_prop":
            pts.append((FCX, top + h * .6))
            continue
        for sign in (-1, 1):
            r = e["side_r"]
            if e["type"] == "rear_jet":
                pts.append((FCX + sign * (c["front_w"] / 2 + r * .9), top + h * .3))
                continue
            at = wy - w.get("dihedral", 4) * (e["s"] / w["span"])
            if e["type"] == "wing_jet":
                y = min(at + r + 3, GROUND - r - 4)
            else:
                y = at + (r * .7 if w["pos"] == "high" else 0)
            pts.append((FCX + sign * e["s"] * kf, y))
    for i, p in enumerate(pts):
        pos["engine_front" if i == 0 else f"engine_front_{i + 1}"] = p
    return pos


# --------------------------------------------------------------------------- silhuetas
def nose(prop, ln=34, **kw):
    return dict(type="nose_prop", prop=prop, len=ln, **kw)


def wprop(s, ln, r, prop, side_r, side_prop, **kw):
    return dict(type="wing_prop", s=s, len=ln, r=r, prop=prop, side_r=side_r, side_prop=side_prop, **kw)


def wjet(s, ln, r, side_r, **kw):
    return dict(type="wing_jet", s=s, len=ln, r=r, side_r=side_r, **kw)


def rjet(x, s, ln, r, side_r):
    return dict(type="rear_jet", x=x, s=s, len=ln, r=r, side_r=side_r)


LIGHT_HIGH = dict(
    x0=56, x1=298, hw=12, nose=38, aft=160, cockpit=52, h=34, front_w=28, windows=(0, 0, 0), roof_end=158,
    engines=[nose(30, 36)],
    wing=dict(x=114, cr=46, ct=30, span=90, root=12, sweep=3, pos="high", strut=True, taper_from=.5, dihedral=4),
    htail=dict(x=262, cr=30, ct=19, span=40, root=3, sweep=10),
    fin=dict(x=238, cr=54, ct=17, sweep=38, h=34), tail="conv",
    gear=dict(type="tri", main_x=158, nose_x=76, r=6.5, clear=22, track=27, top_s=30, fairing=True))


def variant(base, **kw):
    r = json.loads(json.dumps(base))
    for k, v in kw.items():
        if isinstance(v, dict) and isinstance(r.get(k), dict):
            r[k].update(v)
        else:
            r[k] = v
    return r


SPECS = {
    "mono_asa_alta": ("Monomotor de asa alta", LIGHT_HIGH),
    "classico_bequilha": ("Clássico de bequilha", variant(
        LIGHT_HIGH, x0=68, x1=290, hw=10, h=30, front_w=22, cockpit=56, roof_end=156,
        wing=dict(x=118, cr=44, ct=40, span=90, root=10, taper_from=None, sweep=0, dihedral=2),
        htail=dict(x=258, cr=28, ct=14, span=34, sweep=10), fin=dict(x=244, cr=40, ct=22, sweep=22, h=28),
        gear=dict(type="tail", main_x=112, r=8.5, clear=24, track=30, top_s=30, fairing=False))),
    "mono_asa_baixa": ("Monomotor de asa baixa", variant(
        LIGHT_HIGH, h=30, roof_end=166,
        wing=dict(x=120, cr=52, ct=28, span=88, pos="low", strut=False, taper_from=None, sweep=10, dihedral=9),
        htail=dict(x=260, cr=32, ct=18, span=38, sweep=9),
        gear=dict(type="tri", main_x=162, nose_x=80, r=6.5, clear=20, track=28, top_s=30, fairing=True))),
    "agricola": ("Agrícola", variant(
        LIGHT_HIGH, x0=60, x1=292, hw=11, cockpit=86, roof_end=146, h=32, front_w=24,
        engines=[nose(32, 54, exhaust=True)],
        wing=dict(x=112, cr=48, ct=46, span=92, pos="low", strut=False, taper_from=None, sweep=0, dihedral=8),
        htail=dict(x=258, cr=30, ct=20, span=38, sweep=6),
        gear=dict(type="tail", main_x=120, r=9, clear=24, track=34, top_s=34, fairing=False))),
    "bimotor": ("Bimotor a pistão", variant(
        LIGHT_HIGH, x0=36, x1=312, hw=12, nose=60, aft=186, cockpit=70, h=32, front_w=28, style="turbo", windows=(6, 126, 196),
        engines=[wprop(40, 70, 9.5, 24, 8, 21, ahead=34)],
        wing=dict(x=136, cr=54, ct=24, span=90, pos="low", strut=False, taper_from=None, sweep=16, dihedral=8),
        htail=dict(x=266, cr=34, ct=14, span=44, sweep=24), fin=dict(x=244, cr=60, ct=18, sweep=46, h=38),
        gear=dict(type="tri", main_x=178, nose_x=66, r=6.5, clear=22, track=38, top_s=40, fairing=False))),
    "turbo_mono_baixa": ("Turbo-hélice monomotor de asa baixa", variant(
        LIGHT_HIGH, x0=44, x1=306, hw=13, nose=56, aft=190, cockpit=82, h=34, front_w=30, style="turbo", windows=(6, 130, 200),
        engines=[nose(30, 54, exhaust=True)], doors=[186],
        wing=dict(x=130, cr=50, ct=22, span=90, pos="low", strut=False, taper_from=None, sweep=14, dihedral=10, winglet=True),
        htail=dict(x=282, cr=24, ct=13, span=36, sweep=12), tail="T", fin=dict(x=244, cr=62, ct=22, sweep=40, h=40),
        gear=dict(type="tri", main_x=176, nose_x=70, r=6.5, clear=21, track=34, top_s=36, fairing=False))),
    "turbo_mono_alta": ("Turbo-hélice monomotor de asa alta", variant(
        LIGHT_HIGH, x0=46, x1=306, hw=14, nose=44, aft=200, cockpit=68, h=40, front_w=34, style="turbo", windows=(7, 124, 208),
        engines=[nose(32, 46, exhaust=True)], doors=[196],
        wing=dict(x=122, cr=46, ct=30, span=92, root=14, taper_from=.35, sweep=6, dihedral=5),
        htail=dict(x=268, cr=32, ct=20, span=42, sweep=10), fin=dict(x=240, cr=62, ct=22, sweep=44, h=40),
        gear=dict(type="tri", main_x=170, nose_x=76, r=7.5, clear=24, track=34, top_s=34, fairing=False))),
    "turbo_bi_baixa": ("Turbo-hélice bimotor de asa baixa", variant(
        LIGHT_HIGH, x0=30, x1=318, hw=13, nose=56, aft=206, cockpit=58, h=34, front_w=30, style="turbo", windows=(8, 108, 206),
        engines=[wprop(38, 78, 10, 26, 8.5, 23, ahead=42)], doors=[212],
        wing=dict(x=138, cr=48, ct=22, span=92, pos="low", strut=False, taper_from=None, sweep=10, dihedral=9),
        htail=dict(x=294, cr=24, ct=13, span=42, sweep=14), tail="T", fin=dict(x=254, cr=64, ct=22, sweep=44, h=40),
        gear=dict(type="tri", main_x=172, nose_x=64, r=6.5, clear=22, track=37, top_s=38, fairing=False))),
    "turbo_bi_alta": ("Turbo-hélice utilitário de asa alta", variant(
        LIGHT_HIGH, x0=34, x1=312, hw=14, nose=40, aft=214, cockpit=34, h=38, front_w=32, style="turbo", windows=(9, 100, 214),
        engines=[wprop(34, 64, 8.5, 25, 8, 21, ahead=34)], doors=[220],
        wing=dict(x=138, cr=40, ct=34, span=92, root=14, strut=True, taper_from=None, sweep=2, dihedral=3),
        htail=dict(x=274, cr=32, ct=22, span=46, sweep=6), fin=dict(x=248, cr=62, ct=26, sweep=40, h=42),
        gear=dict(type="tri", main_x=172, nose_x=62, r=7, clear=22, track=30, top_s=30, fairing=False))),
    "turbo_regional": ("Turbo-hélice regional", variant(
        LIGHT_HIGH, x0=24, x1=322, hw=13, nose=40, aft=230, cockpit=26, h=34, front_w=32, style="airliner", windows=(18, 74, 232),
        engines=[wprop(40, 90, 9, 28, 8.5, 24, ahead=46)], doors=[64, 238],
        wing=dict(x=150, cr=36, ct=18, span=94, root=13, strut=False, taper_from=.35, sweep=8, dihedral=3, thick=4),
        htail=dict(x=298, cr=24, ct=13, span=42, sweep=12), tail="T", fin=dict(x=254, cr=66, ct=22, sweep=46, h=42),
        gear=dict(type="tri", main_x=176, nose_x=56, r=5.5, clear=15, track=24, top_s=24, bogie=2, fairing=False))),
    "cargueiro_militar": ("Cargueiro quadrimotor turbo-hélice", variant(
        LIGHT_HIGH, x0=26, x1=322, hw=19, nose=42, aft=214, cockpit=28, h=46, front_w=44, style="airliner", windows=(3, 78, 100), tail_y=.05,
        engines=[wprop(35, 52, 7, 17, 7, 17, ahead=34), wprop(60, 48, 6.5, 17, 6.5, 17, ahead=32)], doors=[70],
        wing=dict(x=132, cr=46, ct=18, span=94, root=19, strut=False, taper_from=None, sweep=26, dihedral=0, anhedral=5, thick=5, winglet=True),
        htail=dict(x=286, cr=30, ct=14, span=52, sweep=22), tail="T", fin=dict(x=244, cr=70, ct=26, sweep=48, h=40),
        gear=dict(type="tri", main_x=172, nose_x=60, r=6, clear=13, track=22, top_s=22, bogie=3, fairing=False))),
    "jato_executivo": ("Jato executivo", variant(
        LIGHT_HIGH, x0=30, x1=318, hw=11, nose=66, aft=222, cockpit=56, h=30, front_w=26, style="bizjet", windows=(7, 112, 200),
        engines=[rjet(214, 25, 50, 9, 9)], doors=[96],
        wing=dict(x=142, cr=52, ct=15, span=86, root=11, pos="low", strut=False, taper_from=None, sweep=38, dihedral=8, winglet=True),
        htail=dict(x=296, cr=24, ct=11, span=38, sweep=18), tail="T", fin=dict(x=244, cr=66, ct=22, sweep=52, h=38),
        gear=dict(type="tri", main_x=182, nose_x=62, r=5.5, clear=17, track=26, top_s=28, bogie=1, fairing=False))),
    "jato_corredor_unico": ("Jato de um corredor", variant(
        LIGHT_HIGH, x0=22, x1=328, hw=12, nose=44, aft=232, cockpit=28, h=30, front_w=30, style="airliner", windows=(24, 62, 250),
        engines=[wjet(36, 46, 9.5, 9.5, ahead=24)], doors=[48, 150, 256],
        wing=dict(x=124, cr=66, ct=15, span=92, root=12, pos="low", strut=False, taper_from=None, kink=.32, sweep=66, dihedral=10, winglet=True, fairings=[.2, .45, .66]),
        htail=dict(x=274, cr=36, ct=11, span=42, sweep=32), fin=dict(x=250, cr=62, ct=18, sweep=50, h=42),
        gear=dict(type="tri", main_x=176, nose_x=52, r=5.5, clear=18, track=28, top_s=26, bogie=2, fairing=False))),
    "jato_widebody": ("Jato de fuselagem larga", variant(
        LIGHT_HIGH, x0=20, x1=330, hw=14, nose=46, aft=236, cockpit=26, h=34, front_w=36, style="airliner", windows=(30, 58, 256),
        engines=[wjet(40, 52, 11, 11, ahead=28)], doors=[44, 110, 190, 260],
        wing=dict(x=112, cr=76, ct=14, span=94, root=14, pos="low", strut=False, taper_from=None, kink=.32, sweep=88, dihedral=12, winglet=True, fairings=[.18, .36, .54, .7]),
        htail=dict(x=270, cr=40, ct=11, span=46, sweep=40), fin=dict(x=248, cr=66, ct=18, sweep=54, h=42),
        gear=dict(type="tri", main_x=176, nose_x=52, r=5.5, clear=19, track=30, top_s=28, bogie=3, fairing=False))),
    "jumbo": ("Quadrimotor de dois andares", variant(
        LIGHT_HIGH, x0=18, x1=332, hw=14, nose=42, aft=240, cockpit=34, h=32, front_w=34, style="airliner", windows=(32, 58, 258), hump=9,
        engines=[wjet(35, 34, 7.5, 7.5, ahead=22), wjet(61, 32, 7, 7, ahead=22)], doors=[46, 112, 196, 262],
        wing=dict(x=108, cr=80, ct=14, span=94, root=14, pos="low", strut=False, taper_from=None, kink=.34, sweep=94, dihedral=11, fairings=[.16, .32, .48, .64, .78]),
        htail=dict(x=270, cr=42, ct=11, span=48, sweep=42), fin=dict(x=246, cr=68, ct=20, sweep=56, h=40),
        gear=dict(type="tri", main_x=178, nose_x=50, r=5, clear=17, track=26, top_s=26, bogie=4, fairing=False))),
    "beluga": ("Cargueiro Beluga", variant(
        LIGHT_HIGH, x0=24, x1=328, hw=14, nose=44, aft=236, cockpit=24, h=28, front_w=34, style="airliner", windows=(0, 60, 250), dome=17,
        bulge=9, nose_drop=.55,
        engines=[wjet(40, 48, 10.5, 9, ahead=26)], doors=[],
        wing=dict(x=122, cr=70, ct=14, span=92, root=14, pos="low", strut=False, taper_from=None, kink=.32, sweep=76, dihedral=10, winglet=True, fairings=[.2, .4, .6]),
        htail=dict(x=274, cr=36, ct=14, span=46, sweep=30), fin=dict(x=256, cr=58, ct=22, sweep=38, h=26),
        gear=dict(type="tri", main_x=176, nose_x=52, r=5, clear=15, track=28, top_s=28, bogie=3, fairing=False))),
}
SPECS["cauda_v"] = ("Monomotor de cauda em V", variant(
    SPECS["mono_asa_baixa"][1], tail="V", fin=dict(x=246, cr=40, ct=16, sweep=30, h=30), htail=dict(x=262, cr=34, ct=16, span=40, sweep=18)))

BASE = SPECS["mono_asa_alta"][1]
SPECS["classico_bequilha"] = ("Clássico de bequilha", variant(
    SPECS["classico_bequilha"][1], wing=dict(round=True, ct=44), htail=dict(round=True, cr=30, span=34), fin=dict(round=True, ct=16, sweep=22)))
SPECS["cub_triciclo"] = ("Cub de triciclo", variant(
    SPECS["classico_bequilha"][1], gear=dict(type="tri", main_x=146, nose_x=82, r=9, clear=25, track=31, top_s=30, fairing=False)))
SPECS["ultraleve_composto"] = ("Ultraleve composto", variant(
    BASE, x0=66, x1=294, hw=13, style="pod_boom", cockpit=44, h=34, front_w=30,
    engines=[nose(28, 30)],
    wing=dict(x=122, cr=40, ct=28, span=90, root=12, strut=False, taper_from=.12, sweep=3, dihedral=3),
    htail=dict(x=264, cr=24, ct=19, span=36, sweep=3), fin=dict(x=248, cr=38, ct=20, sweep=22, h=32),
    gear=dict(type="tri", main_x=160, nose_x=92, r=6, clear=19, track=26, top_s=26, fairing=True)))
SPECS["turbo_mono_alta"] = ("Turbo-hélice monomotor de asa alta", variant(
    SPECS["turbo_mono_alta"][1], nose=52, pod=[108, 214], windows=(6, 130, 200), htail=dict(x=266, cr=34, ct=22, span=44, sweep=9),
    wing=dict(x=124, cr=42, ct=28, span=93, taper_from=.4, sweep=5)))
SPECS["turbo_bi_alta"] = ("Utilitário bimotor de asa alta", variant(
    SPECS["turbo_bi_alta"][1], x0=30, nose=62, cockpit=44, nose_drop=.72, windows=(8, 110, 212),
    engines=[wprop(34, 56, 7.5, 26, 7.5, 22, ahead=32)],
    wing=dict(x=140, cr=38, ct=36, span=93, round=False),
    htail=dict(x=278, cr=28, ct=26, span=48, sweep=1), fin=dict(x=246, cr=64, ct=30, sweep=40, h=46)))
SPECS["regional_eletrico"] = ("Regional elétrico de quatro motores", variant(
    SPECS["turbo_regional"][1], x0=26, x1=320, hw=13, aft=220, windows=(14, 70, 214), tail="conv", doors=[62, 224],
    engines=[wprop(30, 44, 5.5, 15, 5.5, 15, ahead=30), wprop(58, 40, 5, 15, 5, 15, ahead=28)],
    wing=dict(x=142, cr=36, ct=16, span=94, root=13, strut=True, taper_from=.2, sweep=8, dihedral=3, winglet=True),
    htail=dict(x=286, cr=28, ct=22, span=46, sweep=5), fin=dict(x=248, cr=62, ct=24, sweep=42, h=40),
    gear=dict(type="tri", main_x=170, nose_x=60, r=5.5, clear=16, track=24, top_s=24, bogie=2, fairing=False)))

LOW = SPECS["mono_asa_baixa"][1]
SPECS["piper_pa28"] = ("Monomotor de asa baixa com estabilizador reto", variant(
    LOW, x0=58, x1=296, wing=dict(x=122, cr=54, ct=28, span=91, taper_from=.46, sweep=14, dihedral=10),
    htail=dict(x=264, cr=24, ct=22, span=46, sweep=2), fin=dict(x=244, cr=46, ct=17, sweep=32, h=32), windows=(0, 0, 0)))
SPECS["robin_dr400"] = ("Monomotor de asa dobrada", variant(
    LOW, x0=56, x1=294, roof_end=170, cockpit=50,
    wing=dict(x=118, cr=46, ct=20, span=91, taper_from=.52, sweep=17, dihedral=16, crank=.52),
    htail=dict(x=262, cr=30, ct=28, span=48, sweep=2), fin=dict(x=244, cr=46, ct=16, sweep=28, h=32)))
SPECS["cauda_v"] = ("Monomotor de cauda em V", variant(
    SPECS["cauda_v"][1], wing=dict(x=120, cr=54, ct=24, span=92, sweep=13, dihedral=9),
    htail=dict(x=254, cr=36, ct=18, span=44, sweep=26), fin=dict(x=244, cr=48, ct=18, sweep=26, h=32)))
SPECS["turbo_mono_baixa"] = ("Turbo-hélice monomotor de asa baixa", variant(
    SPECS["turbo_mono_baixa"][1], x0=46, x1=302, hw=13, nose=62, aft=186, cockpit=80, windows=(5, 126, 190), doors=[116, 192],
    wing=dict(x=132, cr=42, ct=19, span=91, sweep=15, dihedral=9, winglet=True),
    htail=dict(x=284, cr=24, ct=13, span=45, sweep=13), fin=dict(x=240, cr=64, ct=20, sweep=44, h=42)))
SPECS["jato_executivo"] = ("Jato executivo", variant(
    SPECS["jato_executivo"][1], x0=28, x1=320, hw=12, nose=62, aft=224, windows=(7, 108, 196),
    wing=dict(x=146, cr=48, ct=17, span=90, root=12, sweep=30, kink=.34, kink_dx=3, dihedral=8, winglet=False),
    engines=[rjet(210, 26, 52, 10, 9.5)], htail=dict(x=296, cr=26, ct=11, span=42, sweep=20), fin=dict(x=240, cr=72, ct=22, sweep=56, h=42)))
SPECS["turbo_bi_baixa"] = ("Turbo-hélice bimotor de asa baixa", variant(
    SPECS["turbo_bi_baixa"][1], x0=30, x1=316, hw=13, nose=60, aft=210,
    engines=[wprop(34, 92, 9.5, 27, 8.5, 23, ahead=50)],
    wing=dict(x=146, cr=44, ct=18, span=93, root=12, taper_from=.34, sweep=8, dihedral=9),
    htail=dict(x=290, cr=24, ct=12, span=46, sweep=20), fin=dict(x=246, cr=70, ct=22, sweep=52, h=42)))

MODELS = {
    "Cessna C152": "mono_asa_alta", "C172SP G1000": "mono_asa_alta", "Cessna 207T Stationair": "mono_asa_alta", "Flight Design CT": "ultraleve_composto",
    "Piper J-3 Cub": "classico_bequilha", "NXCub": "cub_triciclo", "CAP-4": "classico_bequilha",
    "Piper PA28-236 Dakota": "piper_pa28", "Robin DR400": "robin_dr400", "Beechcraft Bonanza": "mono_asa_baixa",
    "Beechcraft Bonanza G36": "mono_asa_baixa", "C400 Corvalis": "mono_asa_baixa", "Cirrus SR22": "mono_asa_baixa", "Diamond DA40NG": "mono_asa_baixa",
    "Beechcraft Bonanza V35": "cauda_v",
    "Cessna 188 AGTruck": "agricola",
    "Beechcraft Baron G58": "bimotor", "Diamond DA62": "bimotor", "Cessna 404 Titan": "bimotor",
    "Asobo TBM 930": "turbo_mono_baixa", "PC-12 NGX": "turbo_mono_baixa",
    "C208B": "turbo_mono_alta",
    "Beechcraft King Air": "turbo_bi_baixa", "Beechcraft King Air C90GTx": "turbo_bi_baixa", "Beechcraft King Air 250": "turbo_bi_baixa",
    "DHC-6-300 Twin": "turbo_bi_alta", "Cessna 408 SkyCourier": "turbo_bi_alta", "ES30": "regional_eletrico",
    "ATR 42-600": "turbo_regional", "ATR 72-600": "turbo_regional",
    "A400M": "cargueiro_militar",
    "Cessna Citation CJ4": "jato_executivo", "Cessna Citation Longitude": "jato_executivo", "Pilatus PC-24": "jato_executivo",
    "A320neo": "jato_corredor_unico", "A321": "jato_corredor_unico", "Airbus A321LR": "jato_corredor_unico", "737 Max 8": "jato_corredor_unico",
    "A330-200": "jato_widebody", "Airbus A330-300": "jato_widebody", "A310": "jato_widebody", "Boeing 787-10 Dreamliner": "jato_widebody",
    "747-8i": "jumbo", "Boeing 747-400": "jumbo", "Boeing 747-400 Global Supertanker": "jumbo",
    "A330-BelugaXL": "beluga",
}


def build(spec):
    d = Drawing()
    top_view(d, spec)
    side_view(d, spec)
    front_view(d, spec)
    return d.items


def main(path):
    out = {"canvas": {"width": 360, "height": 300},
           "models": MODELS,
           "blueprints": [{"id": k, "name": n, "anchors": anchors(s), "shapes": build(s)} for k, (n, s) in SPECS.items()]}
    with open(path, "w", encoding="utf-8", newline="\n") as fh:
        json.dump(out, fh, ensure_ascii=False, separators=(",", ":"))
    print(len(out["blueprints"]), "silhuetas;", len(MODELS), "modelos")


if __name__ == "__main__":
    main(sys.argv[1])
