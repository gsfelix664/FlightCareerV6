using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using FlightCareer.Domain.Sensors.Probe;
using FlightCareer.Domain.Sensors.Probe.Circuits;
using Xunit;

namespace FlightCareer.Tests.Sensors.Probe
{
    public class CircuitMapTests
    {
        private static string GetRealCsvPath()
        {
            string inBase = Path.Combine(AppContext.BaseDirectory, "Data", "simvar_probe_list.csv");
            if (File.Exists(inBase))
            {
                return inBase;
            }

            string fallback = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "FlightCareer.Infrastructure", "Data", "simvar_probe_list.csv");
            if (File.Exists(fallback))
            {
                return Path.GetFullPath(fallback);
            }

            throw new FileNotFoundException("simvar_probe_list.csv não encontrado.");
        }

        private static CircuitSnapshot Snap(params (string Key, double? Value)[] entries)
        {
            return new CircuitSnapshot(entries.Select(e => new KeyValuePair<string, double?>(e.Key, e.Value)));
        }

        [Fact]
        public void Catalogo_NomesDeSimVar_ExistemNaListaDaSonda()
        {
            var entries = ProbeListLoader.Load(GetRealCsvPath());
            var knownSimVars = entries.Select(e => e.SimVar).ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var type in CircuitTypeCatalog.All)
            {
                foreach (string simVar in type.EvidenceSimVars)
                {
                    Assert.True(
                        knownSimVars.Contains(simVar),
                        $"SimVar de evidência '{simVar}' (tipo {type.Number} {type.SdkName}) não está em simvar_probe_list.csv.");
                }
            }
        }

        [Fact]
        public void Catalogo_TiposEChaves_SemRepeticao()
        {
            Assert.Equal(69, CircuitTypeCatalog.All.Count);

            var numbers = CircuitTypeCatalog.All.Select(t => t.Number).OrderBy(n => n).ToList();
            Assert.Equal(Enumerable.Range(2, 69), numbers);

            var duplicateKeys = CircuitTypeCatalog.All
                .GroupBy(t => t.MapKey, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();
            Assert.Empty(duplicateKeys);

            var expectedPlanKeys = new[]
            {
                "flapMotor", "pitotHeat", "gps", "autopilot", "transponder",
                "landingLight", "taxiLight", "navLight", "strobe", "beacon"
            };
            foreach (string key in expectedPlanKeys)
            {
                Assert.True(CircuitTypeCatalog.ByMapKey.ContainsKey(key), $"MapKey esperada ausente: {key}");
            }
        }

        [Fact]
        public void Analyze_DisjuntorDoFlap_BreakerFlapSobe_MapeiaFlap()
        {
            var trial = new CircuitTrial(
                Circuit: 7,
                Method: CircuitTrialMethod.Breaker,
                Before: Snap(
                    ("CIRCUIT BREAKER PULLED:7", 0),
                    ("BREAKER FLAP:0", 0),
                    ("CIRCUIT FLAP MOTOR ON:0", 0)),
                During: Snap(
                    ("CIRCUIT BREAKER PULLED:7", 1),
                    ("BREAKER FLAP:0", 1),
                    ("CIRCUIT FLAP MOTOR ON:0", 0)),
                After: Snap(
                    ("CIRCUIT BREAKER PULLED:7", 0),
                    ("BREAKER FLAP:0", 0),
                    ("CIRCUIT FLAP MOTOR ON:0", 0)));

            var result = CircuitMapAnalyzer.Analyze(trial);

            Assert.True(result.WriteAccepted);
            Assert.True(result.Restored);
            var match = Assert.Single(result.Types);
            Assert.Equal("flapMotor", match.Type.MapKey);
            Assert.Null(match.LocalIndex);
            Assert.Equal(new[] { "BREAKER FLAP:0" }, result.Evidence);
            Assert.Empty(result.Noise);
        }

        [Fact]
        public void Analyze_CircuitoOnCai_MapeiaPitotComIndiceLocal()
        {
            var trial = new CircuitTrial(
                Circuit: 9,
                Method: CircuitTrialMethod.Breaker,
                Before: Snap(
                    ("CIRCUIT BREAKER PULLED:9", 0),
                    ("CIRCUIT PITOT HEAT ON:0", 1),
                    ("CIRCUIT PITOT HEAT ON:1", 1)),
                During: Snap(
                    ("CIRCUIT BREAKER PULLED:9", 1),
                    ("CIRCUIT PITOT HEAT ON:0", 0),
                    ("CIRCUIT PITOT HEAT ON:1", 0)),
                After: Snap(
                    ("CIRCUIT BREAKER PULLED:9", 0),
                    ("CIRCUIT PITOT HEAT ON:0", 1),
                    ("CIRCUIT PITOT HEAT ON:1", 1)));

            var result = CircuitMapAnalyzer.Analyze(trial);

            Assert.True(result.WriteAccepted);
            Assert.True(result.Restored);
            var match = Assert.Single(result.Types);
            Assert.Equal("pitotHeat", match.Type.MapKey);
            Assert.Equal(1, match.LocalIndex);
        }

        [Fact]
        public void Analyze_MudancaQueNaoVoltou_EhRuido()
        {
            var trial = new CircuitTrial(
                Circuit: 12,
                Method: CircuitTrialMethod.Breaker,
                Before: Snap(
                    ("CIRCUIT BREAKER PULLED:12", 0),
                    ("LIGHT LANDING ON:1", 1),
                    ("BREAKER GPS:0", 0)),
                During: Snap(
                    ("CIRCUIT BREAKER PULLED:12", 1),
                    ("LIGHT LANDING ON:1", 0),
                    ("BREAKER GPS:0", 1)),
                After: Snap(
                    ("CIRCUIT BREAKER PULLED:12", 0),
                    ("LIGHT LANDING ON:1", 0),
                    ("BREAKER GPS:0", 0)));

            var result = CircuitMapAnalyzer.Analyze(trial);

            var match = Assert.Single(result.Types);
            Assert.Equal("gps", match.Type.MapKey);
            Assert.Equal(new[] { "BREAKER GPS:0" }, result.Evidence);
            Assert.Equal(new[] { "LIGHT LANDING ON:1" }, result.Noise);
        }

        [Fact]
        public void Analyze_DirecaoErrada_NaoEhEvidencia()
        {
            var trial = new CircuitTrial(
                Circuit: 8,
                Method: CircuitTrialMethod.Breaker,
                Before: Snap(
                    ("CIRCUIT BREAKER PULLED:8", 0),
                    ("CIRCUIT PITOT HEAT ON:1", 0),
                    ("BREAKER GPS:1", 1)),
                During: Snap(
                    ("CIRCUIT BREAKER PULLED:8", 1),
                    ("CIRCUIT PITOT HEAT ON:1", 1),
                    ("BREAKER GPS:1", 0)),
                After: Snap(
                    ("CIRCUIT BREAKER PULLED:8", 0),
                    ("CIRCUIT PITOT HEAT ON:1", 0),
                    ("BREAKER GPS:1", 1)));

            var result = CircuitMapAnalyzer.Analyze(trial);

            Assert.Empty(result.Evidence);
            Assert.Empty(result.Types);
            Assert.Empty(result.Noise);
        }

        [Fact]
        public void Analyze_ValorAusente_NaoEhEvidencia()
        {
            var trial = new CircuitTrial(
                Circuit: 4,
                Method: CircuitTrialMethod.Breaker,
                Before: Snap(
                    ("CIRCUIT BREAKER PULLED:4", 0),
                    ("CIRCUIT COM ON:1", 1),
                    ("BREAKER GPS:0", 0)),
                During: Snap(
                    ("CIRCUIT BREAKER PULLED:4", 1),
                    ("CIRCUIT COM ON:1", null),
                    ("BREAKER GPS:0", double.NaN)),
                After: Snap(
                    ("CIRCUIT BREAKER PULLED:4", 0),
                    ("CIRCUIT COM ON:1", 1),
                    ("BREAKER GPS:0", 0)));

            var result = CircuitMapAnalyzer.Analyze(trial);

            Assert.True(result.WriteAccepted);
            Assert.Empty(result.Evidence);
            Assert.Empty(result.Types);
            Assert.Empty(result.Noise);
        }

        [Fact]
        public void Analyze_EscritaRecusada_WriteAcceptedFalso()
        {
            var trial = new CircuitTrial(
                Circuit: 3,
                Method: CircuitTrialMethod.Breaker,
                Before: Snap(("CIRCUIT BREAKER PULLED:3", 0), ("CIRCUIT NAV ON:1", 1)),
                During: Snap(("CIRCUIT BREAKER PULLED:3", 0), ("CIRCUIT NAV ON:1", 0)),
                After: Snap(("CIRCUIT BREAKER PULLED:3", 0), ("CIRCUIT NAV ON:1", 1)));

            var result = CircuitMapAnalyzer.Analyze(trial);

            Assert.False(result.WriteAccepted);
            Assert.True(result.Restored);
        }

        [Fact]
        public void Analyze_NaoRestaurou_RestoredFalso()
        {
            var trial = new CircuitTrial(
                Circuit: 3,
                Method: CircuitTrialMethod.Breaker,
                Before: Snap(("CIRCUIT BREAKER PULLED:3", 0), ("BREAKER GPS:0", 0)),
                During: Snap(("CIRCUIT BREAKER PULLED:3", 1), ("BREAKER GPS:0", 1)),
                After: Snap(("CIRCUIT BREAKER PULLED:3", 1), ("BREAKER GPS:0", 1)));

            var result = CircuitMapAnalyzer.Analyze(trial);

            Assert.True(result.WriteAccepted);
            Assert.False(result.Restored);
        }

        [Fact]
        public void Analyze_MetodoConnection_UsaConexao()
        {
            var trial = new CircuitTrial(
                Circuit: 15,
                Method: CircuitTrialMethod.Connection,
                Before: Snap(
                    ("CIRCUIT CONNECTION ON:15", 1),
                    ("CIRCUIT AUTOPILOT ON:0", 1)),
                During: Snap(
                    ("CIRCUIT CONNECTION ON:15", 0),
                    ("CIRCUIT AUTOPILOT ON:0", 0)),
                After: Snap(
                    ("CIRCUIT CONNECTION ON:15", 1),
                    ("CIRCUIT AUTOPILOT ON:0", 1)));

            var result = CircuitMapAnalyzer.Analyze(trial);

            Assert.Equal(CircuitTrialMethod.Connection, result.Method);
            Assert.True(result.WriteAccepted);
            Assert.True(result.Restored);
            var match = Assert.Single(result.Types);
            Assert.Equal("autopilot", match.Type.MapKey);
        }

        [Fact]
        public void Build_DoisComs_ChavesComECom2()
        {
            var comType = CircuitTypeCatalog.ByMapKey["com"];

            // Circuito 18 tem índice local 2; circuito 22 tem índice local 1 -> com=22, com2=18
            var trials = new[]
            {
                new CircuitTrialResult(
                    18, CircuitTrialMethod.Breaker, true, true, 1.2, 0.0, 28.0, true,
                    new[] { new CircuitTypeMatch(comType, 2) },
                    new[] { "CIRCUIT COM ON:2" },
                    Array.Empty<string>()),
                new CircuitTrialResult(
                    22, CircuitTrialMethod.Breaker, true, true, 1.4, 0.0, 28.0, true,
                    new[] { new CircuitTypeMatch(comType, 1) },
                    new[] { "CIRCUIT COM ON:1" },
                    Array.Empty<string>())
            };

            var built = ElectricalMapBuilder.Build(trials);

            Assert.Equal(22, built.Circuits["com"]);
            Assert.Equal(18, built.Circuits["com2"]);
            Assert.Empty(built.Ambiguous);
        }

        [Fact]
        public void Build_CircuitoComVariosTipos_VaiParaAmbiguo()
        {
            var gps = CircuitTypeCatalog.ByMapKey["gps"];
            var autopilot = CircuitTypeCatalog.ByMapKey["autopilot"];

            var trials = new[]
            {
                new CircuitTrialResult(
                    5, CircuitTrialMethod.Breaker, true, true, 4.5, 0.0, 28.0, true,
                    new[] { new CircuitTypeMatch(autopilot, 1), new CircuitTypeMatch(gps, 1) },
                    new[] { "BREAKER GPS:1", "CIRCUIT AUTOPILOT ON:1" },
                    Array.Empty<string>())
            };

            var built = ElectricalMapBuilder.Build(trials);

            Assert.Empty(built.Circuits);
            var amb = Assert.Single(built.Ambiguous);
            Assert.Equal(5, amb.Circuit);
            Assert.Equal(new[] { "autopilot", "gps" }, amb.Types);
            Assert.Equal(new[] { "BREAKER GPS:1", "CIRCUIT AUTOPILOT ON:1" }, amb.Evidence);
        }

        [Fact]
        public void Build_UmTipoComVariosIndicesLocais_ContinuaMapeado()
        {
            var gps = CircuitTypeCatalog.ByMapKey["gps"];
            var trials = new[]
            {
                new CircuitTrialResult(
                    12, CircuitTrialMethod.Breaker, true, true, 1.0, 0.0, 28.0, true,
                    new[] { new CircuitTypeMatch(gps, 1), new CircuitTypeMatch(gps, 2) },
                    new[] { "BREAKER GPS:1", "BREAKER GPS:2" },
                    Array.Empty<string>())
            };

            var built = ElectricalMapBuilder.Build(trials);

            Assert.Equal(12, built.Circuits["gps"]);
            Assert.Empty(built.Ambiguous);
        }

        [Fact]
        public void Build_TipoExistenteSemCircuito_VaiParaUnmapped()
        {
            var gps = CircuitTypeCatalog.ByMapKey["gps"];
            var trials = new[]
            {
                new CircuitTrialResult(
                    10, CircuitTrialMethod.Breaker, true, true, 1.0, 0.0, 28.0, true,
                    new[] { new CircuitTypeMatch(gps, null) },
                    new[] { "BREAKER GPS:0" },
                    Array.Empty<string>())
            };

            // Tipos existentes: 3 (flapMotor), 19 (starter), 45 (gps)
            var built = ElectricalMapBuilder.Build(trials, existingTypeNumbers: new[] { 3, 19, 45 });

            Assert.Equal(10, built.Circuits["gps"]);
            Assert.Equal(new[] { "flapMotor", "starter" }, built.Unmapped);
        }

        [Fact]
        public void Json_FormatoDoPlano()
        {
            var built = new CircuitMapBuildResult(
                Circuits: new Dictionary<string, int> { ["flapMotor"] = 7, ["gps"] = 12 },
                Ambiguous: new[]
                {
                    new AmbiguousCircuit(5, new[] { "autopilot", "transponder" }, new[] { "BREAKER XPNDR:1", "CIRCUIT AUTOPILOT ON:1" })
                },
                Unmapped: new[] { "starter" });

            string json = CircuitMapReportWriter.GenerateElectricalMapJson(built, "Cessna 172", new DateOnly(2026, 12, 13));

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var elecMap = root.GetProperty("electricalMap");
            Assert.Equal("SimVarProbe circuits — Cessna 172 2026-12-13", elecMap.GetProperty("source").GetString());

            var circuits = elecMap.GetProperty("circuits");
            Assert.Equal(7, circuits.GetProperty("flapMotor").GetInt32());
            Assert.Equal(12, circuits.GetProperty("gps").GetInt32());

            var ambiguous = root.GetProperty("ambiguous");
            Assert.Equal(1, ambiguous.GetArrayLength());
            Assert.Equal(5, ambiguous[0].GetProperty("circuit").GetInt32());
            Assert.Equal("autopilot", ambiguous[0].GetProperty("types")[0].GetString());
            Assert.Equal("transponder", ambiguous[0].GetProperty("types")[1].GetString());

            var unmapped = root.GetProperty("unmapped");
            Assert.Equal(1, unmapped.GetArrayLength());
            Assert.Equal("starter", unmapped[0].GetString());
        }

        [Fact]
        public void Csv_EscapaSeparadorENumerosInvariantes()
        {
            var originalCulture = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("pt-BR");

                var gps = CircuitTypeCatalog.ByMapKey["gps"];
                var trials = new[]
                {
                    new CircuitTrialResult(
                        12, CircuitTrialMethod.Breaker, true, true, 1.25, 0.05, 27.8, true,
                        new[] { new CircuitTypeMatch(gps, 1) },
                        new[] { "BREAKER GPS:1", "COM, VIRGULA" },
                        Array.Empty<string>())
                };

                string csv = CircuitMapReportWriter.GenerateCsv(trials);
                var lines = csv.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);

                Assert.Equal(2, lines.Length);
                Assert.Equal("circuit,method,write_accepted,restored,amps_before,amps_during,voltage_before,switch_on,types,evidence,noise", lines[0]);
                Assert.Contains(",1.25,0.05,27.8,true,gps:1,\"BREAKER GPS:1; COM, VIRGULA\",", lines[1]);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = originalCulture;
            }
        }

        [Fact]
        public void Safety_NoSoloParadoFreioEMotoresCortados_Aprovado()
        {
            var snap = Snap(
                ("SIM ON GROUND", 1),
                ("GROUND VELOCITY", 0.0),
                ("BRAKE PARKING POSITION", 1),
                ("GENERAL ENG COMBUSTION:1", 0),
                ("GENERAL ENG COMBUSTION:2", 0));

            var safety = CircuitSafetyEvaluator.Evaluate(snap);

            Assert.True(safety.IsSafe);
            Assert.Empty(safety.Reasons);
        }

        [Fact]
        public void Safety_CondicaoInsegura_ReprovadoComMotivos()
        {
            var snap = Snap(
                ("SIM ON GROUND", 0),
                ("GROUND VELOCITY", 5.4),
                ("BRAKE PARKING POSITION", 0),
                ("GENERAL ENG COMBUSTION:1", 1));

            var safety = CircuitSafetyEvaluator.Evaluate(snap);

            Assert.False(safety.IsSafe);
            Assert.Equal(4, safety.Reasons.Count);
        }

        [Fact]
        public void Build_EscritaRecusada_NaoEntraNoMapa()
        {
            var gps = CircuitTypeCatalog.ByMapKey["gps"];
            var trials = new[]
            {
                new CircuitTrialResult(
                    12, CircuitTrialMethod.Breaker, WriteAccepted: false, Restored: true,
                    0.0, 0.0, 0.0, false,
                    new[] { new CircuitTypeMatch(gps, 1) },
                    new[] { "BREAKER GPS:1" },
                    Array.Empty<string>())
            };

            var built = ElectricalMapBuilder.Build(trials, existingTypeNumbers: new[] { 45 });

            Assert.Empty(built.Circuits);
            Assert.Equal(new[] { "gps" }, built.Unmapped);
        }
    }
}
