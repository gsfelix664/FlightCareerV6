using System;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions;

public class MissionPinFanTests
{
    private const double Tol = 1e-6;

    [Fact]
    public void Offsets_Zero_Vazio()
    {
        Assert.Empty(MissionPinFan.Offsets(0));
    }

    [Fact]
    public void Offsets_Um_FicaEmCimaNoRaioMinimo()
    {
        var o = Assert.Single(MissionPinFan.Offsets(1));
        Assert.Equal(0, o.Dx, Tol);
        Assert.Equal(-60, o.Dy, Tol);
    }

    [Fact]
    public void Offsets_Dois_EmCimaEEmBaixo()
    {
        // corda de 2 pinos = 2r ⇒ r = 55, abaixo do mínimo 60
        var o = MissionPinFan.Offsets(2);
        Assert.Equal(-60, o[0].Dy, Tol);
        Assert.Equal(60, o[1].Dy, Tol);
        Assert.Equal(0, o[1].Dx, Tol);
    }

    [Fact]
    public void Offsets_Quatro_SentidoHorario()
    {
        var o = MissionPinFan.Offsets(4);
        double r = 110.0 / (2.0 * Math.Sin(Math.PI / 4)); // ≈ 77,78
        Assert.Equal(-r, o[0].Dy, Tol); // em cima
        Assert.Equal(r, o[1].Dx, Tol);  // direita
        Assert.Equal(r, o[2].Dy, Tol);  // embaixo
        Assert.Equal(-r, o[3].Dx, Tol); // esquerda
    }

    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(12)]
    public void Offsets_VizinhosNuncaMaisPertoQueOEspacamento(int n)
    {
        var o = MissionPinFan.Offsets(n);
        for (int i = 0; i < n; i++)
        {
            var a = o[i];
            var b = o[(i + 1) % n];
            double d = Math.Sqrt(Math.Pow(a.Dx - b.Dx, 2) + Math.Pow(a.Dy - b.Dy, 2));
            Assert.True(d >= 110 - Tol, $"n={n}, i={i}: {d}");
        }
    }

    [Fact]
    public void Radius_Doze_CrescePelaCorda()
    {
        Assert.Equal(110.0 / (2.0 * Math.Sin(Math.PI / 12)), MissionPinFan.Radius(12), Tol);
    }
}
