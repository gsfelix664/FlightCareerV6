using System;
using System.Collections.Generic;

namespace FlightCareer.Domain.Airports.Sim
{
    /// <summary>
    /// Monta um SimAirportDetail a partir das mensagens incrementais do SimConnect (um por pedido).
    /// </summary>
    public sealed class SimFacilityAssembler
    {
        private SimFacilityAirportData? _airport;
        private readonly List<(SimFacilityRunwayData Data, bool HasLights)> _runways = new();

        public void SetAirport(SimFacilityAirportData data)
        {
            _airport = data;
        }

        public void AddRunway(SimFacilityRunwayData data)
        {
            _runways.Add((data, false));
        }

        public void AddApproachLights(SimFacilityApproachLightsData data)
        {
            if (_runways.Count == 0)
            {
                return;
            }

            bool hasAnyLight = data.System > 0 ||
                               data.HasEndLights != 0 ||
                               data.HasReilLights != 0 ||
                               data.HasTouchdownLights != 0;
            if (!hasAnyLight)
            {
                return;
            }

            int lastIndex = _runways.Count - 1;
            var current = _runways[lastIndex];
            _runways[lastIndex] = (current.Data, true);
        }

        public SimAirportDetail? Build(string requestedIdent, string requestedRegion)
        {
            if (!_airport.HasValue)
            {
                return null;
            }

            var a = _airport.Value;
            string ident = !string.IsNullOrWhiteSpace(a.Icao)
                ? a.Icao.Trim()
                : (requestedIdent?.Trim() ?? string.Empty);

            string region = !string.IsNullOrWhiteSpace(a.Region)
                ? a.Region.Trim()
                : (requestedRegion?.Trim() ?? string.Empty);

            string name = a.Name64?.Trim() ?? string.Empty;

            var runways = new List<SimRunwayData>(_runways.Count);
            foreach (var (r, hasLights) in _runways)
            {
                runways.Add(new SimRunwayData(
                    LengthM: r.Length,
                    WidthM: r.Width,
                    SurfaceCode: r.Surface,
                    PrimaryIlsIcao: r.PrimaryIlsIcao?.Trim() ?? string.Empty,
                    SecondaryIlsIcao: r.SecondaryIlsIcao?.Trim() ?? string.Empty,
                    HasLights: hasLights));
            }

            return new SimAirportDetail(
                Ident: ident,
                Region: region,
                Name: name,
                Latitude: a.Latitude,
                Longitude: a.Longitude,
                AltitudeM: a.Altitude,
                Approaches: a.NApproaches,
                Jetways: a.NJetways,
                TowerLatitude: a.TowerLatitude,
                TowerLongitude: a.TowerLongitude,
                Runways: runways);
        }
    }

    /// <summary>
    /// Monta a lista mundial de aeroportos a partir de múltiplos pacotes paginados do SimConnect.
    /// </summary>
    public sealed class SimAirportListAssembler
    {
        private readonly List<SimAirportListItem> _items = new();
        private readonly HashSet<uint> _receivedEntries = new();

        public IReadOnlyList<SimAirportListItem> Items => _items;
        public bool IsComplete { get; private set; }

        public bool Add(uint entryNumber, uint outOf, IEnumerable<SimAirportListItem>? items)
        {
            if (outOf == 0)
            {
                IsComplete = true;
                return true;
            }

            if (_receivedEntries.Add(entryNumber) && items != null)
            {
                _items.AddRange(items);
            }

            if (_receivedEntries.Count >= outOf)
            {
                IsComplete = true;
            }

            return IsComplete;
        }
    }
}
