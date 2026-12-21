using System;
using System.Collections.Generic;
using System.Globalization;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Missions
{
    /// <summary>
    /// Dados formatados para o cartão "Informação" exibido na primeira perna de cada missão no briefing.
    /// </summary>
    public sealed record MissionInfoCard(
        string TypeDisplay,
        string Title,
        string StoryText,
        string AircraftLine,
        string OriginLine,
        string DestinationLine,
        string DurationLine,
        string PeopleLine,
        string LoadLine,
        string DeadlineLine);

    /// <summary>
    /// Monta o texto e os detalhes do cartão "Informação" de uma missão sem depender de UI ou banco.
    /// </summary>
    public static class MissionInfoCardBuilder
    {
        private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

        public static string PassengersWithPilot(int pax)
        {
            if (pax <= 0) return "Somente o piloto";
            if (pax == 1) return "1 passageiro + piloto";
            return $"{pax} passageiros + piloto";
        }

        public static string Load(double cargoLbs, double luggageLbs, string? cargoName)
        {
            long cargo = (long)Math.Round(Math.Max(0.0, cargoLbs), MidpointRounding.AwayFromZero);
            long luggage = (long)Math.Round(Math.Max(0.0, luggageLbs), MidpointRounding.AwayFromZero);

            if (cargo <= 0 && luggage <= 0)
                return "Sem carga nem bagagem";

            var parts = new List<string>(2);
            if (cargo > 0)
            {
                string cargoText = $"Carga: {cargo.ToString("N0", PtBr)} lb";
                if (!string.IsNullOrWhiteSpace(cargoName))
                    cargoText += $" ({cargoName.Trim()})";
                parts.Add(cargoText);
            }

            if (luggage > 0)
                parts.Add($"Bagagem: {luggage.ToString("N0", PtBr)} lb");

            return string.Join(" · ", parts);
        }

        public static string Duration(double distanceNm, double cruiseKts)
        {
            double speed = cruiseKts > 0 ? cruiseKts : 110.0;
            double hours = Math.Max(0.1, distanceNm / speed);
            int totalMinutes = (int)Math.Round(hours * 60.0);
            int h = totalMinutes / 60;
            int m = totalMinutes % 60;
            return h > 0 ? $"{h}h {m:D2}m" : $"{m} min";
        }

        public static MissionInfoCard Build(
            Mission mission,
            string? aircraftPrefix,
            string? aircraftModel,
            double cruiseKts,
            string? originName,
            string? destinationName)
        {
            ArgumentNullException.ThrowIfNull(mission);

            string? catalogName = MissionCatalog.Shared.Get(mission.SubId)?.Name;
            string typeDisplay = !string.IsNullOrWhiteSpace(catalogName)
                ? catalogName.Trim()
                : MissionBoardCategory.ShortTag(MissionBoardCategory.Classify(mission.SubId, mission.MissionCategoryType));

            string title = mission.Title?.Trim() ?? string.Empty;
            string storyText = string.IsNullOrWhiteSpace(mission.Description)
                ? "Sem descrição do contrato."
                : WithoutTypePrefix(mission.Description.Trim(), typeDisplay);

            string aircraftLine = FormatAircraft(aircraftPrefix, aircraftModel);
            string originLine = FormatAirport(mission.OriginICAO, originName);

            bool isLocal = !string.IsNullOrWhiteSpace(mission.OriginICAO)
                && string.Equals(mission.OriginICAO.Trim(), mission.DestinationICAO?.Trim(), StringComparison.OrdinalIgnoreCase);

            string destinationLine = isLocal
                ? $"{FormatAirport(mission.DestinationICAO, string.IsNullOrWhiteSpace(destinationName) ? originName : destinationName)} (voo local, retorno à origem)"
                : FormatAirport(mission.DestinationICAO, destinationName);

            string durationLine = Duration(mission.DistanceNM, cruiseKts);
            string peopleLine = PassengersWithPilot(mission.PassengerCount);
            string loadLine = Load(mission.CargoWeightLbs, mission.LuggageWeightLbs, mission.CargoName);
            string deadlineLine = mission.ExpirationTime == default
                ? "Sem prazo definido"
                : $"Validade do contrato até {mission.ExpirationTime.ToString("dd/MM/yyyy HH:mm", PtBr)}";

            return new MissionInfoCard(
                TypeDisplay: typeDisplay,
                Title: title,
                StoryText: storyText,
                AircraftLine: aircraftLine,
                OriginLine: originLine,
                DestinationLine: destinationLine,
                DurationLine: durationLine,
                PeopleLine: peopleLine,
                LoadLine: loadLine,
                DeadlineLine: deadlineLine);
        }

        /// <summary>Título que só repete o nome do tipo, com ou sem o destino: "Tipo" ou "Tipo (SBGP)".</summary>
        public static bool TitleRepeatsType(string? title, string? typeDisplay, string? destinationIcao)
        {
            string t = title?.Trim() ?? string.Empty;
            string type = typeDisplay?.Trim() ?? string.Empty;
            return t.Length == 0
                || string.Equals(t, type, StringComparison.OrdinalIgnoreCase)
                || string.Equals(t, $"{type} ({destinationIcao?.Trim()})", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Inicial maiúscula para textos de catálogo (gravados em minúsculas) que abrem uma linha.</summary>
        public static string CapitalizeFirst(string text)
        {
            string t = text.Trim();
            return t.Length == 0 ? t : char.ToUpper(t[0], PtBr) + t[1..];
        }

        private static string WithoutTypePrefix(string text, string typeDisplay)
        {
            string prefix = typeDisplay + ":";
            if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return text;
            string rest = text[prefix.Length..].TrimStart();
            return rest.Length == 0 ? text : CapitalizeFirst(rest);
        }

        private static string FormatAircraft(string? prefix, string? model)
        {
            string trimmedPrefix = prefix?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(trimmedPrefix) || trimmedPrefix == "---")
                return "Sem aeronave ativa";

            string trimmedModel = model?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(trimmedModel) || trimmedModel == "---")
                return trimmedPrefix;

            // O nome vindo do Hangar já pode trazer o prefixo: "Cessna C152 (PR-NMS)".
            trimmedModel = trimmedModel.Replace($"({trimmedPrefix})", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();

            return $"{trimmedPrefix} · {trimmedModel}";
        }

        private static string FormatAirport(string? icao, string? name)
        {
            string trimmedIcao = icao?.Trim() ?? string.Empty;
            string trimmedName = name?.Trim() ?? string.Empty;

            if (string.IsNullOrEmpty(trimmedIcao))
                return trimmedName;

            return string.IsNullOrEmpty(trimmedName)
                ? trimmedIcao
                : $"{trimmedIcao} · {trimmedName}";
        }
    }
}
