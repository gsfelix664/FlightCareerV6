using FlightCareer.Domain.Components;
using Xunit;

namespace FlightCareer.Tests.Components
{
    public class SlowTouchdownEstimatorTests
    {
        [Fact]
        public void PrimeiroQuadro_NaoContaContato()
        {
            var estimator = new SlowTouchdownEstimator();
            estimator.Reset();

            Assert.False(estimator.Update(true, -200));
            Assert.False(estimator.HasContact);
            Assert.Equal(0, estimator.ContactFpm);
        }

        [Fact]
        public void ArParaSolo_GuardaVsDoPrimeiroQuadroNoSolo()
        {
            var estimator = new SlowTouchdownEstimator();

            Assert.False(estimator.Update(false, -246));
            Assert.True(estimator.Update(true, -127.8));
            Assert.Equal(127.8, estimator.ContactFpm, precision: 4);

            Assert.False(estimator.Update(true, -61));
            Assert.Equal(127.8, estimator.ContactFpm, precision: 4);
        }

        [Fact]
        public void SoloContinuo_NaoGeraNovoContato()
        {
            var estimator = new SlowTouchdownEstimator();
            estimator.Update(false, -200);
            Assert.True(estimator.Update(true, -128));

            double[] vsNoSolo = [-40, -55, -70, -85, -100, -110, -120, -60, -45, -95];
            foreach (double vs in vsNoSolo)
            {
                Assert.False(estimator.Update(true, vs));
                Assert.Equal(128, estimator.ContactFpm);
            }
        }

        [Fact]
        public void Quique_GeraSegundoContato()
        {
            var estimator = new SlowTouchdownEstimator();
            estimator.Update(false, -200);

            Assert.True(estimator.Update(true, -150));
            Assert.Equal(150, estimator.ContactFpm);

            Assert.False(estimator.Update(false, 50));
            Assert.True(estimator.Update(true, -300));
            Assert.Equal(300, estimator.ContactFpm);
        }

        [Fact]
        public void ContatoSubindo_DaZero()
        {
            var estimator = new SlowTouchdownEstimator();
            estimator.Update(false, -50);

            Assert.True(estimator.Update(true, 80));
            Assert.True(estimator.HasContact);
            Assert.Equal(0, estimator.ContactFpm);
        }

        [Fact]
        public void RateOr_SemContato_UsaDescidaAtual()
        {
            var estimator = new SlowTouchdownEstimator();

            Assert.Equal(90, estimator.RateOr(-90));
            Assert.Equal(0, estimator.RateOr(30));

            estimator.Update(false, -150);
            Assert.True(estimator.Update(true, -140));
            Assert.Equal(140, estimator.RateOr(-500));
        }

        [Fact]
        public void Atitude_PiorEntreUltimoNoArEPrimeiroNoSolo()
        {
            var estimator = new SlowTouchdownEstimator();
            estimator.Update(false, -300, noseUpDeg: 2, bankDeg: -12);
            Assert.True(estimator.Update(true, -250, noseUpDeg: 6, bankDeg: 3));

            Assert.Equal(12, estimator.ContactBankDeg, precision: 4);
            Assert.Equal(6, estimator.ContactNoseUpDeg, precision: 4);
            Assert.Equal(12, estimator.BankOr(0), precision: 4);
            Assert.Equal(6, estimator.NoseUpOr(0), precision: 4);

            // Quadros seguintes no solo não mudam a atitude do contato
            Assert.False(estimator.Update(true, -20, noseUpDeg: 0, bankDeg: 0));
            Assert.Equal(12, estimator.ContactBankDeg, precision: 4);
        }

        [Fact]
        public void Atitude_NarizParaBaixoMantemSinal()
        {
            var estimator = new SlowTouchdownEstimator();
            estimator.Update(false, -500, noseUpDeg: -9, bankDeg: 1);
            Assert.True(estimator.Update(true, -400, noseUpDeg: 1, bankDeg: 2));

            Assert.Equal(-9, estimator.ContactNoseUpDeg, precision: 4);
            Assert.Equal(2, estimator.ContactBankDeg, precision: 4);
        }

        [Fact]
        public void AtitudeOr_SemContato_UsaQuadroAtual()
        {
            var estimator = new SlowTouchdownEstimator();

            Assert.Equal(7, estimator.BankOr(-7), precision: 4);
            Assert.Equal(-3, estimator.NoseUpOr(-3), precision: 4);
        }

        [Fact]
        public void Reset_EsqueceContato()
        {
            var estimator = new SlowTouchdownEstimator();
            estimator.Update(false, -180);
            Assert.True(estimator.Update(true, -135));
            Assert.True(estimator.HasContact);

            estimator.Reset();

            Assert.False(estimator.HasContact);
            Assert.Equal(0, estimator.ContactFpm);
            Assert.False(estimator.Update(true, -180));
            Assert.False(estimator.HasContact);
        }
    }
}
