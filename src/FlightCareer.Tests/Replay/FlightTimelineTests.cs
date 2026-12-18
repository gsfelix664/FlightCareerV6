using System;
using System.Collections.Generic;
using System.Text.Json;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Sensors;
using FlightCareer.Infrastructure.Replay;
using FlightCareer.Infrastructure.Services;
using Xunit;

namespace FlightCareer.Tests.Replay
{
    public class FlightTimelineTests
    {
        private static readonly JsonSerializerOptions TelemetryJsonOptions = new()
        {
            IncludeFields = true
        };

        private static SimInputEntry MakeTelEntry(DateTime utc, SimTelemetry tel)
        {
            var json = JsonSerializer.SerializeToElement(tel, TelemetryJsonOptions);
            return new SimInputEntry(0, "tel", json) { Utc = utc };
        }

        private static SensorFrame MakeFrame(DateTime utc)
        {
            return new SensorFrame(new Dictionary<string, double>(), utc, 1.0);
        }

        [Fact]
        public void Build_OrdersByUtc_InputBeforeFrameOnTie()
        {
            var t0 = new DateTime(2026, 12, 6, 12, 0, 0, 500, DateTimeKind.Utc);
            var t1 = new DateTime(2026, 12, 6, 12, 0, 1, 0, DateTimeKind.Utc);

            var frameEarly = MakeFrame(t0);
            var frameTie = MakeFrame(t1);
            var inputTie = MakeTelEntry(t1, new SimTelemetry { Title = "C172" });

            var timeline = FlightTimeline.Build(new[] { inputTie }, new[] { frameTie, frameEarly });

            Assert.Equal(3, timeline.Events.Count);
            Assert.Same(frameEarly, timeline.Events[0].Frame);
            Assert.Null(timeline.Events[0].Input);

            Assert.Same(inputTie, timeline.Events[1].Input);
            Assert.Null(timeline.Events[1].Frame);

            Assert.Same(frameTie, timeline.Events[2].Frame);
            Assert.Null(timeline.Events[2].Input);
            Assert.Equal(t0, timeline.StartUtc);
        }

        [Fact]
        public void FindAutoStart_AfterLastGroundRefuelBeforeLiftoff()
        {
            var baseUtc = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
            var inputs = new List<SimInputEntry>();

            for (int s = 0; s <= 59; s++)
            {
                double fuel = s switch
                {
                    <= 9 => 20.0,
                    < 30 => 25.0,
                    _ => 25.5
                };
                inputs.Add(MakeTelEntry(baseUtc.AddSeconds(s), new SimTelemetry
                {
                    Latitude = -22.859,
                    Longitude = -47.108,
                    OnGround = 1.0,
                    FuelTotalGallons = fuel
                }));
            }

            // Decolagem em 12:01:00 e abastecimento no ar (não deve contar)
            inputs.Add(MakeTelEntry(baseUtc.AddSeconds(60), new SimTelemetry
            {
                Latitude = -22.859,
                Longitude = -47.108,
                OnGround = 0.0,
                FuelTotalGallons = 25.5
            }));
            inputs.Add(MakeTelEntry(baseUtc.AddSeconds(120), new SimTelemetry
            {
                Latitude = -22.850,
                Longitude = -47.100,
                OnGround = 0.0,
                FuelTotalGallons = 30.0
            }));

            var timeline = FlightTimeline.Build(inputs, Array.Empty<SensorFrame>());
            var autoStart = timeline.FindAutoStartUtc();

            Assert.Equal(baseUtc.AddSeconds(32), autoStart);
        }

        [Fact]
        public void FindAutoStart_NoRefuel_FirstValidGroundTel()
        {
            var baseUtc = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
            var inputs = new[]
            {
                // Sim carregando: lat ~0, lon ~90, fora do solo
                MakeTelEntry(baseUtc, new SimTelemetry
                {
                    Latitude = 0.0,
                    Longitude = 90.0,
                    OnGround = 0.0,
                    FuelTotalGallons = 25.0
                }),
                // Posição inválida mesmo no solo também deve ser ignorada
                MakeTelEntry(baseUtc.AddSeconds(1), new SimTelemetry
                {
                    Latitude = 0.0,
                    Longitude = 0.0,
                    OnGround = 1.0,
                    FuelTotalGallons = 25.0
                }),
                // Primeiro tel válido no solo
                MakeTelEntry(baseUtc.AddSeconds(5), new SimTelemetry
                {
                    Latitude = -22.859,
                    Longitude = -47.108,
                    OnGround = 1.0,
                    FuelTotalGallons = 25.0
                }),
                MakeTelEntry(baseUtc.AddSeconds(10), new SimTelemetry
                {
                    Latitude = -22.859,
                    Longitude = -47.108,
                    OnGround = 1.0,
                    FuelTotalGallons = 25.0
                })
            };

            var timeline = FlightTimeline.Build(inputs, Array.Empty<SensorFrame>());
            Assert.Equal(baseUtc.AddSeconds(5), timeline.FindAutoStartUtc());
        }

        [Fact]
        public void FindAutoStart_NoValidGroundTel_Throws()
        {
            var baseUtc = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
            var inputs = new[]
            {
                MakeTelEntry(baseUtc, new SimTelemetry
                {
                    Latitude = 0.0,
                    Longitude = 90.0,
                    OnGround = 0.0
                }),
                MakeTelEntry(baseUtc.AddSeconds(1), new SimTelemetry
                {
                    Latitude = -22.859,
                    Longitude = -47.108,
                    OnGround = 0.0
                })
            };

            var timeline = FlightTimeline.Build(inputs, Array.Empty<SensorFrame>());
            Assert.Throws<InvalidOperationException>(() => timeline.FindAutoStartUtc());
        }

        [Fact]
        public void FinalGroundTel_IsLastLandingPosition()
        {
            var baseUtc = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
            var inputs = new[]
            {
                MakeTelEntry(baseUtc, new SimTelemetry
                {
                    Latitude = -22.859,
                    Longitude = -47.108,
                    OnGround = 1.0
                }),
                MakeTelEntry(baseUtc.AddSeconds(10), new SimTelemetry
                {
                    Latitude = -22.900,
                    Longitude = -47.200,
                    OnGround = 0.0
                }),
                MakeTelEntry(baseUtc.AddSeconds(20), new SimTelemetry
                {
                    Latitude = -23.508,
                    Longitude = -46.637,
                    OnGround = 1.0
                }),
                // Pacote final inválido ao fechar o sim não deve mascarar o último pouso válido
                MakeTelEntry(baseUtc.AddSeconds(25), new SimTelemetry
                {
                    Latitude = 0.0,
                    Longitude = 90.0,
                    OnGround = 1.0
                })
            };

            var timeline = FlightTimeline.Build(inputs, Array.Empty<SensorFrame>());
            var finalTel = timeline.FinalGroundTel();

            Assert.NotNull(finalTel);
            Assert.Equal(-23.508, finalTel!.Value.Latitude, 5);
            Assert.Equal(-46.637, finalTel.Value.Longitude, 5);
        }

        [Fact]
        public void FindLegEndUtc_TwoLegsWithLoadingScreen_EndsBeforeLoadingPackets()
        {
            var t0 = new DateTime(2026, 12, 8, 9, 0, 0, DateTimeKind.Utc);
            var inputs = new List<SimInputEntry>
            {
                MakeTelEntry(t0, new SimTelemetry { Latitude = -22.859, Longitude = -47.108, OnGround = 1.0, EngineRunning = 1.0 }),
                MakeTelEntry(t0.AddSeconds(10), new SimTelemetry { Latitude = -22.860, Longitude = -47.110, OnGround = 0.0, EngineRunning = 1.0 }),
                MakeTelEntry(t0.AddSeconds(60), new SimTelemetry { Latitude = -22.950, Longitude = -47.200, OnGround = 1.0, EngineRunning = 1.0 }),
                // Corte do motor e 30 s parado no solo
                MakeTelEntry(t0.AddSeconds(65), new SimTelemetry { Latitude = -22.950, Longitude = -47.200, OnGround = 1.0, EngineRunning = 0.0 }),
                MakeTelEntry(t0.AddSeconds(95), new SimTelemetry { Latitude = -22.950, Longitude = -47.200, OnGround = 1.0, EngineRunning = 0.0 }),
                // 5 pacotes da tela de carregamento (0/90)
                MakeTelEntry(t0.AddSeconds(100), new SimTelemetry { Latitude = 0.0, Longitude = 90.0, OnGround = 0.0, EngineRunning = 0.0 }),
                MakeTelEntry(t0.AddSeconds(101), new SimTelemetry { Latitude = 0.0, Longitude = 90.0, OnGround = 0.0, EngineRunning = 0.0 }),
                MakeTelEntry(t0.AddSeconds(102), new SimTelemetry { Latitude = 0.0, Longitude = 90.0, OnGround = 0.0, EngineRunning = 0.0 }),
                MakeTelEntry(t0.AddSeconds(103), new SimTelemetry { Latitude = 0.0, Longitude = 90.0, OnGround = 0.0, EngineRunning = 0.0 }),
                MakeTelEntry(t0.AddSeconds(104), new SimTelemetry { Latitude = 0.0, Longitude = 90.0, OnGround = 0.0, EngineRunning = 0.0 }),
                // Perna 2 noutro lugar
                MakeTelEntry(t0.AddSeconds(110), new SimTelemetry { Latitude = -23.500, Longitude = -46.600, OnGround = 1.0, EngineRunning = 0.0 }),
                MakeTelEntry(t0.AddSeconds(120), new SimTelemetry { Latitude = -23.500, Longitude = -46.600, OnGround = 1.0, EngineRunning = 1.0 })
            };
            var frames = new[] { MakeFrame(t0.AddSeconds(96)) };

            var timeline = FlightTimeline.Build(inputs, frames);
            var legEnd = timeline.FindLegEndUtc(t0);

            Assert.Equal(t0.AddSeconds(96), legEnd);
        }

        [Fact]
        public void FindLegEndUtc_TouchAndGo_DoesNotCut()
        {
            var t0 = new DateTime(2026, 12, 8, 9, 0, 0, DateTimeKind.Utc);
            var inputs = new[]
            {
                MakeTelEntry(t0, new SimTelemetry { Latitude = -22.859, Longitude = -47.108, OnGround = 1.0, EngineRunning = 1.0 }),
                MakeTelEntry(t0.AddSeconds(10), new SimTelemetry { Latitude = -22.860, Longitude = -47.110, OnGround = 0.0, EngineRunning = 1.0 }),
                // Toque-e-arremetida com motor ligado (não pode cortar)
                MakeTelEntry(t0.AddSeconds(30), new SimTelemetry { Latitude = -22.865, Longitude = -47.115, OnGround = 1.0, EngineRunning = 1.0 }),
                MakeTelEntry(t0.AddSeconds(35), new SimTelemetry { Latitude = -22.870, Longitude = -47.120, OnGround = 0.0, EngineRunning = 1.0 }),
                // Segundo pouso e corte real do motor
                MakeTelEntry(t0.AddSeconds(60), new SimTelemetry { Latitude = -22.859, Longitude = -47.108, OnGround = 1.0, EngineRunning = 1.0 }),
                MakeTelEntry(t0.AddSeconds(70), new SimTelemetry { Latitude = -22.859, Longitude = -47.108, OnGround = 1.0, EngineRunning = 0.0 }),
                MakeTelEntry(t0.AddSeconds(85), new SimTelemetry { Latitude = -22.859, Longitude = -47.108, OnGround = 1.0, EngineRunning = 0.0 }),
                MakeTelEntry(t0.AddSeconds(90), new SimTelemetry { Latitude = 0.0, Longitude = 90.0, OnGround = 1.0, EngineRunning = 0.0 })
            };

            var timeline = FlightTimeline.Build(inputs, Array.Empty<SensorFrame>());
            var legEnd = timeline.FindLegEndUtc(t0);

            Assert.Equal(t0.AddSeconds(85), legEnd);
        }

        [Fact]
        public void FindLegEndUtc_EngineRestart_EndsBeforeRestart()
        {
            var t0 = new DateTime(2026, 12, 8, 9, 0, 0, DateTimeKind.Utc);
            var inputs = new[]
            {
                MakeTelEntry(t0, new SimTelemetry { Latitude = -22.859, Longitude = -47.108, OnGround = 1.0, EngineRunning = 1.0 }),
                MakeTelEntry(t0.AddSeconds(10), new SimTelemetry { Latitude = -22.860, Longitude = -47.110, OnGround = 0.0, EngineRunning = 1.0 }),
                MakeTelEntry(t0.AddSeconds(30), new SimTelemetry { Latitude = -22.900, Longitude = -47.150, OnGround = 1.0, EngineRunning = 0.0 }),
                MakeTelEntry(t0.AddSeconds(90), new SimTelemetry { Latitude = -22.900, Longitude = -47.150, OnGround = 1.0, EngineRunning = 0.0 }),
                MakeTelEntry(t0.AddSeconds(95), new SimTelemetry { Latitude = -22.900, Longitude = -47.150, OnGround = 1.0, EngineRunning = 1.0 })
            };

            var timeline = FlightTimeline.Build(inputs, Array.Empty<SensorFrame>());
            var legEnd = timeline.FindLegEndUtc(t0);

            Assert.Equal(t0.AddSeconds(90), legEnd);
        }

        [Fact]
        public void FindLegEndUtc_Teleport_EndsBeforeJump()
        {
            var t0 = new DateTime(2026, 12, 8, 9, 0, 0, DateTimeKind.Utc);
            var inputs = new[]
            {
                MakeTelEntry(t0, new SimTelemetry { Latitude = -22.859, Longitude = -47.108, OnGround = 1.0, EngineRunning = 1.0 }),
                MakeTelEntry(t0.AddSeconds(10), new SimTelemetry { Latitude = -22.860, Longitude = -47.110, OnGround = 0.0, EngineRunning = 1.0 }),
                MakeTelEntry(t0.AddSeconds(30), new SimTelemetry { Latitude = -22.900, Longitude = -47.150, OnGround = 1.0, EngineRunning = 0.0 }),
                MakeTelEntry(t0.AddSeconds(40), new SimTelemetry { Latitude = -22.900, Longitude = -47.150, OnGround = 1.0, EngineRunning = 0.0 }),
                // Teleporte ~5 NM adiante com motor desligado no solo
                MakeTelEntry(t0.AddSeconds(42), new SimTelemetry { Latitude = -22.985, Longitude = -47.150, OnGround = 1.0, EngineRunning = 0.0 })
            };

            var timeline = FlightTimeline.Build(inputs, Array.Empty<SensorFrame>());
            var legEnd = timeline.FindLegEndUtc(t0);

            Assert.Equal(t0.AddSeconds(40), legEnd);
        }

        [Fact]
        public void FindLegEndUtc_NoEngineCut_ReturnsNull()
        {
            var t0 = new DateTime(2026, 12, 8, 9, 0, 0, DateTimeKind.Utc);
            var inputs = new[]
            {
                MakeTelEntry(t0, new SimTelemetry { Latitude = -22.859, Longitude = -47.108, OnGround = 1.0, EngineRunning = 1.0 }),
                MakeTelEntry(t0.AddSeconds(10), new SimTelemetry { Latitude = -22.860, Longitude = -47.110, OnGround = 0.0, EngineRunning = 1.0 }),
                MakeTelEntry(t0.AddSeconds(30), new SimTelemetry { Latitude = -22.870, Longitude = -47.120, OnGround = 0.0, EngineRunning = 1.0 })
            };

            var timeline = FlightTimeline.Build(inputs, Array.Empty<SensorFrame>());

            Assert.Null(timeline.FindLegEndUtc(t0));
        }

        [Fact]
        public void FindLegEndUtc_EngineCutInFlightWithBounce_WaitsForStop()
        {
            var t0 = new DateTime(2026, 12, 8, 9, 37, 0, DateTimeKind.Utc);
            var inputs = new[]
            {
                MakeTelEntry(t0, new SimTelemetry { Latitude = -23.506, Longitude = -48.000, OnGround = 1.0, EngineRunning = 1.0, GroundSpeed = 0.0 }),
                MakeTelEntry(t0.AddSeconds(10), new SimTelemetry { Latitude = -23.400, Longitude = -47.900, OnGround = 0.0, EngineRunning = 1.0, GroundSpeed = 65.0 }),
                // Motor apaga em voo
                MakeTelEntry(t0.AddSeconds(120), new SimTelemetry { Latitude = -23.242, Longitude = -47.689, OnGround = 0.0, EngineRunning = 0.0, GroundSpeed = 50.0 }),
                // Toque a 40 kt e quique em 126 s
                MakeTelEntry(t0.AddSeconds(125), new SimTelemetry { Latitude = -23.241, Longitude = -47.689, OnGround = 1.0, EngineRunning = 0.0, GroundSpeed = 40.0 }),
                MakeTelEntry(t0.AddSeconds(126), new SimTelemetry { Latitude = -23.241, Longitude = -47.689, OnGround = 0.0, EngineRunning = 0.0, GroundSpeed = 38.0 }),
                // Rolagem e parada completa
                MakeTelEntry(t0.AddSeconds(128), new SimTelemetry { Latitude = -23.241, Longitude = -47.689, OnGround = 1.0, EngineRunning = 0.0, GroundSpeed = 20.0 }),
                MakeTelEntry(t0.AddSeconds(132), new SimTelemetry { Latitude = -23.241, Longitude = -47.689, OnGround = 1.0, EngineRunning = 0.0, GroundSpeed = 0.0 }),
                MakeTelEntry(t0.AddSeconds(142), new SimTelemetry { Latitude = -23.241, Longitude = -47.689, OnGround = 1.0, EngineRunning = 0.0, GroundSpeed = 0.0 }),
                // Tela de carregamento depois da parada
                MakeTelEntry(t0.AddSeconds(145), new SimTelemetry { Latitude = 0.0, Longitude = 90.0, OnGround = 0.0, EngineRunning = 0.0, GroundSpeed = 0.0 })
            };

            var timeline = FlightTimeline.Build(inputs, Array.Empty<SensorFrame>());
            var legEnd = timeline.FindLegEndUtc(t0);

            Assert.Equal(t0.AddSeconds(142), legEnd);
        }

        [Fact]
        public void Slice_KeepsOrderAndBounds()
        {
            var t0 = new DateTime(2026, 12, 8, 9, 0, 0, DateTimeKind.Utc);
            var inputs = new[]
            {
                MakeTelEntry(t0, new SimTelemetry { Altitude = 100 }),
                MakeTelEntry(t0.AddSeconds(10), new SimTelemetry { Altitude = 200 }),
                MakeTelEntry(t0.AddSeconds(20), new SimTelemetry { Altitude = 300 }),
                MakeTelEntry(t0.AddSeconds(30), new SimTelemetry { Altitude = 400 })
            };
            var frames = new[]
            {
                MakeFrame(t0.AddSeconds(5)),
                MakeFrame(t0.AddSeconds(10)),
                MakeFrame(t0.AddSeconds(25))
            };

            var timeline = FlightTimeline.Build(inputs, frames);
            var sliced = timeline.Slice(t0.AddSeconds(10), t0.AddSeconds(20));

            Assert.Equal(t0.AddSeconds(10), sliced.StartUtc);
            Assert.Equal(3, sliced.Events.Count);
            Assert.NotNull(sliced.Events[0].Input);
            Assert.Equal(200, sliced.Events[0].Input!.As<SimTelemetry>().Altitude);
            Assert.NotNull(sliced.Events[1].Frame);
            Assert.Equal(t0.AddSeconds(10), sliced.Events[1].Utc);
            Assert.NotNull(sliced.Events[2].Input);
            Assert.Equal(300, sliced.Events[2].Input!.As<SimTelemetry>().Altitude);
        }
    }
}
