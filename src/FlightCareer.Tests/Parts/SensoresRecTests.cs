using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Limits;
using FlightCareer.Domain.Parts;
using FlightCareer.Domain.Sensors;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    public class SensoresRecTests
    {
        private static readonly PartCatalog PartsCatalog = PartCatalog.LoadDefault();
        private static readonly WearRuleCatalog DefaultRules = WearRuleCatalog.LoadDefault();

        private static AircraftPart MakePart(string partId, int engineIndex = 0) => new()
        {
            Id = Guid.NewGuid(),
            PartId = partId,
            EngineIndex = engineIndex,
            Health = 100.0,
            HoursSinceReplacement = 0.0
        };

        private static AircraftLimitProfile MakeProfile(
            string[] features,
            params AircraftLimit[] limits) => new(
                "TEST-SENSORES-REC",
                "A",
                1,
                new[] { "TEST-SENSORES-REC" },
                new[] { "TEST" },
                limits,
                features,
                1);

        [Fact]
        public void LoadFromJson_ChaveDesconhecida_Lanca()
        {
            const string json = """
            {
              "rules": [
                {
                  "id": "regra_teste",
                  "description": "Teste chave desconhecida",
                  "kind": "Continuous",
                  "limitKey": "va",
                  "direction": "Above",
                  "sensors": ["af-airspeed-indicated"],
                  "appliesTo": {},
                  "source": "teste",
                  "bands": [
                    {
                      "name": "caution",
                      "threshold": 1.0,
                      "parts": [
                        {
                          "partId": "empennage.elevator",
                          "multiplier": 2.0,
                          "lossPctPerHour": 0.5
                        }
                      ]
                    }
                  ]
                }
              ]
            }
            """;

            Assert.Throws<JsonException>(() => WearRuleCatalog.LoadFromJson(json));
        }

        [Fact]
        public void CatalogoPadrao_PerdasEMinSegundosLidos()
        {
            var vaRule = DefaultRules.Find("control_surface_abrupt_above_va");
            Assert.NotNull(vaRule);
            Assert.Equal(LimitDirection.Above, vaRule!.Direction);
            Assert.NotNull(vaRule.Activation);
            Assert.Equal(0.75, vaRule.Activation!.MinAbs, 6);

            var band1Elevator = vaRule.Bands[0].Parts.First(p => p.PartId == "empennage.elevator");
            Assert.Equal(0.5, band1Elevator.LossPerHourPct, 6);

            Assert.NotNull(vaRule.Bands[2].Inspection);
            Assert.Equal(3.0, vaRule.Bands[2].Inspection!.MinSeconds);

            var speedbrakeRule = DefaultRules.Find("speedbrake_airspeed_vno_overspeed");
            Assert.NotNull(speedbrakeRule);
            Assert.Equal("af-airspeed-indicated", speedbrakeRule!.Sensors[0]);
            Assert.NotNull(speedbrakeRule.Bands[2].Inspection);
            Assert.Equal(10.0, speedbrakeRule.Bands[2].Inspection!.MinSeconds);
        }

        [Fact]
        public void Va_CruzeiroSemComando_SemExcedencia()
        {
            var engine = new PartWearEngine(PartsCatalog, DefaultRules);
            var profile = MakeProfile(
                new[] { AircraftFeatures.Piston, AircraftFeatures.SingleEngine },
                new AircraftLimit(LimitKeys.Va, 100.0, "knots", LimitSource.POH, "POH"),
                new AircraftLimit(LimitKeys.Vne, 180.0, "knots", LimitSource.POH, "POH"));
            var resolver = new AircraftLimitResolver(new[] { profile }, new Dictionary<string, IReadOnlyList<AircraftLimit>>());
            var parts = new[]
            {
                MakePart("empennage.elevator"),
                MakePart("wing.ailerons"),
                MakePart("empennage.rudder"),
                MakePart("empennage.control_cables")
            };

            var frame = new SensorFrame(new Dictionary<string, double>
            {
                ["ctx-sim-on-ground"] = 0.0,
                ["af-airspeed-indicated"] = 125.0, // 1.25 * Va
                ["af-elevator-position"] = 0.1,
                ["af-aileron-position"] = 0.1,
                ["af-rudder-position"] = 0.1
            }, DateTime.UtcNow, 1.0);

            var result = engine.ApplyTick(parts, frame, dtSimHours: 5.0 / 3600.0, profile.Features, resolver, profile);

            Assert.DoesNotContain(result.Exceedances, e => e.RuleId == "control_surface_abrupt_above_va");
            Assert.DoesNotContain(result.Inspections, i => i.RuleId == "control_surface_abrupt_above_va");
        }

        [Fact]
        public void Va_DeflexaoTotal_Excedencia()
        {
            var engine = new PartWearEngine(PartsCatalog, DefaultRules);
            var profile = MakeProfile(
                new[] { AircraftFeatures.Piston, AircraftFeatures.SingleEngine },
                new AircraftLimit(LimitKeys.Va, 100.0, "knots", LimitSource.POH, "POH"),
                new AircraftLimit(LimitKeys.Vne, 180.0, "knots", LimitSource.POH, "POH"));
            var resolver = new AircraftLimitResolver(new[] { profile }, new Dictionary<string, IReadOnlyList<AircraftLimit>>());
            var parts = new[]
            {
                MakePart("empennage.elevator"),
                MakePart("wing.ailerons"),
                MakePart("empennage.rudder"),
                MakePart("empennage.control_cables")
            };

            var frame = new SensorFrame(new Dictionary<string, double>
            {
                ["ctx-sim-on-ground"] = 0.0,
                ["af-airspeed-indicated"] = 125.0, // 1.25 * Va (faixa 3: >= 1.20)
                ["af-elevator-position"] = 0.1,
                ["af-aileron-position"] = -0.9,
                ["af-rudder-position"] = 0.0
            }, DateTime.UtcNow, 1.0);

            // 2.0 s acumulados: excedência ocorre, mas inspeção (minSeconds = 3.0) ainda não dispara
            var tick1 = engine.ApplyTick(parts, frame, dtSimHours: 2.0 / 3600.0, profile.Features, resolver, profile);
            Assert.Contains(tick1.Exceedances, e => e.RuleId == "control_surface_abrupt_above_va");
            Assert.DoesNotContain(tick1.Inspections, i => i.DefectCode == "FLIGHT_CONTROLS_OVERSTRESS_INSPECTION");

            // +1.0 s (total 3.0 s): inspeção dispara
            var tick2 = engine.ApplyTick(parts, frame, dtSimHours: 1.0 / 3600.0, profile.Features, resolver, profile);
            Assert.Contains(tick2.Exceedances, e => e.RuleId == "control_surface_abrupt_above_va");
            Assert.Contains(tick2.Inspections, i => i.DefectCode == "FLIGHT_CONTROLS_OVERSTRESS_INSPECTION" && i.IsGrounding);
        }

        [Fact]
        public void Va_NoSolo_Ignorada()
        {
            var engine = new PartWearEngine(PartsCatalog, DefaultRules);
            var profile = MakeProfile(
                new[] { AircraftFeatures.Piston, AircraftFeatures.SingleEngine },
                new AircraftLimit(LimitKeys.Va, 100.0, "knots", LimitSource.POH, "POH"),
                new AircraftLimit(LimitKeys.Vne, 180.0, "knots", LimitSource.POH, "POH"));
            var resolver = new AircraftLimitResolver(new[] { profile }, new Dictionary<string, IReadOnlyList<AircraftLimit>>());
            var parts = new[] { MakePart("wing.ailerons") };

            var frame = new SensorFrame(new Dictionary<string, double>
            {
                ["ctx-sim-on-ground"] = 1.0,
                ["af-airspeed-indicated"] = 125.0,
                ["af-elevator-position"] = 0.0,
                ["af-aileron-position"] = -0.9,
                ["af-rudder-position"] = 0.0
            }, DateTime.UtcNow, 1.0);

            var result = engine.ApplyTick(parts, frame, dtSimHours: 5.0 / 3600.0, profile.Features, resolver, profile);

            Assert.DoesNotContain(result.Exceedances, e => e.RuleId == "control_surface_abrupt_above_va");
            Assert.DoesNotContain(result.Inspections, i => i.RuleId == "control_surface_abrupt_above_va");
        }

        [Fact]
        public void Speedbrake_SoComSpoilerAberto()
        {
            var engine = new PartWearEngine(PartsCatalog, DefaultRules);
            var profile = MakeProfile(
                new[] { AircraftFeatures.Jet, AircraftFeatures.MultiEngine, AircraftFeatures.Spoilers },
                new AircraftLimit(LimitKeys.Vno, 250.0, "knots", LimitSource.POH, "POH"),
                new AircraftLimit(LimitKeys.Vne, 340.0, "knots", LimitSource.POH, "POH"));
            var resolver = new AircraftLimitResolver(new[] { profile }, new Dictionary<string, IReadOnlyList<AircraftLimit>>());
            var parts = new[] { MakePart("wing.spoilers") };

            var frameClosed = new SensorFrame(new Dictionary<string, double>
            {
                ["ctx-sim-on-ground"] = 0.0,
                ["af-airspeed-indicated"] = 275.0,
                ["af-spoilers-handle-position"] = 0.0
            }, DateTime.UtcNow, 1.0);

            var resClosed = engine.ApplyTick(parts, frameClosed, dtSimHours: 2.0 / 3600.0, profile.Features, resolver, profile);
            Assert.DoesNotContain(resClosed.Exceedances, e => e.RuleId == "speedbrake_airspeed_vno_overspeed");

            var frameOpen = new SensorFrame(new Dictionary<string, double>
            {
                ["ctx-sim-on-ground"] = 0.0,
                ["af-airspeed-indicated"] = 275.0,
                ["af-spoilers-handle-position"] = 50.0
            }, DateTime.UtcNow, 1.0);

            var resOpen = engine.ApplyTick(parts, frameOpen, dtSimHours: 2.0 / 3600.0, profile.Features, resolver, profile);
            Assert.Contains(resOpen.Exceedances, e => e.RuleId == "speedbrake_airspeed_vno_overspeed");
        }

        [Fact]
        public void TremRecolhido_SemVle()
        {
            var engine = new PartWearEngine(PartsCatalog, DefaultRules);
            var profile = MakeProfile(
                new[] { AircraftFeatures.Piston, AircraftFeatures.SingleEngine, AircraftFeatures.RetractableGear },
                new AircraftLimit(LimitKeys.Vle, 140.0, "knots", LimitSource.POH, "POH"),
                new AircraftLimit(LimitKeys.Vne, 220.0, "knots", LimitSource.POH, "POH"));
            var resolver = new AircraftLimitResolver(new[] { profile }, new Dictionary<string, IReadOnlyList<AircraftLimit>>());
            var parts = new[] { MakePart("gear.actuator"), MakePart("gear.main_struts"), MakePart("gear.nose_strut") };

            var frame = new SensorFrame(new Dictionary<string, double>
            {
                ["ctx-sim-on-ground"] = 0.0,
                ["af-airspeed-indicated"] = 160.0,
                ["gear-position"] = 0.0,
                ["gear-handle-position"] = 0.0,
                ["gear-total-pct-extended"] = 0.0
            }, DateTime.UtcNow, 1.0);

            var result = engine.ApplyTick(parts, frame, dtSimHours: 2.0 / 3600.0, profile.Features, resolver, profile);

            Assert.DoesNotContain(result.Exceedances, e => e.RuleId == "gear_extended_overspeed_vle");
        }

        [Fact]
        public void TremEstendido_Vle()
        {
            var engine = new PartWearEngine(PartsCatalog, DefaultRules);
            var profile = MakeProfile(
                new[] { AircraftFeatures.Piston, AircraftFeatures.SingleEngine, AircraftFeatures.RetractableGear },
                new AircraftLimit(LimitKeys.Vle, 140.0, "knots", LimitSource.POH, "POH"),
                new AircraftLimit(LimitKeys.Vlo, 140.0, "knots", LimitSource.POH, "POH"),
                new AircraftLimit(LimitKeys.Vne, 220.0, "knots", LimitSource.POH, "POH"));
            var resolver = new AircraftLimitResolver(new[] { profile }, new Dictionary<string, IReadOnlyList<AircraftLimit>>());
            var parts = new[] { MakePart("gear.actuator"), MakePart("gear.main_struts"), MakePart("gear.nose_strut") };

            var frame = new SensorFrame(new Dictionary<string, double>
            {
                ["ctx-sim-on-ground"] = 0.0,
                ["af-airspeed-indicated"] = 160.0,
                ["gear-position"] = 100.0,
                ["gear-handle-position"] = 100.0,
                ["gear-total-pct-extended"] = 100.0
            }, DateTime.UtcNow, 1.0);

            var result = engine.ApplyTick(parts, frame, dtSimHours: 2.0 / 3600.0, profile.Features, resolver, profile);

            Assert.Contains(result.Exceedances, e => e.RuleId == "gear_extended_overspeed_vle");
            Assert.DoesNotContain(result.Exceedances, e => e.RuleId == "gear_operation_overspeed_vlo");
        }

        [Fact]
        public void TremEmTransito_Vlo()
        {
            var engine = new PartWearEngine(PartsCatalog, DefaultRules);
            var profile = MakeProfile(
                new[] { AircraftFeatures.Piston, AircraftFeatures.SingleEngine, AircraftFeatures.RetractableGear },
                new AircraftLimit(LimitKeys.Vle, 140.0, "knots", LimitSource.POH, "POH"),
                new AircraftLimit(LimitKeys.Vlo, 140.0, "knots", LimitSource.POH, "POH"),
                new AircraftLimit(LimitKeys.Vne, 220.0, "knots", LimitSource.POH, "POH"));
            var resolver = new AircraftLimitResolver(new[] { profile }, new Dictionary<string, IReadOnlyList<AircraftLimit>>());
            var parts = new[] { MakePart("gear.actuator"), MakePart("gear.main_struts"), MakePart("gear.nose_strut") };

            foreach (double pct in new[] { 0.0, 100.0 })
            {
                var frameStatic = new SensorFrame(new Dictionary<string, double>
                {
                    ["ctx-sim-on-ground"] = 0.0,
                    ["af-airspeed-indicated"] = 160.0,
                    ["gear-position"] = pct,
                    ["gear-handle-position"] = pct,
                    ["gear-total-pct-extended"] = pct
                }, DateTime.UtcNow, 1.0);

                var resStatic = engine.ApplyTick(parts, frameStatic, dtSimHours: 2.0 / 3600.0, profile.Features, resolver, profile);
                Assert.DoesNotContain(resStatic.Exceedances, e => e.RuleId == "gear_operation_overspeed_vlo");
            }

            var frameTransit = new SensorFrame(new Dictionary<string, double>
            {
                ["ctx-sim-on-ground"] = 0.0,
                ["af-airspeed-indicated"] = 160.0,
                ["gear-position"] = 50.0,
                ["gear-handle-position"] = 100.0,
                ["gear-total-pct-extended"] = 50.0
            }, DateTime.UtcNow, 1.0);

            var resTransit = engine.ApplyTick(parts, frameTransit, dtSimHours: 2.0 / 3600.0, profile.Features, resolver, profile);
            Assert.Contains(resTransit.Exceedances, e => e.RuleId == "gear_operation_overspeed_vlo");
        }

        /// <summary>
        /// B-50: GEAR TOTAL PCT EXTENDED é obsoleta (0 no SDK 2024; 1 nas gravações com o trem baixado).
        /// A posição do trem vem de gear-position (0 a 100), qualquer que seja o valor da obsoleta.
        /// </summary>
        [Theory]
        [InlineData(0.0)]
        [InlineData(1.0)]
        [InlineData(null)]
        public void TremBaixadoAcimaDaVle_DetectaSemOSensorObsoleto(double? pctObsoleto)
        {
            var engine = new PartWearEngine(PartsCatalog, DefaultRules);
            var profile = MakeProfile(
                new[] { AircraftFeatures.Turboprop, AircraftFeatures.RetractableGear },
                new AircraftLimit(LimitKeys.Vle, 182.0, "knots", LimitSource.POH, "POH"),
                new AircraftLimit(LimitKeys.Vlo, 182.0, "knots", LimitSource.POH, "POH"),
                new AircraftLimit(LimitKeys.Vne, 263.0, "knots", LimitSource.POH, "POH"));
            var resolver = new AircraftLimitResolver(new[] { profile }, new Dictionary<string, IReadOnlyList<AircraftLimit>>());
            var parts = new[] { MakePart("gear.actuator"), MakePart("gear.main_struts"), MakePart("gear.nose_strut") };

            foreach (var (pos, vle, vlo) in new[] { (100.0, true, false), (50.0, true, true), (0.0, false, false) })
            {
                engine.ResetExceedanceTracking();
                var values = new Dictionary<string, double>
                {
                    ["ctx-sim-on-ground"] = 0.0,
                    ["af-airspeed-indicated"] = 225.0,
                    ["gear-position"] = pos,
                    ["gear-handle-position"] = pos > 0 ? 100.0 : 0.0
                };
                if (pctObsoleto.HasValue) values["gear-total-pct-extended"] = pctObsoleto.Value;

                var result = engine.ApplyTick(parts, new SensorFrame(values, DateTime.UtcNow, 1.0), dtSimHours: 2.0 / 3600.0, profile.Features, resolver, profile);

                Assert.Equal(vle, result.Exceedances.Any(e => e.RuleId == "gear_extended_overspeed_vle"));
                Assert.Equal(vlo, result.Exceedances.Any(e => e.RuleId == "gear_operation_overspeed_vlo"));
            }
        }

        /// <summary>B-49: o limite é em %, então o torque em ft·lbf não pode ser comparado com ele.</summary>
        [Theory]
        [InlineData(95.0, false)]
        [InlineData(115.0, true)]
        public void TorqueDoTurboelice_UsaPercentualENaoLibrasPe(double torquePct, bool excede)
        {
            var engine = new PartWearEngine(PartsCatalog, DefaultRules);
            var profile = MakeProfile(
                new[] { AircraftFeatures.Turboprop },
                new AircraftLimit(LimitKeys.TorqueMaxPct, 100.0, "percent", LimitSource.ClassDefault, "classe"));
            var resolver = new AircraftLimitResolver(new[] { profile }, new Dictionary<string, IReadOnlyList<AircraftLimit>>());
            var parts = new[] { MakePart("engine.reduction_gearbox", 1), MakePart("engine.reduction_gearbox", 2) };

            var frame = new SensorFrame(new Dictionary<string, double>
            {
                ["ctx-sim-on-ground"] = 0.0,
                ["turb-eng-torque:1"] = 3078.0,
                ["turb-eng-torque:2"] = 3078.0,
                ["turb-max-torque-percent:1"] = torquePct,
                ["turb-max-torque-percent:2"] = torquePct
            }, DateTime.UtcNow, 1.0);

            var result = engine.ApplyTick(parts, frame, dtSimHours: 2.0 / 3600.0, profile.Features, resolver, profile);

            Assert.Equal(excede, result.Exceedances.Any(e => e.RuleId == "turboprop_torque_exceedance"));
        }

        [Fact]
        public void TorqueEmLibrasPe_NaoContaTransienteDePotencia()
        {
            var deriver = new PartEventDeriver();
            var features = new[] { AircraftFeatures.Turboprop };
            var events = new List<DerivedPartEvent>();
            for (int i = 0; i < 5; i++)
            {
                foreach (var (ftLb, dt) in new[] { (600.0, 1.0), (2200.0, 1.0), (2200.0, 2.5) })
                {
                    var frame = new SensorFrame(new Dictionary<string, double>
                    {
                        ["ctx-sim-on-ground"] = 0.0,
                        ["turb-eng-torque:1"] = ftLb
                    }, DateTime.UtcNow, 1.0);
                    events.AddRange(deriver.Update(frame, dt, features));
                }
            }

            Assert.DoesNotContain(events, e => e.MetricKey == WearRuleMetrics.RapidPowerTransientCycles);
        }

        [Fact]
        public void Layout_IncluiSoloESlew()
        {
            var registry = SensorRegistry.LoadDefault("sensor_registry.json");
            var layout = SensorLayout.Build(registry.Sensors, engineCount: 1);
            var allSlots = layout.Blocks.SelectMany(b => b.Slots).ToList();

            var groundSlot = allSlots.FirstOrDefault(s => s.Key == "ctx-sim-on-ground");
            var slewSlot = allSlots.FirstOrDefault(s => s.Key == "ctx-is-slew-active");

            Assert.NotNull(groundSlot);
            Assert.Equal("SIM ON GROUND", groundSlot!.SimVar);
            Assert.Equal("bool", groundSlot.Unit);

            Assert.NotNull(slewSlot);
            Assert.Equal("IS SLEW ACTIVE", slewSlot!.SimVar);
            Assert.Equal("bool", slewSlot.Unit);
        }

        [Fact]
        public void Va_GateInterrompido_ZeraDuracaoAcumulada()
        {
            var engine = new PartWearEngine(PartsCatalog, DefaultRules);
            var profile = MakeProfile(
                new[] { AircraftFeatures.Piston, AircraftFeatures.SingleEngine },
                new AircraftLimit(LimitKeys.Va, 100.0, "knots", LimitSource.POH, "POH"),
                new AircraftLimit(LimitKeys.Vne, 180.0, "knots", LimitSource.POH, "POH"));
            var resolver = new AircraftLimitResolver(new[] { profile }, new Dictionary<string, IReadOnlyList<AircraftLimit>>());
            var parts = new[] { MakePart("wing.ailerons") };

            var frameActive = new SensorFrame(new Dictionary<string, double>
            {
                ["ctx-sim-on-ground"] = 0.0,
                ["af-airspeed-indicated"] = 125.0,
                ["af-elevator-position"] = 0.0,
                ["af-aileron-position"] = -0.9,
                ["af-rudder-position"] = 0.0
            }, DateTime.UtcNow, 1.0);

            var frameNeutral = new SensorFrame(new Dictionary<string, double>
            {
                ["ctx-sim-on-ground"] = 0.0,
                ["af-airspeed-indicated"] = 125.0,
                ["af-elevator-position"] = 0.0,
                ["af-aileron-position"] = 0.1,
                ["af-rudder-position"] = 0.0
            }, DateTime.UtcNow, 1.0);

            engine.ApplyTick(parts, frameActive, dtSimHours: 2.0 / 3600.0, profile.Features, resolver, profile);
            engine.ApplyTick(parts, frameNeutral, dtSimHours: 1.0 / 3600.0, profile.Features, resolver, profile);

            // Se a duração anterior (2 s) tivesse sido preservada, +2 s disparariam a inspeção de 3 s.
            var afterReset = engine.ApplyTick(parts, frameActive, dtSimHours: 2.0 / 3600.0, profile.Features, resolver, profile);
            Assert.DoesNotContain(afterReset.Inspections, i => i.DefectCode == "FLIGHT_CONTROLS_OVERSTRESS_INSPECTION");
        }

        [Fact]
        public void Validate_ActivationEmRegraDeEvento_Lanca()
        {
            var rule = new WearRule(
                id: "ev_com_activation",
                description: "Regra de evento inválida com activation",
                kind: WearRuleKind.Event,
                appliesTo: new PartAppliesTo(),
                sensors: new[] { "af-elevator-position" },
                limitKey: null,
                direction: LimitDirection.Above,
                metric: WearRuleMetrics.TrimCycles,
                bands: new[] { new WearRuleBand("normal", 1.0, new[] { new WearRulePart("empennage.trim_actuator", DamagePerEventPct: 0.1) }) },
                inspection: null,
                nativeOverstress: null,
                source: "teste",
                activation: new WearRuleActivation(new[] { "af-elevator-position" }, 0.5));

            var catalog = new WearRuleCatalog(new[] { rule });
            Assert.Throws<InvalidDataException>(() => catalog.Validate());
        }

        [Fact]
        public void Validate_ActivationSensorForaDeSensors_Lanca()
        {
            var rule = new WearRule(
                id: "cont_sensor_ausente",
                description: "Regra contínua com sensor de activation fora de rule.Sensors",
                kind: WearRuleKind.Continuous,
                appliesTo: new PartAppliesTo(),
                sensors: new[] { "af-airspeed-indicated" },
                limitKey: LimitKeys.Va,
                direction: LimitDirection.Above,
                metric: null,
                bands: new[] { new WearRuleBand("caution", 1.0, new[] { new WearRulePart("empennage.elevator", Multiplier: 2.0) }) },
                inspection: null,
                nativeOverstress: null,
                source: "teste",
                activation: new WearRuleActivation(new[] { "af-elevator-position" }, 0.75));

            var catalog = new WearRuleCatalog(new[] { rule });
            Assert.Throws<InvalidDataException>(() => catalog.Validate());
        }

        [Fact]
        public void Validate_ActivationLimitesInvalidos_Lanca()
        {
            var ruleNegMin = new WearRule(
                id: "cont_min_negativo",
                description: "MinAbs negativo",
                kind: WearRuleKind.Continuous,
                appliesTo: new PartAppliesTo(),
                sensors: new[] { "af-airspeed-indicated", "af-elevator-position" },
                limitKey: LimitKeys.Va,
                direction: LimitDirection.Above,
                metric: null,
                bands: new[] { new WearRuleBand("caution", 1.0, new[] { new WearRulePart("empennage.elevator", Multiplier: 2.0) }) },
                inspection: null,
                nativeOverstress: null,
                source: "teste",
                activation: new WearRuleActivation(new[] { "af-elevator-position" }, -0.1));

            Assert.Throws<InvalidDataException>(() => new WearRuleCatalog(new[] { ruleNegMin }).Validate());

            var ruleMaxMenor = new WearRule(
                id: "cont_max_menor",
                description: "MaxAbs menor que MinAbs",
                kind: WearRuleKind.Continuous,
                appliesTo: new PartAppliesTo(),
                sensors: new[] { "af-airspeed-indicated", "gear-total-pct-extended" },
                limitKey: LimitKeys.Vlo,
                direction: LimitDirection.Above,
                metric: null,
                bands: new[] { new WearRuleBand("caution", 1.0, new[] { new WearRulePart("gear.actuator", Multiplier: 2.0) }) },
                inspection: null,
                nativeOverstress: null,
                source: "teste",
                activation: new WearRuleActivation(new[] { "gear-total-pct-extended" }, 50.0, 10.0));

            Assert.Throws<InvalidDataException>(() => new WearRuleCatalog(new[] { ruleMaxMenor }).Validate());
        }
    }
}
