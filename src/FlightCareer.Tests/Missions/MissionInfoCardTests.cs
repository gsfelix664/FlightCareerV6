using System;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions;

public class MissionInfoCardTests
{
    [Fact]
    public void PassengersWithPilot_Zero()
    {
        Assert.Equal("Somente o piloto", MissionInfoCardBuilder.PassengersWithPilot(0));
    }

    [Fact]
    public void PassengersWithPilot_Um()
    {
        Assert.Equal("1 passageiro + piloto", MissionInfoCardBuilder.PassengersWithPilot(1));
    }

    [Fact]
    public void PassengersWithPilot_Tres()
    {
        Assert.Equal("3 passageiros + piloto", MissionInfoCardBuilder.PassengersWithPilot(3));
    }

    [Fact]
    public void PassengersWithPilot_Negativo()
    {
        Assert.Equal("Somente o piloto", MissionInfoCardBuilder.PassengersWithPilot(-2));
    }

    [Fact]
    public void Load_Vazio()
    {
        Assert.Equal("Sem carga nem bagagem", MissionInfoCardBuilder.Load(0, 0, null));
    }

    [Fact]
    public void Load_SoCargaComNome()
    {
        Assert.Equal("Carga: 300 lb (Malotes)", MissionInfoCardBuilder.Load(300, 0, "Malotes"));
    }

    [Fact]
    public void Load_SoBagagem()
    {
        Assert.Equal("Bagagem: 40 lb", MissionInfoCardBuilder.Load(0, 40, null));
    }

    [Fact]
    public void Load_Ambos_Milhar()
    {
        Assert.Equal("Carga: 1.500 lb · Bagagem: 40 lb", MissionInfoCardBuilder.Load(1500, 40, ""));
    }

    [Fact]
    public void Duration_Minutos()
    {
        Assert.Equal("30 min", MissionInfoCardBuilder.Duration(55, 110));
    }

    [Fact]
    public void Duration_Horas()
    {
        Assert.Equal("2h 00m", MissionInfoCardBuilder.Duration(220, 110));
    }

    [Fact]
    public void Duration_CruzeiroZero()
    {
        Assert.Equal("1h 00m", MissionInfoCardBuilder.Duration(110, 0));
    }

    [Fact]
    public void Duration_DistanciaZero()
    {
        Assert.Equal("6 min", MissionInfoCardBuilder.Duration(0, 110));
    }

    [Fact]
    public void Build_SemAeronave()
    {
        var mission = CreateSampleMission();

        var cardTracos = MissionInfoCardBuilder.Build(mission, "---", "Cessna 152", 110, "Campo de Marte", "Jundiaí");
        var cardVazio = MissionInfoCardBuilder.Build(mission, "", "Cessna 152", 110, "Campo de Marte", "Jundiaí");

        Assert.Equal("Sem aeronave ativa", cardTracos.AircraftLine);
        Assert.Equal("Sem aeronave ativa", cardVazio.AircraftLine);
    }

    [Fact]
    public void Build_Local()
    {
        var mission = CreateSampleMission();
        mission.OriginICAO = "SBMT";
        mission.DestinationICAO = "SBMT";

        var card = MissionInfoCardBuilder.Build(mission, "PP-ABC", "Cessna 152", 110, "Campo de Marte", "Campo de Marte");

        Assert.Equal("SBMT · Campo de Marte (voo local, retorno à origem)", card.DestinationLine);
    }

    [Fact]
    public void Build_SemDescricao()
    {
        var mission = CreateSampleMission();
        mission.Description = "   ";

        var card = MissionInfoCardBuilder.Build(mission, "PP-ABC", "Cessna 152", 110, "Campo de Marte", "Jundiaí");

        Assert.Equal("Sem descrição do contrato.", card.StoryText);
    }

    [Fact]
    public void Build_TipoDoCatalogo()
    {
        var missionCatalogo = CreateSampleMission();
        missionCatalogo.SubId = "panoramico";

        var missionDesconhecida = CreateSampleMission();
        missionDesconhecida.SubId = "subtipo_inexistente_xyz";
        missionDesconhecida.MissionCategoryType = string.Empty;

        var cardCatalogo = MissionInfoCardBuilder.Build(missionCatalogo, "PP-ABC", "Cessna 152", 110, "Campo de Marte", "Jundiaí");
        var cardDesconhecida = MissionInfoCardBuilder.Build(missionDesconhecida, "PP-ABC", "Cessna 152", 110, "Campo de Marte", "Jundiaí");

        string? expectedCatalogName = MissionCatalog.Shared.Get("panoramico")?.Name;
        Assert.False(string.IsNullOrWhiteSpace(expectedCatalogName));
        Assert.Equal(expectedCatalogName, cardCatalogo.TypeDisplay);
        Assert.Equal("GERAL", cardDesconhecida.TypeDisplay);
    }

    [Fact]
    public void Build_Completo_FormataTodosOsCampos()
    {
        var mission = CreateSampleMission();
        mission.SubId = "panoramico";
        mission.Title = "Sobrevoo na Serra";
        mission.Description = "Levar passageiros para passeio panorâmico.";
        mission.OriginICAO = "SBMT";
        mission.DestinationICAO = "SBJD";
        mission.DistanceNM = 119;
        mission.PassengerCount = 2;
        mission.CargoWeightLbs = 300;
        mission.LuggageWeightLbs = 40;
        mission.CargoName = "Malotes";
        mission.ExpirationTime = new DateTime(2026, 11, 30, 14, 0, 0);

        var card = MissionInfoCardBuilder.Build(mission, "PP-ABC", "Cessna 152", 110, "Campo de Marte", null);

        Assert.Equal("Voo Panorâmico", card.TypeDisplay);
        Assert.Equal("Sobrevoo na Serra", card.Title);
        Assert.Equal("Levar passageiros para passeio panorâmico.", card.StoryText);
        Assert.Equal("PP-ABC · Cessna 152", card.AircraftLine);
        Assert.Equal("SBMT · Campo de Marte", card.OriginLine);
        Assert.Equal("SBJD", card.DestinationLine);
        Assert.Equal("1h 05m", card.DurationLine);
        Assert.Equal("2 passageiros + piloto", card.PeopleLine);
        Assert.Equal("Carga: 300 lb (Malotes) · Bagagem: 40 lb", card.LoadLine);
        Assert.Equal("Validade do contrato até 30/11/2026 14:00", card.DeadlineLine);
    }

    [Theory]
    [InlineData("caixas de transporte com cães", "Caixas de transporte com cães")]
    [InlineData("óleo lubrificante", "Óleo lubrificante")]
    [InlineData("Malotes", "Malotes")]
    [InlineData(" ", "")]
    public void CapitalizeFirst_SoAlteraAInicial(string texto, string esperado)
    {
        Assert.Equal(esperado, MissionInfoCardBuilder.CapitalizeFirst(texto));
    }

    [Fact]
    public void Build_NaoRepeteTipoNemPrefixo()
    {
        var mission = CreateSampleMission();
        mission.SubId = "translado_manutencao";
        mission.Description = "Translado para Manutenção / Revisão: voo de SDLU para SBGP.";

        var card = MissionInfoCardBuilder.Build(mission, "PR-NMS", "Cessna C152 (PR-NMS)", 110, null, null);

        Assert.Equal("Voo de SDLU para SBGP.", card.StoryText);
        Assert.Equal("PR-NMS · Cessna C152", card.AircraftLine);
    }

    [Theory]
    [InlineData("Translado", true)]
    [InlineData("Translado (SBGP)", true)]
    [InlineData("", true)]
    [InlineData("Translado urgente", false)]
    [InlineData("Translado (SBSP)", false)]
    public void TitleRepeatsType_SoQuandoNaoAcrescentaNada(string title, bool expected)
    {
        Assert.Equal(expected, MissionInfoCardBuilder.TitleRepeatsType(title, "Translado", "SBGP"));
    }

    private static Mission CreateSampleMission() => new()
    {
        Id = Guid.NewGuid(),
        Title = "Missão Teste",
        Description = "Descrição de teste",
        SubId = "panoramico",
        OriginICAO = "SBMT",
        DestinationICAO = "SBJD",
        DistanceNM = 55,
        PassengerCount = 1,
        CargoWeightLbs = 0,
        LuggageWeightLbs = 20,
        ExpirationTime = new DateTime(2026, 11, 30, 14, 0, 0),
        MissionCategoryType = "Instrucao"
    };
}
