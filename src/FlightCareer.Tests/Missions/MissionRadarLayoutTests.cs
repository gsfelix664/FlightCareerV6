using System;
using System.Collections.Generic;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions;

public class MissionRadarLayoutTests
{
    [Fact]
    public void AirportsOf_DestinoEEscalas_Normalizados()
    {
        var set = MissionRadarLayout.AirportsOf(" sbsj", new[] { "sbjd", "", null });

        Assert.Equal(2, set.Count);
        Assert.Contains("SBSJ", set);
        Assert.Contains("SBJD", set);
    }

    [Fact]
    public void Airports_AgrupaPorDestino_ContaMissoes()
    {
        var inputs = new[]
        {
            new RadarMissionInput("1", "SBJD", -23.18, -46.94, null, "VFR"),
            new RadarMissionInput("2", " sbjd", -23.18, -46.94, null, "VFR"),
            new RadarMissionInput("3", "SBMT", -23.51, -46.63, null, "VFR")
        };

        var result = MissionRadarLayout.Airports(inputs, "SBSJ");

        Assert.Equal(2, result.Count);
        Assert.Equal("SBJD", result[0].Icao);
        Assert.Equal(2, result[0].MissionCount);
        Assert.Equal("SBMT", result[1].Icao);
        Assert.Equal(1, result[1].MissionCount);
    }

    [Fact]
    public void Airports_EscalaViraPonto()
    {
        var inputs = new[]
        {
            new RadarMissionInput(
                "1",
                "SBSJ",
                -23.22,
                -45.86,
                new[] { new RadarStop("SBJD", -23.18, -46.94) },
                "VFR")
        };

        var result = MissionRadarLayout.Airports(inputs, "SBSJ");

        Assert.Equal(2, result.Count);
        Assert.Equal("SBJD", result[0].Icao);
        Assert.Equal(1, result[0].MissionCount);
        Assert.Equal("SBSJ", result[1].Icao);
        Assert.Equal(1, result[1].MissionCount);
    }

    [Fact]
    public void Airports_MissaoContaUmaVezPorAeroporto()
    {
        var inputs = new[]
        {
            new RadarMissionInput(
                "1",
                "SBJD",
                -23.18,
                -46.94,
                new[] { new RadarStop("sbjd", -23.18, -46.94) },
                "VFR")
        };

        var result = MissionRadarLayout.Airports(inputs, "SBSJ");

        var ap = Assert.Single(result);
        Assert.Equal("SBJD", ap.Icao);
        Assert.Equal(1, ap.MissionCount);
    }

    [Fact]
    public void Airports_MarcaOrigem()
    {
        var inputs = new[]
        {
            new RadarMissionInput("1", "SBSJ", -23.22, -45.86, null, "VFR"),
            new RadarMissionInput("2", "SBJD", -23.18, -46.94, null, "VFR")
        };

        var withOrigin = MissionRadarLayout.Airports(inputs, " sbsj ");
        Assert.Equal(2, withOrigin.Count);
        Assert.False(withOrigin[0].IsOrigin); // SBJD
        Assert.True(withOrigin[1].IsOrigin);  // SBSJ

        var withoutOrigin = MissionRadarLayout.Airports(inputs, null);
        Assert.All(withoutOrigin, ap => Assert.False(ap.IsOrigin));
    }

    [Fact]
    public void Airports_IgnoraSemIcaoOuSemCoordenada()
    {
        Assert.Empty(MissionRadarLayout.Airports(null, "SBSJ"));
        Assert.Empty(MissionRadarLayout.Airports(Array.Empty<RadarMissionInput>(), "SBSJ"));

        var inputs = new[]
        {
            new RadarMissionInput("1", "", -23.18, -46.94, null, "VFR"),
            new RadarMissionInput("2", null, -23.18, -46.94, null, "VFR"),
            new RadarMissionInput("3", "SBMT", 0, 0,
                new[]
                {
                    new RadarStop("", -23.5, -46.6),
                    new RadarStop(null, -23.5, -46.6),
                    new RadarStop("SDAI", 0, 0),
                    new RadarStop("SBJD", -23.18, -46.94)
                },
                "VFR")
        };

        var result = MissionRadarLayout.Airports(inputs, "SBSJ");

        var ap = Assert.Single(result);
        Assert.Equal("SBJD", ap.Icao);
        Assert.Equal(1, ap.MissionCount);
    }

    [Fact]
    public void Airports_PosicaoDaPrimeiraOcorrencia()
    {
        var inputs = new[]
        {
            new RadarMissionInput("1", "SBJD", -23.18, -46.94, null, "VFR"),
            new RadarMissionInput("2", "SBJD", -20.00, -40.00, null, "VFR")
        };

        var result = MissionRadarLayout.Airports(inputs, "SBSJ");

        var ap = Assert.Single(result);
        Assert.Equal(-23.18, ap.Lat, 5);
        Assert.Equal(-46.94, ap.Lon, 5);
    }

    [Fact]
    public void Airports_OrdemPorIcao()
    {
        var inputs = new[]
        {
            new RadarMissionInput("1", "SBSP", -23.62, -46.65, null, "VFR"),
            new RadarMissionInput("2", "SBGR", -23.43, -46.47, null, "VFR"),
            new RadarMissionInput("3", "SBJD", -23.18, -46.94, null, "VFR")
        };

        var result = MissionRadarLayout.Airports(inputs, "SBSJ");

        Assert.Collection(
            result,
            ap => Assert.Equal("SBGR", ap.Icao),
            ap => Assert.Equal("SBJD", ap.Icao),
            ap => Assert.Equal("SBSP", ap.Icao));
    }

    [Fact]
    public void Airports_CategoriaPiorDoDestino()
    {
        var inputs = new[]
        {
            new RadarMissionInput("1", "SBJD", -23.18, -46.94, null, "VFR"),
            new RadarMissionInput("2", "SBJD", -23.18, -46.94, null, "ifr"),
            new RadarMissionInput("3", "SBSJ", -23.22, -45.86,
                new[] { new RadarStop("SBMT", -23.51, -46.63) },
                "LIFR")
        };

        var result = MissionRadarLayout.Airports(inputs, "SBSJ");

        Assert.Equal(3, result.Count);
        Assert.Equal("IFR", result[0].FlightCategory);  // SBJD
        Assert.Equal(string.Empty, result[1].FlightCategory); // SBMT (apenas escala, sem METAR próprio)
        Assert.Equal("LIFR", result[2].FlightCategory); // SBSJ
    }

    [Fact]
    public void WorstCategory_Ordem()
    {
        Assert.Equal("MVFR", MissionRadarLayout.WorstCategory("VFR", "MVFR"));
        Assert.Equal("LIFR", MissionRadarLayout.WorstCategory("IFR", "LIFR"));
        Assert.Equal(string.Empty, MissionRadarLayout.WorstCategory(string.Empty, null));
        Assert.Equal("VFR", MissionRadarLayout.WorstCategory("xyz", "VFR"));
    }

    [Fact]
    public void LabelPriority_OrigemSelecionadoFiltradoContagem()
    {
        long origin = MissionRadarLayout.LabelPriority(isOrigin: true, isSelectedDestination: false, isFiltered: false, missionCount: 1);
        long selected = MissionRadarLayout.LabelPriority(isOrigin: false, isSelectedDestination: true, isFiltered: false, missionCount: 50);
        long filtered = MissionRadarLayout.LabelPriority(isOrigin: false, isSelectedDestination: false, isFiltered: true, missionCount: 50);
        long plainHigh = MissionRadarLayout.LabelPriority(isOrigin: false, isSelectedDestination: false, isFiltered: false, missionCount: 50);
        long plainLow = MissionRadarLayout.LabelPriority(isOrigin: false, isSelectedDestination: false, isFiltered: false, missionCount: 3);

        Assert.True(origin > selected);
        Assert.True(selected > filtered);
        Assert.True(filtered > plainHigh);
        Assert.True(plainHigh > plainLow);
    }

    [Fact]
    public void VisibleLabels_SemColisao_TodosVisiveis()
    {
        var boxes = new[]
        {
            new LabelBox(0, 0, 0, 20, 16, 1),
            new LabelBox(1, 30, 0, 20, 16, 2),
            new LabelBox(2, 0, 25, 20, 16, 3)
        };

        var visible = MissionRadarLayout.VisibleLabels(boxes);

        Assert.Equal(3, visible.Count);
        Assert.Contains(0, visible);
        Assert.Contains(1, visible);
        Assert.Contains(2, visible);
    }

    [Fact]
    public void VisibleLabels_Colisao_FicaMaiorPrioridade()
    {
        var boxes = new[]
        {
            new LabelBox(0, 10, 10, 30, 16, 5),
            new LabelBox(1, 20, 15, 30, 16, 10)
        };

        var visible = MissionRadarLayout.VisibleLabels(boxes);

        var idx = Assert.Single(visible);
        Assert.Equal(1, idx);
    }

    [Fact]
    public void VisibleLabels_EmpatePrioridade_MenorIndice()
    {
        var boxes = new[]
        {
            new LabelBox(3, 10, 10, 30, 16, 100),
            new LabelBox(1, 15, 12, 30, 16, 100)
        };

        var visible = MissionRadarLayout.VisibleLabels(boxes);

        var idx = Assert.Single(visible);
        Assert.Equal(1, idx);
    }

    [Fact]
    public void VisibleLabels_EncostarNaBorda_NaoColide()
    {
        var boxes = new[]
        {
            new LabelBox(0, 0, 0, 10, 10, 10),
            new LabelBox(1, 10, 0, 10, 10, 5)
        };

        var visible = MissionRadarLayout.VisibleLabels(boxes);

        Assert.Equal(2, visible.Count);
        Assert.Contains(0, visible);
        Assert.Contains(1, visible);
    }

    [Fact]
    public void VisibleLabels_Nulo_Vazio()
    {
        Assert.Empty(MissionRadarLayout.VisibleLabels(null));
        Assert.Empty(MissionRadarLayout.VisibleLabels(Array.Empty<LabelBox>()));
    }

    [Fact]
    public void FrameAroundOrigin_CentradoNaOrigem()
    {
        var airports = new[]
        {
            new RadarAirport("DEST1", -22.0, -44.0, 1, IsOrigin: false, "VFR"),
            new RadarAirport("DEST2", -24.5, -46.0, 1, IsOrigin: false, "VFR")
        };

        var frame = MissionRadarLayout.FrameAroundOrigin(-23.0, -45.0, airports);

        Assert.Equal(-21.275, frame.North, 6);
        Assert.Equal(-24.725, frame.South, 6);
        Assert.Equal(-46.15, frame.West, 6);
        Assert.Equal(-43.85, frame.East, 6);
    }

    [Fact]
    public void FrameAroundOrigin_SoOrigem_UsaMinimo()
    {
        var onlyOrigin = new[]
        {
            new RadarAirport("SBSJ", -23.22, -45.86, 1, IsOrigin: true, "VFR")
        };

        var frameOrigin = MissionRadarLayout.FrameAroundOrigin(-23.22, -45.86, onlyOrigin);
        Assert.Equal(-22.97, frameOrigin.North, 6);
        Assert.Equal(-23.47, frameOrigin.South, 6);
        Assert.Equal(-46.11, frameOrigin.West, 6);
        Assert.Equal(-45.61, frameOrigin.East, 6);

        var frameNull = MissionRadarLayout.FrameAroundOrigin(-23.22, -45.86, null);
        Assert.Equal(-22.97, frameNull.North, 6);
        Assert.Equal(-23.47, frameNull.South, 6);
        Assert.Equal(-46.11, frameNull.West, 6);
        Assert.Equal(-45.61, frameNull.East, 6);
    }

    [Fact]
    public void FrameAroundOrigin_IgnoraOrigemNaLista()
    {
        var airports = new[]
        {
            new RadarAirport("ORIG", -10.0, -30.0, 1, IsOrigin: true, "VFR"),
            new RadarAirport("DEST", -23.1, -45.1, 1, IsOrigin: false, "VFR")
        };

        var frame = MissionRadarLayout.FrameAroundOrigin(-23.0, -45.0, airports);

        Assert.Equal(-22.75, frame.North, 6);
        Assert.Equal(-23.25, frame.South, 6);
        Assert.Equal(-45.25, frame.West, 6);
        Assert.Equal(-44.75, frame.East, 6);
    }

    [Fact]
    public void FrameAroundOrigin_LimitaLatitude()
    {
        var airports = new[]
        {
            new RadarAirport("POLAR", 89.0, 0.0, 1, IsOrigin: false, "VFR")
        };

        var frame = MissionRadarLayout.FrameAroundOrigin(84.0, 0.0, airports);

        Assert.Equal(85.0, frame.North, 6);
        Assert.Equal(78.25, frame.South, 6);
        Assert.Equal(-0.25, frame.West, 6);
        Assert.Equal(0.25, frame.East, 6);
    }

    [Fact]
    public void FrameAroundOrigin_AtravessaAntimeridiano()
    {
        var airports = new[]
        {
            new RadarAirport("ANTIM", 0.0, -179.0, 1, IsOrigin: false, "VFR")
        };

        var frame = MissionRadarLayout.FrameAroundOrigin(0.0, 179.0, airports);

        Assert.Equal(0.25, frame.North, 6);
        Assert.Equal(-0.25, frame.South, 6);
        Assert.Equal(176.7, frame.West, 6);
        Assert.Equal(181.3, frame.East, 6);
    }
}
