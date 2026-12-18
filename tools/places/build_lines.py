"""Monta Data/places/infra_lines.json: traçados reais de ferrovias, linhas de transmissão e dutos (missão inspecao_linhas).

Fontes abertas (nada inventado):
  - Traçados: OpenStreetMap (ODbL), lidos dos arquivos GeoParquet públicos da Overture Maps, que filtram por coluna
    no servidor (o planeta inteiro do OSM teria ~85 GB; a Overpass pública não aceita extração em massa).
  - Relevo: GMTED2010, máximo por célula de 30" (USGS/NGA, domínio público).

Uso (ambiente virtual fora do repositório, com: pip install duckdb shapely numpy rasterio):
  python tools/places/build_lines.py --cache <pasta fora do repositório> [--release 2026-12-16.0]
         [--bbox O,S,L,N] [--out <arquivo>] [--coverage <little_navmap_msfs24.sqlite>]
Extrato e relevo já presentes na pasta de cache são reaproveitados. Com --bbox (amostra) informe também --out.

Processamento: emenda os segmentos do mesmo tipo que se tocam e seguem em frente, descarta paralelas a menos de
0,5 NM de um traçado já aceito, guarda só traçados com 15 NM ou mais e simplifica com tolerância de 0,1 NM.

Formato: cada traçado é uma string no algoritmo "encoded polyline" com três valores por vértice, em diferenças:
latitude e longitude (milésimos de grau) e o maior terreno (centenas de ft, arredondado para cima) entre o vértice e o
próximo. Nenhum trecho passa de 5 NM.
"""
import argparse
import json
import math
import os
import shutil
import sqlite3
import sys
import time
import urllib.request
from collections import defaultdict
from concurrent.futures import ThreadPoolExecutor

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT = os.path.join(ROOT, "src", "FlightCareer.Infrastructure", "Data", "places", "infra_lines.json")
DEM_URL = ("https://edcintl.cr.usgs.gov/downloads/sciweb1/shared/topo/downloads/GMTED/Grid_ZipFiles/mx30_grd.zip")

MIN_TRACE_NM = 15.0     # 6 pontos a 3 NM
PARALLEL_NM = 0.5
SIMPLIFY_NM = 0.1
MAX_SEGMENT_NM = 5.0
MIN_VOLTAGE = 60000     # abaixo disso é rede de distribuição
KINDS = ("ferrovia", "linha de transmissão", "gasoduto", "oleoduto")


def log(msg):
    print(f"[{time.strftime('%H:%M:%S')}] {msg}", file=sys.stderr, flush=True)


# ---------- extração ----------

def connect():
    import duckdb
    con = duckdb.connect()
    con.execute("install httpfs; load httpfs; install spatial; load spatial; set s3_region='us-west-2'; "
                "set memory_limit='3GB'; set threads=4; set preserve_insertion_order=false")
    return con


def fetch_part(query, path, retries=8):
    """Um arquivo de origem por vez: queda de rede só repete este pedaço, e nova execução retoma do que falta."""
    if os.path.exists(path):
        return
    for attempt in range(retries):
        con = connect()
        try:
            con.execute(f"copy ({query}) to '{path}.part' (format parquet, compression zstd)")
            con.close()
            os.replace(path + ".part", path)
            return
        except Exception as ex:  # rede instável: registra e tenta de novo
            con.close()
            log(f"  {os.path.basename(path)}: {str(ex)[:120]}; nova tentativa em {15 * (attempt + 1)} s")
            time.sleep(15 * (attempt + 1))
    raise RuntimeError(f"não foi possível baixar {path}")


def extract(cache, release, bbox):
    tag = release if bbox is None else release + "_" + "_".join(f"{v:g}" for v in bbox)
    paths = {k: os.path.join(cache, f"{k}_{tag}.parquet").replace("\\", "/") for k in ("infra", "rail")}
    root = f"s3://overturemaps-us-west-2/release/{release}"
    where = "true" if bbox is None else (f"bbox.xmin between {bbox[0]} and {bbox[2]} "
                                         f"and bbox.ymin between {bbox[1]} and {bbox[3]}")
    queries = {
        "infra": f"""select class, map_extract_value(source_tags, 'voltage') voltage,
                       map_extract_value(source_tags, 'substance') substance,
                       map_extract_value(source_tags, 'usage') usage,
                       map_extract_value(source_tags, 'location') loc, st_aswkb(geometry) g
                     from read_parquet('{root}/theme=base/type=infrastructure/*')
                     where {where} and (class = 'power_line' or (class = 'pipeline'
                       and map_extract_value(source_tags, 'substance') is not null))""",
        "rail": f"""select class, rail_flags::varchar flags, st_aswkb(geometry) g
                    from read_parquet('{root}/theme=transportation/type=segment/*')
                    where {where} and subtype = 'rail'
                      and class in ('standard_gauge', 'narrow_gauge', 'broad_gauge', 'unknown')""",
    }
    folders = {"infra": "theme=base/type=infrastructure", "rail": "theme=transportation/type=segment"}
    for key, path in paths.items():
        if os.path.exists(path):
            continue
        con = connect()
        sources = [r[0] for r in con.execute(f"select file from glob('{root}/{folders[key]}/*') order by 1").fetchall()]
        con.close()
        if not sources:
            raise RuntimeError(f"edição {release} da Overture sem arquivos de {key} (só as últimas ficam no ar)")
        log(f"Overture {release}: {key}, {len(sources)} arquivos")
        parts = path[:-len(".parquet")] + "_partes"
        os.makedirs(parts, exist_ok=True)
        with ThreadPoolExecutor(max_workers=3) as pool:
            list(pool.map(lambda x: fetch_part(queries[key].replace(f"{root}/{folders[key]}/*", x[1]),
                                               f"{parts}/{x[0]:04d}.parquet"), enumerate(sources)))
        con = connect()
        con.execute(f"copy (select * from '{parts}/*.parquet') to '{path}.part' (format parquet, compression zstd)")
        con.close()
        os.replace(path + ".part", path)
        shutil.rmtree(parts)
        log(f"  {os.path.getsize(path) // 2**20} MB")
    return paths


def max_voltage(text):
    values = [int(v) for v in (text or "").replace(",", ";").split(";") if v.strip().isdigit()]
    return max(values) if values else None


def load(paths):
    """{tipo: [WKB]} só com o que é visível ou tem faixa no terreno e está em uso."""
    import duckdb
    con = duckdb.connect()
    groups = defaultdict(list)
    for cls, voltage, substance, usage, loc, g in con.execute(f"select * from '{paths['infra']}'").fetchall():
        if cls == "power_line":
            v = max_voltage(voltage)
            if (v is None or v >= MIN_VOLTAGE) and loc not in ("underground", "underwater", "indoor"):
                groups["linha de transmissão"].append(bytes(g))
            continue
        if loc and ("underwater" in loc or loc == "indoor"):
            continue
        s = (substance or "").lower()
        if s in ("gas", "natural_gas", "natural gas"):
            groups["gasoduto"].append(bytes(g))
        elif s in ("oil", "fuel", "crude_oil", "petroleum"):
            groups["oleoduto"].append(bytes(g))
    for _cls, flags, g in con.execute(f"select * from '{paths['rail']}'").fetchall():
        if not flags or not any(x in flags for x in ("abandoned", "disused", "under_construction")):
            groups["ferrovia"].append(bytes(g))
    con.close()
    return groups


# ---------- geometria ----------

def seg_nm(c):
    """Comprimento de cada segmento (NM); c = [[lon, lat], ...]."""
    d = np.diff(c, axis=0)
    mid = np.radians((c[1:, 1] + c[:-1, 1]) / 2)
    return np.hypot(d[:, 0] * np.cos(mid), d[:, 1]) * 60.0


def weld(lines):
    """Emenda segmentos que compartilham a ponta, escolhendo em cada nó o par mais alinhado (desvio até 60°)."""
    nodes = defaultdict(list)
    for i, c in enumerate(lines):
        for end, p, q in ((0, c[0], c[1]), (1, c[-1], c[-2])):
            ang = math.atan2(q[1] - p[1], (q[0] - p[0]) * math.cos(math.radians(p[1])))
            nodes[(round(p[0] * 1e5), round(p[1] * 1e5))].append((i, end, ang))
    link = {}
    for ends in nodes.values():
        if len(ends) < 2:
            continue
        pairs = []
        for a in range(len(ends)):
            for b in range(a + 1, len(ends)):
                if ends[a][0] != ends[b][0]:
                    turn = abs(math.remainder(ends[a][2] - ends[b][2] - math.pi, 2 * math.pi))
                    if turn <= math.radians(60):
                        pairs.append((turn, a, b))
        used = set()
        for _t, a, b in sorted(pairs):
            if a not in used and b not in used:
                used |= {a, b}
                link[ends[a][:2]] = ends[b][:2]
                link[ends[b][:2]] = ends[a][:2]
    done = np.zeros(len(lines), bool)
    for start in range(len(lines)):
        if done[start]:
            continue
        # volta até uma ponta livre (ou até fechar o anel) e depois percorre
        i, end = start, 0
        while (i, end) in link:
            j, jend = link[(i, end)]
            if j == start:
                break
            i, end = j, 1 - jend
        chain = []
        while not done[i]:
            done[i] = True
            c = lines[i] if end == 0 else lines[i][::-1]
            chain.append(c if not chain else c[1:])
            nxt = link.get((i, 1 - end))
            if nxt is None:
                break
            i, end = nxt
        yield np.concatenate(chain)


def densify(c, step):
    s = seg_nm(c)
    n = np.maximum(1, np.ceil(s / step)).astype(int)
    if n.max(initial=1) == 1:
        return c
    idx = np.repeat(np.arange(len(n)), n)
    t = (np.arange(len(idx)) - np.repeat(np.cumsum(n) - n, n)) / n[idx]
    return np.vstack([c[idx] + (c[idx + 1] - c[idx]) * t[:, None], c[-1:]])


def drop_parallels(chains):
    """Do mais longo para o mais curto: mantém só as partes de 15 NM ou mais fora da faixa de um traçado já aceito."""
    cells = set()
    size = PARALLEL_NM / 60.0
    rows = 1 << 20

    def keys(c, di=0, dj=0):
        i = np.floor(c[:, 1] / size).astype(np.int64)
        lat_c = np.radians((i + 0.5) * size)
        j = np.floor(c[:, 0] * np.maximum(0.05, np.cos(lat_c)) / size).astype(np.int64)
        return (i + di + 200000) * rows + (j + dj + 200000)

    for c in chains:
        dense = densify(c, PARALLEL_NM / 2)
        covered = np.zeros(len(dense), bool)
        for di in (-1, 0, 1):
            for dj in (-1, 0, 1):
                covered |= np.fromiter((k in cells for k in keys(dense, di, dj).tolist()), bool, len(dense))
        # paralela só quando dura: cruzamentos (até ~2 NM cobertos) não cortam o traçado
        edges = np.flatnonzero(np.diff(np.concatenate([[0], covered.view(np.int8), [0]])))
        cum = np.concatenate([[0], np.cumsum(seg_nm(dense))])
        for a, b in zip(edges[::2], edges[1::2]):
            if cum[b - 1] - cum[a] < 2.0 and a > 0 and b < len(dense):
                covered[a:b] = False
        free = np.flatnonzero(np.diff(np.concatenate([[0], (~covered).view(np.int8), [0]])))
        for a, b in zip(free[::2], free[1::2]):
            if cum[b - 1] - cum[a] >= MIN_TRACE_NM:
                part = dense[a:b]
                cells.update(keys(part).tolist())
                yield part


def build_kind(wkbs):
    import shapely
    geoms = shapely.get_parts(shapely.from_wkb(wkbs))
    geoms = geoms[shapely.get_type_id(geoms) == 1]
    geoms = shapely.simplify(geoms, 0.0003, preserve_topology=False)
    coords, idx = shapely.get_coordinates(geoms, return_index=True)
    lines = [c for c in np.split(coords, np.flatnonzero(np.diff(idx)) + 1) if len(c) >= 2]
    chains = [(seg_nm(c).sum(), c) for c in weld(lines)]
    chains = sorted((x for x in chains if x[0] >= MIN_TRACE_NM), key=lambda x: (-x[0], x[1][0, 0], x[1][0, 1]))
    traces = []
    for part in drop_parallels([c for _l, c in chains]):
        k = math.cos(math.radians(part[:, 1].mean()))
        simple = shapely.get_coordinates(shapely.simplify(
            shapely.linestrings(part * [k, 1.0]), SIMPLIFY_NM / 60.0, preserve_topology=False)) / [k, 1.0]
        traces.append(densify(simple, MAX_SEGMENT_NM))
    return traces


# ---------- relevo ----------

def open_dem(cache):
    import rasterio
    path = os.path.join(cache, "dem", "mx30_grd.zip")
    if not os.path.exists(path):
        os.makedirs(os.path.dirname(path), exist_ok=True)
        log("GMTED2010 (249 MB)")
        urllib.request.urlretrieve(DEM_URL, path + ".part")
        os.replace(path + ".part", path)
    return rasterio.open(f"zip://{path}!/mx30_grd/hdr.adf".replace("\\", "/"))


def ground_ft100(traces, dem):
    """Maior terreno (centenas de ft, para cima) entre cada vértice e o próximo."""
    data = dem.read(1)
    inv = ~dem.transform
    dense, owner = [], []
    for c in traces:
        s = seg_nm(c)
        n = np.maximum(1, np.ceil(s / 0.25)).astype(int)
        idx = np.repeat(np.arange(len(n)), n)
        t = (np.arange(len(idx)) - np.repeat(np.cumsum(n) - n, n)) / n[idx]
        pts = np.vstack([c[idx] + (c[idx + 1] - c[idx]) * t[:, None], c[-1:]])
        col = np.clip(np.floor(inv.a * pts[:, 0] + inv.c).astype(int), 0, data.shape[1] - 1)
        row = np.clip(np.floor(inv.e * pts[:, 1] + inv.f).astype(int), 0, data.shape[0] - 1)
        h = data[row, col].astype(float)
        h[(h < -500) | (h > 9000)] = 0.0   # mar e sem dado
        seg = np.concatenate([idx, [len(c) - 1]])
        top = np.full(len(c), -1e9)
        np.maximum.at(top, seg, h)
        np.maximum.at(top, np.maximum(0, idx), h[1:])  # inclui o fim do trecho
        dense.append(np.ceil(top * 3.28084 / 100.0 - 1e-9).astype(int))
    return dense


# ---------- gravação ----------

def encode(c, elev):
    out = []
    prev = (0, 0, 0)
    vals = np.column_stack([np.round(c[:, 1] * 1000), np.round(c[:, 0] * 1000), elev]).astype(int).tolist()
    for cur in vals:
        for p, v in zip(prev, cur):
            d = v - p
            d = ~(d << 1) if d < 0 else d << 1
            while d >= 0x20:
                out.append(chr((0x20 | (d & 0x1F)) + 63))
                d >>= 5
            out.append(chr(d + 63))
        prev = cur
    return "".join(out)


def write(path, release, result):
    doc = {"version": 1, "generatedBy": "tools/places/build_lines.py",
           "note": "© OpenStreetMap contributors (ODbL), via Overture Maps " + release +
                   "; terreno do GMTED2010 (USGS). Formato descrito no script.",
           "lines": [{"k": kind, "t": [encode(c, e) for c, e in zip(traces, elev)]}
                     for kind, (traces, elev) in result.items()]}
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(doc, f, ensure_ascii=False, indent=0, separators=(",", ":"))
        f.write("\n")


# ---------- cobertura (mesmos limites do gerador) ----------

def coverage(result, lnm, bbox, margin=0.7, start_nm=25.0):
    """Percentual de aeródromos com pelo menos um trecho de 15 NM começando a 3–25 NM, total 40–200 NM."""
    con = sqlite3.connect(f"file:{lnm}?mode=ro", uri=True)
    con.text_factory = lambda b: b.decode("utf-8", "replace")
    b = bbox or (-180, -90, 180, 90)
    m = margin if bbox else 0
    rows = con.execute("select ident, laty, lonx, longest_runway_length from airport where longest_runway_length > 0 "
                       "and lonx between ? and ? and laty between ? and ?",
                       (b[0] + m, b[2] - m, b[1] + m, b[3] - m)).fetchall()
    con.close()
    grid = defaultdict(list)
    for kind, (traces, elev) in result.items():
        for c, e in zip(traces, elev):
            cum = np.concatenate([[0], np.cumsum(seg_nm(c))])
            for i in range(len(c)):
                grid[(math.floor(c[i, 1]), math.floor(c[i, 0]))].append((kind, c, e, cum, i))
    stats = defaultdict(lambda: [0, 0, 0, defaultdict(int)])
    for _ident, lat, lon, rwy in rows:
        k = max(0.05, math.cos(math.radians(lat)))
        span = math.ceil(start_nm / 60 / k)
        ok, flat = set(), set()
        for ci in range(math.floor(lat) - 1, math.floor(lat) + 2):
            for cj in range(math.floor(lon) - span, math.floor(lon) + span + 1):
                for kind, c, e, cum, i in grid.get((ci, cj), ()):
                    if kind in flat:
                        continue
                    d1 = math.hypot((c[i, 0] - lon) * k, c[i, 1] - lat) * 60
                    if not 3 <= d1 <= start_nm:
                        continue
                    for sign in (1, -1):
                        for path in (15, 30, 60):
                            j = int(np.searchsorted(cum, cum[i] + sign * path))
                            if j <= 0 or j >= len(c):
                                continue
                            d2 = math.hypot((c[j, 0] - lon) * k, c[j, 1] - lat) * 60
                            if 40 <= d1 + path + d2 <= 200:
                                ok.add(kind)
                                z = e[min(i, j):max(i, j)]
                                if z.max() - z.min() <= 15:
                                    flat.add(kind)
        for group in ("todos", "pista >= 4000 ft" if rwy >= 4000 else "pista < 4000 ft"):
            s = stats[group]
            s[0] += 1
            s[1] += bool(ok)
            s[2] += bool(flat)
            for kind in ok:
                s[3][kind] += 1
    for group, (n, any_, flat_, by) in sorted(stats.items()):
        log(f"cobertura {group}: {n} aeródromos, {100 * any_ / n:.0f}% com linha, {100 * flat_ / n:.0f}% com relevo "
            f"até 1.500 ft | " + ", ".join(f"{k} {100 * by[k] / n:.0f}%" for k in KINDS))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--cache", required=True)
    ap.add_argument("--release", default="2026-12-16.0", help="edição da Overture Maps (só as últimas ficam no ar)")
    ap.add_argument("--bbox", help="oeste,sul,leste,norte (amostra)")
    ap.add_argument("--out")
    ap.add_argument("--coverage", help="base little_navmap_msfs24.sqlite para medir a cobertura por aeródromo")
    args = ap.parse_args()
    bbox = tuple(float(v) for v in args.bbox.split(",")) if args.bbox else None
    if bbox and not args.out:
        ap.error("--bbox é amostra: informe --out para não sobrescrever o arquivo do jogo")
    if os.path.abspath(args.cache).lower().startswith(ROOT.lower() + os.sep):
        ap.error("a pasta de cache deve ficar fora do repositório")
    os.makedirs(args.cache, exist_ok=True)
    groups = load(extract(args.cache, args.release, bbox))
    dem = open_dem(args.cache)
    result = {}
    for kind in KINDS:
        traces = build_kind(groups.pop(kind, [])) if groups.get(kind) else []
        result[kind] = (traces, ground_ft100(traces, dem) if traces else [])
        log(f"{kind}: {len(traces)} traçados, {sum(seg_nm(c).sum() for c in traces):.0f} NM, "
            f"{sum(map(len, traces))} vértices")
    path = args.out or OUT
    write(path, args.release, result)
    log(f"{path}: {os.path.getsize(path) / 1024:.0f} KB")
    if args.coverage:
        coverage(result, args.coverage, bbox)


if __name__ == "__main__":
    main()
