using System;
using FlightCareer.Domain.Fuel;
using Xunit;

namespace FlightCareer.Tests.Fuel
{
    public class FuelRiseDetectorTests
    {
        private static readonly DateTime T0 = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);

        [Fact]
        public void Update_SubidaInstantaneaNoSolo_CobraDepoisDe10s()
        {
            var detector = new FuelRiseDetector(0.5);

            Assert.Null(detector.Update(7.0, true, T0));
            Assert.Null(detector.Update(15.8, true, T0.AddSeconds(1)));
            Assert.True(detector.InProgress);
            Assert.Null(detector.Update(15.8, true, T0.AddSeconds(10)));

            var delivered = detector.Update(15.8, true, T0.AddSeconds(11));
            Assert.NotNull(delivered);
            Assert.Equal(8.8, delivered!.Value, 2);
            Assert.False(detector.InProgress);
        }

        [Fact]
        public void Update_ConsumoGradualNoSolo_BaixaABase()
        {
            var detector = new FuelRiseDetector(0.5);

            Assert.Null(detector.Update(7.0, true, T0));
            Assert.Null(detector.Update(6.8, true, T0.AddSeconds(1)));
            Assert.Null(detector.Update(6.6, true, T0.AddSeconds(2)));
            Assert.Equal(6.6, detector.BaseGallons, 2);

            Assert.Null(detector.Update(16.6, true, T0.AddSeconds(3)));
            var delivered = detector.Update(16.6, true, T0.AddSeconds(13));
            Assert.NotNull(delivered);
            Assert.Equal(10.0, delivered!.Value, 2);
        }

        [Fact]
        public void Update_QuedaBruscaIsolada_NaoBaixaABase()
        {
            var detector = new FuelRiseDetector(0.5);

            Assert.Null(detector.Update(20.0, true, T0));
            Assert.Null(detector.Update(0.0, true, T0.AddSeconds(1)));
            Assert.Equal(20.0, detector.BaseGallons, 2);

            Assert.Null(detector.Update(20.0, true, T0.AddSeconds(2)));
            Assert.Null(detector.Update(20.0, true, T0.AddSeconds(12)));
            Assert.Equal(20.0, detector.BaseGallons, 2);
            Assert.False(detector.InProgress);
        }

        [Fact]
        public void Update_PicoIsolado_NaoCobra()
        {
            var detector = new FuelRiseDetector(0.5);

            Assert.Null(detector.Update(20.0, true, T0));
            Assert.Null(detector.Update(40.0, true, T0.AddSeconds(1)));
            Assert.True(detector.InProgress);

            for (int s = 2; s <= 12; s++)
            {
                Assert.Null(detector.Update(20.0, true, T0.AddSeconds(s)));
            }

            Assert.False(detector.InProgress);
            Assert.Equal(20.0, detector.BaseGallons, 2);
        }

        [Fact]
        public void Update_SubidaAbaixoDaTolerancia_Ignora()
        {
            var detector = new FuelRiseDetector(0.5);

            Assert.Null(detector.Update(10.0, true, T0));
            for (int s = 1; s <= 20; s++)
            {
                Assert.Null(detector.Update(10.4, true, T0.AddSeconds(s)));
            }

            Assert.False(detector.InProgress);
        }

        [Fact]
        public void Update_CaminhaoGradual_CompletaDezSegundosDepoisDaUltimaSubida()
        {
            var detector = new FuelRiseDetector(0.5);

            for (int s = 0; s <= 8; s++)
            {
                Assert.Null(detector.Update(10.0 + s, true, T0.AddSeconds(s)));
            }

            Assert.Null(detector.Update(18.0, true, T0.AddSeconds(17)));

            var delivered = detector.Update(18.0, true, T0.AddSeconds(18));
            Assert.NotNull(delivered);
            Assert.Equal(8.0, delivered!.Value, 2);
        }

        [Fact]
        public void Update_DecolagemDuranteEntrega_CobraNaDecolagem()
        {
            var detector = new FuelRiseDetector(0.5);

            Assert.Null(detector.Update(10.0, true, T0));
            Assert.Null(detector.Update(20.0, true, T0.AddSeconds(1)));
            Assert.True(detector.InProgress);

            var delivered = detector.Update(19.9, false, T0.AddSeconds(5));
            Assert.NotNull(delivered);
            Assert.Equal(9.9, delivered!.Value, 2);
            Assert.False(detector.HasBaseline);
            Assert.False(detector.InProgress);
        }

        [Fact]
        public void Update_SubidaEmVoo_NaoCobra()
        {
            var detector = new FuelRiseDetector(0.5);

            Assert.Null(detector.Update(10.0, false, T0));
            Assert.Null(detector.Update(30.0, false, T0.AddSeconds(1)));
            Assert.Null(detector.Update(30.0, false, T0.AddSeconds(15)));
            Assert.False(detector.HasBaseline);
            Assert.False(detector.InProgress);
        }

        [Fact]
        public void Update_DuasEntregasNaMesmaEscala_CobraCadaUmaUmaVez()
        {
            var detector = new FuelRiseDetector(0.5);

            Assert.Null(detector.Update(10.0, true, T0));
            Assert.Null(detector.Update(15.0, true, T0.AddSeconds(1)));
            var first = detector.Update(15.0, true, T0.AddSeconds(11));
            Assert.NotNull(first);
            Assert.Equal(5.0, first!.Value, 2);

            Assert.Null(detector.Update(22.0, true, T0.AddSeconds(12)));
            var second = detector.Update(22.0, true, T0.AddSeconds(22));
            Assert.NotNull(second);
            Assert.Equal(7.0, second!.Value, 2);

            Assert.Equal(12.0, first.Value + second.Value, 2);
        }

        [Fact]
        public void Complete_EntregaEmAndamento_RetornaGaloes()
        {
            var detector = new FuelRiseDetector(0.5);

            Assert.Null(detector.Update(10.0, true, T0));
            Assert.Null(detector.Update(14.0, true, T0.AddSeconds(1)));

            var delivered = detector.Complete(14.5);
            Assert.NotNull(delivered);
            Assert.Equal(4.5, delivered!.Value, 2);
            Assert.False(detector.InProgress);
            Assert.Equal(14.5, detector.BaseGallons, 2);
        }

        [Fact]
        public void Complete_SemEntrega_RetornaNull()
        {
            var detector = new FuelRiseDetector(0.5);

            Assert.Null(detector.Complete(10.0));

            Assert.Null(detector.Update(10.0, true, T0));
            Assert.Null(detector.Complete(10.0));
        }

        [Fact]
        public void Update_ValorNaoFinitoOuNegativo_Ignora()
        {
            var detector = new FuelRiseDetector(0.5);

            Assert.Null(detector.Update(10.0, true, T0));
            Assert.Null(detector.Update(double.NaN, true, T0.AddSeconds(1)));
            Assert.Null(detector.Update(double.PositiveInfinity, true, T0.AddSeconds(2)));
            Assert.Null(detector.Update(double.NegativeInfinity, true, T0.AddSeconds(3)));
            Assert.Null(detector.Update(-1.0, true, T0.AddSeconds(4)));

            Assert.Equal(10.0, detector.BaseGallons, 2);
            Assert.False(detector.InProgress);
        }

        [Fact]
        public void Update_SegmentoNoAr_ConsumoDeCruzeiroEAbastecimento()
        {
            var detector = new FuelRiseDetector(0.5);

            Assert.Null(detector.Update(30.0, inSegment: true, T0));
            Assert.Null(detector.Update(29.8, inSegment: true, T0.AddSeconds(1)));
            Assert.Null(detector.Update(29.6, inSegment: true, T0.AddSeconds(2)));
            Assert.Null(detector.Update(29.4, inSegment: true, T0.AddSeconds(3)));

            Assert.Null(detector.Update(39.4, inSegment: true, T0.AddSeconds(4)));
            Assert.True(detector.InProgress);
            Assert.Null(detector.Update(39.4, inSegment: true, T0.AddSeconds(13)));

            var delivered = detector.Update(39.4, inSegment: true, T0.AddSeconds(14));
            Assert.NotNull(delivered);
            Assert.Equal(10.0, delivered!.Value, 2);
            Assert.False(detector.InProgress);
        }

        [Fact]
        public void Update_SaiDoSegmentoDuranteEntrega_ConcluiNaSaida()
        {
            var detector = new FuelRiseDetector(0.5);

            Assert.Null(detector.Update(20.0, inSegment: true, T0));
            Assert.Null(detector.Update(25.0, inSegment: true, T0.AddSeconds(1)));
            Assert.True(detector.InProgress);

            var delivered = detector.Update(24.9, inSegment: false, T0.AddSeconds(5));
            Assert.NotNull(delivered);
            Assert.Equal(4.9, delivered!.Value, 2);
            Assert.False(detector.HasBaseline);
            Assert.False(detector.InProgress);
        }
    }
}
