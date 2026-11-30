using System;
using System.Collections.Generic;

namespace FlightCareer.Domain.Fuel
{
    /// <summary>
    /// Cálculo puro de combustível total (EX1 com reserva legada) e payload pelas estações do simulador.
    /// </summary>
    public static class SimLoadMath
    {
        public static double TotalFuelGallons(double ex1, double total, double unusable) =>
            double.IsFinite(ex1) && ex1 > 0.0 ? ex1 : total + unusable;

        public static double TotalFuelLbs(double ex1Lbs, double totalLbs, double unusableGal, double lbsPerGal) =>
            double.IsFinite(ex1Lbs) && ex1Lbs > 0.0 ? ex1Lbs : totalLbs + (unusableGal * lbsPerGal);

        public static double StationsPayloadLbs(IReadOnlyList<double> stations)
        {
            if (stations == null || stations.Count == 0) return 0.0;
            double sum = 0.0;
            for (int i = 0; i < stations.Count; i++)
            {
                double w = stations[i];
                if (double.IsFinite(w) && w > 0.0)
                {
                    sum += w;
                }
            }
            return sum;
        }

        public static double PayloadLbs(double stationsSum, bool hasStations, double totalWeight, double emptyWeight, double fuelLbs) =>
            hasStations && double.IsFinite(stationsSum) && stationsSum > 0.0
                ? stationsSum
                : Math.Max(0.0, totalWeight - emptyWeight - fuelLbs);
    }
}
