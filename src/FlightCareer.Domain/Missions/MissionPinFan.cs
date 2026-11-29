using System;
using System.Collections.Generic;

namespace FlightCareer.Domain.Missions
{
    /// <summary>
    /// Geometria do leque radial ("spiderfy") do mapa do quadro: quando várias missões caem no mesmo ponto
    /// (ex.: missões locais na origem), o clique na bolha as abre em círculo ao redor do ponto.
    /// Deslocamentos em pixels de tela (Y cresce para baixo); o 1º pino fica em cima e os demais seguem no
    /// sentido horário.
    /// </summary>
    public static class MissionPinFan
    {
        /// <summary>Distância mínima entre centros de pinos vizinhos (o pino do leque tem ~100 px de largura).</summary>
        public const double DefaultMinSpacingPx = 110.0;

        /// <summary>Raio mínimo, para o leque não cobrir o marcador do aeroporto.</summary>
        public const double DefaultMinRadiusPx = 60.0;

        /// <summary>Raio que garante <paramref name="minSpacingPx"/> entre vizinhos: corda = 2·r·sen(π/n).</summary>
        public static double Radius(int count, double minSpacingPx = DefaultMinSpacingPx, double minRadiusPx = DefaultMinRadiusPx)
        {
            if (count <= 1) return minRadiusPx;
            double byChord = minSpacingPx / (2.0 * Math.Sin(Math.PI / count));
            return Math.Max(minRadiusPx, byChord);
        }

        public static IReadOnlyList<(double Dx, double Dy)> Offsets(int count, double minSpacingPx = DefaultMinSpacingPx, double minRadiusPx = DefaultMinRadiusPx)
        {
            var result = new List<(double Dx, double Dy)>();
            if (count <= 0) return result;

            double r = Radius(count, minSpacingPx, minRadiusPx);
            for (int i = 0; i < count; i++)
            {
                double theta = -Math.PI / 2.0 + i * 2.0 * Math.PI / count;
                result.Add((r * Math.Cos(theta), r * Math.Sin(theta)));
            }
            return result;
        }
    }
}
