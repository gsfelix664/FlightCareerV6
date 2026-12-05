using System;
using System.Collections.Generic;

namespace FlightCareer.Domain.Missions
{
    /// <summary>
    /// Registro de nota de um pouso individual em contratos multi-perna.
    /// </summary>
    public sealed record LandingGradeEntry(string? Icao, int TouchdownFpm, int Score);

    /// <summary>
    /// Avaliação informativa da razão de descida no toque e média final de pousos em contratos multi-perna.
    /// </summary>
    public static class LandingGrade
    {
        public static int Score(double touchdownFpm)
        {
            double abs = Math.Abs(touchdownFpm);
            if (abs <= 180.0) return 100;
            if (abs <= 350.0) return 95;
            if (abs <= 500.0) return 85;
            if (abs <= 750.0) return 65;
            return 40;
        }

        public static int? Final(IReadOnlyList<LandingGradeEntry>? grades)
        {
            if (grades == null || grades.Count == 0)
            {
                return null;
            }

            double sum = 0.0;
            for (int i = 0; i < grades.Count; i++)
            {
                sum += grades[i].Score;
            }

            return (int)Math.Round(sum / grades.Count, MidpointRounding.AwayFromZero);
        }
    }
}
