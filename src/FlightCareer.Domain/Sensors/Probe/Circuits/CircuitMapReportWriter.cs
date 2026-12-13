using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlightCareer.Domain.Sensors.Probe.Circuits
{
    public static class CircuitMapReportWriter
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public static string GenerateCsv(IReadOnlyList<CircuitTrialResult> trials)
        {
            if (trials == null)
            {
                throw new ArgumentNullException(nameof(trials));
            }

            var sb = new StringBuilder();
            sb.AppendLine("circuit,method,write_accepted,restored,amps_before,amps_during,voltage_before,switch_on,types,evidence,noise");

            foreach (var t in trials)
            {
                string typesText = string.Join("; ", t.Types.Select(m =>
                    m.LocalIndex.HasValue ? $"{m.Type.MapKey}:{m.LocalIndex.Value}" : m.Type.MapKey));
                string evidenceText = string.Join("; ", t.Evidence);
                string noiseText = string.Join("; ", t.Noise);

                var row = ProbeCsvWriter.FormatCsvRow(new[]
                {
                    t.Circuit.ToString(CultureInfo.InvariantCulture),
                    t.Method.ToString(),
                    t.WriteAccepted ? "true" : "false",
                    t.Restored ? "true" : "false",
                    FormatOptionalDouble(t.AmpsBefore),
                    FormatOptionalDouble(t.AmpsDuring),
                    FormatOptionalDouble(t.VoltageBefore),
                    t.SwitchOnBefore.HasValue ? (t.SwitchOnBefore.Value ? "true" : "false") : string.Empty,
                    typesText,
                    evidenceText,
                    noiseText
                });

                sb.AppendLine(row);
            }

            return sb.ToString();
        }

        public static string GenerateElectricalMapJson(
            CircuitMapBuildResult buildResult,
            string aircraftTitle,
            DateOnly date)
        {
            if (buildResult == null)
            {
                throw new ArgumentNullException(nameof(buildResult));
            }

            string cleanTitle = string.IsNullOrWhiteSpace(aircraftTitle) ? "MSFS" : aircraftTitle.Trim();
            string source = $"SimVarProbe circuits — {cleanTitle} {date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

            var payload = new ElectricalMapFileDto(
                ElectricalMap: new ElectricalMapSectionDto(
                    Circuits: new Dictionary<string, int>(buildResult.Circuits, StringComparer.Ordinal),
                    Source: source),
                Ambiguous: buildResult.Ambiguous.Select(a => new AmbiguousCircuitDto(
                    Circuit: a.Circuit,
                    Types: a.Types,
                    Evidence: a.Evidence)).ToList(),
                Unmapped: buildResult.Unmapped);

            return JsonSerializer.Serialize(payload, JsonOptions) + Environment.NewLine;
        }

        private static string FormatOptionalDouble(double? value)
        {
            return value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value)
                ? ProbeCsvWriter.FormatDouble(value.Value)
                : string.Empty;
        }

        private sealed record ElectricalMapFileDto(
            [property: JsonPropertyName("electricalMap")] ElectricalMapSectionDto ElectricalMap,
            [property: JsonPropertyName("ambiguous")] IReadOnlyList<AmbiguousCircuitDto> Ambiguous,
            [property: JsonPropertyName("unmapped")] IReadOnlyList<string> Unmapped);

        private sealed record ElectricalMapSectionDto(
            [property: JsonPropertyName("circuits")] IReadOnlyDictionary<string, int> Circuits,
            [property: JsonPropertyName("source")] string Source);

        private sealed record AmbiguousCircuitDto(
            [property: JsonPropertyName("circuit")] int Circuit,
            [property: JsonPropertyName("types")] IReadOnlyList<string> Types,
            [property: JsonPropertyName("evidence")] IReadOnlyList<string> Evidence);
    }
}
