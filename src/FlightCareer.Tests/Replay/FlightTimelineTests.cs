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
    }
}
