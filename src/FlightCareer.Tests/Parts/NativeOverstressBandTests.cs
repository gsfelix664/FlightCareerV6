using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Limits;
using FlightCareer.Domain.Parts;
using FlightCareer.Domain.Sensors;
using Xunit;

namespace FlightCareer.Tests.Parts
{
    /// <summary>B-27: com limite de classe, o estresse nativo do MSFS abre só a faixa leve e sobe com a taxa.</summary>
    public class NativeOverstressBandTests
    {
        private const double Redline = 2700.0;
        private static readonly string[] Features = { "piston", "singleEngine", "fixedGear" };
        private static readonly PartCatalog Parts = PartCatalog.LoadDefault();
        private static readonly WearRuleCatalog Rules = WearRuleCatalog.LoadDefault();

        private static (List<string> Notes, List<string> Inspections) Run(
            double rate, double rpm = 2500.0, double cht = 180.0, double level = 0.9, int seconds = 60,
            LimitSource source = LimitSource.ClassDefault)
        {
            var limits = new List<AircraftLimit>
            {
                new(LimitKeys.RpmRedline, Redline, "rpm", source, "teste"),
                new(LimitKeys.ChtMax, 238.0, "celsius", source, "teste")
            };
            var profile = new AircraftLimitProfile("T", "A", 1, new[] { "T" }, new[] { "T" }, limits, Features, 1);
            var resolver = new AircraftLimitResolver(new[] { profile }, new Dictionary<string, IReadOnlyList<AircraftLimit>>());
            var engine = new PartWearEngine(Parts, Rules);
            var parts = new[] { new AircraftPart { Id = Guid.NewGuid(), PartId = "engine.cylinders", EngineIndex = 1, Health = 100.0 } };
            var frame = new SensorFrame(new Dictionary<string, double>
            {
                ["eng-rpm:1"] = rpm,
                ["eng-max-reached-rpm:1"] = rpm,
                ["eng-cht:1"] = cht,
                ["eng-max-cht"] = cht,
                ["eng-combustion:1"] = 1.0,
                ["nw-overstress-rate-39"] = rate,
                ["nw-level-39"] = level
            }, DateTime.UtcNow, 1.0);

            var notes = new List<string>();
            var inspections = new List<string>();
            for (int i = 0; i < seconds; i++)
            {
                var r = engine.ApplyTick(parts, frame, 1.0 / 3600.0, Features, resolver, profile);
                notes.AddRange(r.Exceedances.Select(e => $"{e.RuleId}:{e.Notes}"));
                inspections.AddRange(r.Inspections.Select(x => x.DefectCode));
            }
            return (notes.Distinct().ToList(), inspections);
        }

        private static void AssertOnly(List<string> notes, string rule, string band)
        {
            var mine = notes.Where(n => n.StartsWith(rule + ":", StringComparison.Ordinal)).ToList();
            Assert.NotEmpty(mine);
            Assert.All(mine, n => Assert.Contains($"'{band}'", n));
        }

        [Theory]
        [InlineData(0.9)]
        [InlineData(1.0)] // dano por estresse desligado no simulador: também não vai direto à severa
        public void SinalGravadoNoC152_AbreSoCautela_SemInspecao(double level)
        {
            var (notes, inspections) = Run(0.00168, level: level); // maior taxa na faixa de 2650 RPM do voo de 08/12

            AssertOnly(notes, "piston_rpm_overspeed", "caution");
            AssertOnly(notes, "piston_cht_overheat", "caution");
            Assert.Empty(inspections);
        }

        [Fact]
        public void TaxaAlta_SobeAFaixaDeRpm_MasNaoADeCht()
        {
            var warning = Run(0.0022);
            AssertOnly(warning.Notes, "piston_rpm_overspeed", "warning");
            Assert.Empty(warning.Inspections);

            var severe = Run(0.0035);
            AssertOnly(severe.Notes, "piston_rpm_overspeed", "severe");
            AssertOnly(severe.Notes, "piston_cht_overheat", "caution");
            Assert.Equal(new[] { "ENGINE_OVERSPEED_INSPECTION" }, severe.Inspections);
        }

        [Fact]
        public void ValorMedidoSevero_VenceACautelaNativa()
        {
            var (notes, inspections) = Run(0.0005, rpm: Redline * 1.09);
            AssertOnly(notes, "piston_rpm_overspeed", "severe");
            Assert.Contains("ENGINE_OVERSPEED_INSPECTION", inspections);
        }

        [Fact]
        public void LimiteDoPoh_IgnoraOSinalNativo()
        {
            Assert.Empty(Run(0.0035, source: LimitSource.POH).Notes);
        }

        [Theory]
        [InlineData(0.0, -1)]
        [InlineData(0.0001, -1)]
        [InlineData(0.0015, 0)]
        [InlineData(0.002, 1)]
        [InlineData(0.003, 2)]
        [InlineData(double.NaN, -1)]
        public void FaixaPelaTaxa(double rate, int expected)
        {
            Assert.Equal(expected, new NativeOverstress(39, 0.0001, new[] { 0.002, 0.003 }).BandIndexFor(rate, 3));
            Assert.Equal(Math.Min(expected, 0), new NativeOverstress(39, 0.0001).BandIndexFor(rate, 3));
        }
    }
}
