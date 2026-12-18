using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using FlightCareer.Application.Interfaces;

namespace FlightCareer.Application.Services
{
    /// <summary>
    /// Traçado real (OpenStreetMap) de uma ferrovia, linha de transmissão ou duto, simplificado por
    /// <c>tools/places/build_lines.py</c>. Nenhum trecho entre vértices passa de ~5 NM.
    /// </summary>
    public sealed class InfraLine
    {
        private readonly double[] _lat;
        private readonly double[] _lon;
        private readonly int[] _groundFt; // maior terreno entre o vértice i e o i+1
        private readonly double[] _cumNm;

        public InfraLine(string kind, IReadOnlyList<(double Lat, double Lon, int GroundFt)> vertices)
        {
            ArgumentNullException.ThrowIfNull(vertices);
            if (vertices.Count < 2) throw new ArgumentException("Traçado precisa de pelo menos 2 vértices.", nameof(vertices));

            Kind = kind;
            _lat = new double[vertices.Count];
            _lon = new double[vertices.Count];
            _groundFt = new int[vertices.Count];
            _cumNm = new double[vertices.Count];
            for (int i = 0; i < vertices.Count; i++)
            {
                (_lat[i], _lon[i], _groundFt[i]) = vertices[i];
                if (i > 0)
                {
                    _cumNm[i] = _cumNm[i - 1] + PlacesDataService.CalculateDistanceNM(_lat[i - 1], _lon[i - 1], _lat[i], _lon[i]);
                }
            }
        }

        public string Kind { get; }
        public int VertexCount => _lat.Length;
        public double LengthNm => _cumNm[^1];

        public (double Lat, double Lon) Vertex(int index) => (_lat[index], _lon[index]);

        /// <summary>Distância (NM) do início do traçado até o vértice, medida ao longo da linha.</summary>
        public double VertexNm(int index) => _cumNm[index];

        /// <summary>Posição a <paramref name="alongNm"/> do início, medida ao longo da linha.</summary>
        public (double Lat, double Lon) PointAt(double alongNm)
        {
            int i = SegmentAt(alongNm);
            double length = _cumNm[i + 1] - _cumNm[i];
            double t = length <= 0.0 ? 0.0 : Math.Clamp((alongNm - _cumNm[i]) / length, 0.0, 1.0);
            return (_lat[i] + (t * (_lat[i + 1] - _lat[i])), _lon[i] + (t * (_lon[i + 1] - _lon[i])));
        }

        /// <summary>Menor e maior terreno (ft) dos trechos entre as duas distâncias.</summary>
        public (int MinFt, int MaxFt) GroundBetween(double fromNm, double toNm)
        {
            int first = SegmentAt(Math.Min(fromNm, toNm));
            int last = SegmentAt(Math.Max(fromNm, toNm));
            int min = int.MaxValue;
            int max = int.MinValue;
            for (int i = first; i <= last; i++)
            {
                min = Math.Min(min, _groundFt[i]);
                max = Math.Max(max, _groundFt[i]);
            }
            return (min, max);
        }

        private int SegmentAt(double alongNm)
        {
            int i = Array.BinarySearch(_cumNm, alongNm);
            if (i < 0) i = ~i - 1;
            return Math.Clamp(i, 0, _cumNm.Length - 2);
        }
    }

    /// <summary>Índice espacial (células de 1°) dos vértices dos traçados reais.</summary>
    public sealed class InfraLineIndex
    {
        public static readonly InfraLineIndex Empty = new(Array.Empty<InfraLine>());

        private readonly Dictionary<(int Lat, int Lon), List<InfraLineHit>> _grid = new();

        public InfraLineIndex(IEnumerable<InfraLine> lines)
        {
            ArgumentNullException.ThrowIfNull(lines);
            foreach (var line in lines)
            {
                Count++;
                for (int i = 0; i < line.VertexCount; i++)
                {
                    var (lat, lon) = line.Vertex(i);
                    var cell = ((int)Math.Floor(lat), WrapLonCell((int)Math.Floor(lon)));
                    if (!_grid.TryGetValue(cell, out var hits))
                    {
                        _grid[cell] = hits = new List<InfraLineHit>();
                    }
                    hits.Add(new InfraLineHit(line, i));
                }
            }
        }

        public int Count { get; }

        public IReadOnlyList<InfraLineHit> Find(double lat, double lon, double minNm, double maxNm)
        {
            var result = new List<InfraLineHit>();
            double spanLon = maxNm / (60.0 * Math.Max(0.01, Math.Cos(lat * Math.PI / 180.0)));
            int firstLon = (int)Math.Floor(lon - spanLon);
            int lastLon = Math.Min((int)Math.Floor(lon + spanLon), firstLon + 359);
            for (int cLat = (int)Math.Floor(lat - (maxNm / 60.0)); cLat <= (int)Math.Floor(lat + (maxNm / 60.0)); cLat++)
            {
                for (int cLon = firstLon; cLon <= lastLon; cLon++)
                {
                    if (!_grid.TryGetValue((cLat, WrapLonCell(cLon)), out var hits)) continue;
                    foreach (var hit in hits)
                    {
                        var (vLat, vLon) = hit.Line.Vertex(hit.VertexIndex);
                        double dist = PlacesDataService.CalculateDistanceNM(lat, lon, vLat, vLon);
                        if (dist >= minNm && dist <= maxNm) result.Add(hit);
                    }
                }
            }
            return result;
        }

        /// <summary>Lê infra_lines.json (formato descrito em tools/places/build_lines.py).</summary>
        public static InfraLineIndex Load(Stream stream)
        {
            using var doc = JsonDocument.Parse(stream);
            var lines = new List<InfraLine>();
            foreach (var group in doc.RootElement.GetProperty("lines").EnumerateArray())
            {
                string kind = group.GetProperty("k").GetString() ?? "";
                foreach (var trace in group.GetProperty("t").EnumerateArray())
                {
                    lines.Add(new InfraLine(kind, Decode(trace.GetString() ?? "")));
                }
            }
            return new InfraLineIndex(lines);
        }

        /// <summary>"Encoded polyline" com lat e lon em milésimos de grau e terreno em centenas de ft.</summary>
        public static List<(double Lat, double Lon, int GroundFt)> Decode(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            var vertices = new List<(double, double, int)>();
            int pos = 0;
            int lat = 0, lon = 0, ground = 0;
            while (pos < text.Length)
            {
                lat += NextValue(text, ref pos);
                lon += NextValue(text, ref pos);
                ground += NextValue(text, ref pos);
                vertices.Add((lat / 1000.0, lon / 1000.0, ground * 100));
            }
            return vertices;
        }

        private static int NextValue(string text, ref int pos)
        {
            int result = 0;
            int shift = 0;
            int chunk;
            do
            {
                chunk = text[pos++] - 63;
                result |= (chunk & 0x1F) << shift;
                shift += 5;
            }
            while (chunk >= 0x20);
            return (result & 1) != 0 ? ~(result >> 1) : result >> 1;
        }

        private static int WrapLonCell(int cell) => ((((cell + 180) % 360) + 360) % 360) - 180;
    }
}
