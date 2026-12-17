using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions;

public class ManifestRulesTests
{
    private static Mission MakeMission(
        string? subId = "transporte_passageiros",
        string title = "Contrato",
        int pax = 0,
        double payloadLbs = 0,
        double cargoWeightLbs = 0,
        string origin = "SBMT",
        string dest = "SBSJ",
        string? cargoKind = null) => new()
    {
        Id = Guid.NewGuid(),
        SubId = subId,
        Title = title,
        PassengerCount = pax,
        PayloadLbs = payloadLbs,
        CargoWeightLbs = cargoWeightLbs,
        OriginICAO = origin,
        DestinationICAO = dest,
        CargoKind = cargoKind,
        IsAccepted = true
    };

    [Fact]
    public void CheckLoad_DentroDosLimites_SemAvisos()
    {
        var limits = AircraftLoadLimits.From(maxPax: 3, maxPayloadLbs: 800, configuration: null, hasConvertibleCabin: false);
        var onboard = new[] { MakeMission(pax: 2, payloadLbs: 400) };

        var issues = ManifestRules.CheckLoad(onboard, limits);

        Assert.Empty(issues);
    }

    [Fact]
    public void CheckLoad_PaxAcimaDosAssentos_AvisaSeats()
    {
        var limits = AircraftLoadLimits.From(maxPax: 3, maxPayloadLbs: 1500, configuration: null, hasConvertibleCabin: false);
        var onboard = new[] { MakeMission(pax: 4, payloadLbs: 680) };

        var issues = ManifestRules.CheckLoad(onboard, limits);

        var issue = Assert.Single(issues);
        Assert.Equal(ManifestIssueKind.Seats, issue.Kind);
        Assert.Contains("4 PAX para 3 assentos", issue.Message);
    }

    [Fact]
    public void CheckLoad_CabineCarga_ComPax_AvisaPaxInCargoCabin()
    {
        var limits = AircraftLoadLimits.From(maxPax: 4, maxPayloadLbs: 1200, configuration: CabinConversion.ConfigCargo, hasConvertibleCabin: true);
        var onboard = new[] { MakeMission(pax: 2, payloadLbs: 340) };

        var issues = ManifestRules.CheckLoad(onboard, limits);

        var issue = Assert.Single(issues);
        Assert.Equal(ManifestIssueKind.PaxInCargoCabin, issue.Kind);
        Assert.DoesNotContain(issues, i => i.Kind == ManifestIssueKind.Seats);
    }

    [Fact]
    public void CheckLoad_PayloadAcima_AvisaPayload()
    {
        var limits = AircraftLoadLimits.From(maxPax: 6, maxPayloadLbs: 800, configuration: null, hasConvertibleCabin: false);
        var onboard = new[] { MakeMission(pax: 2, payloadLbs: 950, cargoWeightLbs: 610) };

        var issues = ManifestRules.CheckLoad(onboard, limits);

        var issue = Assert.Single(issues);
        Assert.Equal(ManifestIssueKind.Payload, issue.Kind);
        Assert.Contains("950 lbs para 800 lbs de payload", issue.Message);
    }

    [Fact]
    public void CheckLoad_CabinePassageiro_CargaPuraAcimaDoBagageiro_AvisaCargoOverHold()
    {
        // MaxPayload 1000, cabine passageiro conversível => bagageiro = 250 lbs.
        // Dois contratos de 180 lbs cada (cabem isolados, mas juntos somam 360 lbs > 250 lbs).
        var limits = AircraftLoadLimits.From(maxPax: 4, maxPayloadLbs: 1000, configuration: CabinConversion.ConfigPassenger, hasConvertibleCabin: true);
        var c1 = MakeMission(subId: "carga_paletizada", title: "Carga 1", pax: 0, payloadLbs: 180, cargoWeightLbs: 180);
        var c2 = MakeMission(subId: "carga_paletizada", title: "Carga 2", pax: 0, payloadLbs: 180, cargoWeightLbs: 180);

        var issues = ManifestRules.CheckLoad(new[] { c1, c2 }, limits);

        var issue = Assert.Single(issues);
        Assert.Equal(ManifestIssueKind.CargoOverHold, issue.Kind);
        Assert.Contains("360 lbs de carga para 250 lbs do bagageiro", issue.Message);
    }

    [Fact]
    public void CheckLoad_CargaPerigosaComPax_AvisaDangerousGoods()
    {
        var limits = AircraftLoadLimits.From(maxPax: 6, maxPayloadLbs: 2000, configuration: null, hasConvertibleCabin: false);
        var dg = MakeMission(subId: "carga_dgr", title: "Explosivos", pax: 0, payloadLbs: 200, cargoWeightLbs: 200, cargoKind: "explosivos_mineracao");
        var pax = MakeMission(subId: "transporte_passageiros", title: "Pax", pax: 2, payloadLbs: 340);

        var issues = ManifestRules.CheckLoad(new[] { dg, pax }, limits);

        var issue = Assert.Single(issues);
        Assert.Equal(ManifestIssueKind.DangerousGoods, issue.Kind);
        Assert.Contains("Explosivos", issue.Message);
    }

    [Fact]
    public void CheckLoad_ExclusivaSozinha_SemAviso()
    {
        var limits = AircraftLoadLimits.From(maxPax: 6, maxPayloadLbs: 2000, configuration: null, hasConvertibleCabin: false);
        var vip = MakeMission(subId: "vip_internacional", title: "VIP Executivo", pax: 2, payloadLbs: 400);

        var issues = ManifestRules.CheckLoad(new[] { vip }, limits);

        Assert.Empty(issues);
    }

    [Fact]
    public void CheckLoad_ExclusivaComOutro_AvisaExclusiveCabin()
    {
        var limits = AircraftLoadLimits.From(maxPax: 6, maxPayloadLbs: 2000, configuration: null, hasConvertibleCabin: false);
        var vip = MakeMission(subId: "vip_internacional", title: "VIP Executivo", pax: 2, payloadLbs: 400);
        var cargo = MakeMission(subId: "carga_paletizada", title: "Carga Extra", pax: 0, payloadLbs: 100, cargoWeightLbs: 100);

        var issues = ManifestRules.CheckLoad(new[] { vip, cargo }, limits);

        var issue = Assert.Single(issues);
        Assert.Equal(ManifestIssueKind.ExclusiveCabin, issue.Kind);
        Assert.Contains("'VIP Executivo' exige cabine exclusiva", issue.Message);
    }

    [Fact]
    public void CheckLoad_LimitesZerados_DesligaRegra()
    {
        var limits = AircraftLoadLimits.From(maxPax: 0, maxPayloadLbs: 0, configuration: null, hasConvertibleCabin: false);
        var m = MakeMission(pax: 12, payloadLbs: 3000, cargoWeightLbs: 500);

        var issues = ManifestRules.CheckLoad(new[] { m }, limits);

        Assert.Empty(issues);
    }

    [Fact]
    public void IsExclusiveCabin_CatalogoReal()
    {
        Assert.True(ManifestRules.IsExclusiveCabin(MakeMission(subId: "instrucao_local")));
        Assert.True(ManifestRules.IsExclusiveCabin(MakeMission(subId: "paraquedismo")));
        Assert.True(ManifestRules.IsExclusiveCabin(MakeMission(subId: "orgaos")));
        Assert.True(ManifestRules.IsExclusiveCabin(MakeMission(subId: "check_flight")));

        Assert.False(ManifestRules.IsExclusiveCabin(MakeMission(subId: "carga_paletizada")));
        Assert.False(ManifestRules.IsExclusiveCabin(MakeMission(subId: "ponte_aerea")));
        Assert.False(ManifestRules.IsExclusiveCabin(MakeMission(subId: null)));
    }

    [Fact]
    public void Catalogo_ExclusiveCabin_Exatamente24Ids()
    {
        var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "instrucao_local",
            "circuito_tgl",
            "navegacao_vfr",
            "navegacao_vfr_ida",
            "instrucao_ifr",
            "adaptacao_noturna",
            "cheque",
            "instrucao_stol",
            "check_flight",
            "executivo_corporativo",
            "executivo_intercontinental",
            "vip_internacional",
            "agro_executivo",
            "familia_alto_padrao",
            "transfer_metropolitano",
            "autoridades",
            "diplomatico",
            "orgaos",
            "uti_inter_hospitalar",
            "medevac_remoto",
            "uti_longa_distancia",
            "paraquedismo",
            "translado_manutencao",
            "ferry_permit"
        };

        var actual = MissionCatalog.Shared.Missions.Values
            .Where(m => m.ExclusiveCabin)
            .Select(m => m.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Equal(24, actual.Count);
        Assert.True(expected.SetEquals(actual));
    }

    [Theory]
    [InlineData("translado_manutencao", "ferry_posicionamento", true)] // caso real: SDLU → SBGP + SDLU → SDAM
    [InlineData("ferry_posicionamento", "ferry_posicionamento", true)]
    [InlineData("translado_manutencao", "carga_paletizada", true)]
    [InlineData("ferry_permit", "carga_paletizada", true)]
    [InlineData("ferry_posicionamento", "carga_paletizada", false)]
    public void CheckLegs_Translados_BloqueiaCombinacaoIncompativel(string subA, string subB, bool blocked)
    {
        var a = MakeMission(subId: subA, title: "A", pax: 0, payloadLbs: 15, origin: "SDLU", dest: "SBGP");
        var b = MakeMission(subId: subB, title: "B", pax: 0, payloadLbs: 13, origin: "SDLU", dest: "SDAM");
        var limits = AircraftLoadLimits.From(maxPax: 1, maxPayloadLbs: 530, configuration: null, hasConvertibleCabin: false);

        var issues = ManifestRules.CheckLegs(BriefingLegPlanner.Plan(new[] { a, b }, "SDLU"), limits);

        Assert.Equal(blocked, ManifestRules.Blocking(issues).Count > 0);
        Assert.DoesNotContain(issues, i => i.Message.Contains("instrução"));
    }

    [Theory]
    [InlineData("translado_manutencao")]
    [InlineData("ferry_permit")]
    [InlineData("ferry_posicionamento")]
    public void CheckLoad_TransladoSozinho_SemAviso(string subId)
    {
        var limits = AircraftLoadLimits.From(maxPax: 1, maxPayloadLbs: 530, configuration: null, hasConvertibleCabin: false);

        Assert.Empty(ManifestRules.CheckLoad(new[] { MakeMission(subId: subId, pax: 0, payloadLbs: 15) }, limits));
    }

    [Fact]
    public void CheckLegs_DuasLevasAcimaDaCapacidade_AvisaNaPernaCerta()
    {
        var a = MakeMission(title: "Leva A", pax: 2, payloadLbs: 340, origin: "SBMT", dest: "SBSJ");
        var b = MakeMission(title: "Leva B", pax: 2, payloadLbs: 340, origin: "SBMT", dest: "SBSJ");

        var legs = BriefingLegPlanner.Plan(new[] { a, b }, "SBMT");
        var limits = AircraftLoadLimits.From(maxPax: 3, maxPayloadLbs: 1200, configuration: null, hasConvertibleCabin: false);

        var issues = ManifestRules.CheckLegs(legs, limits);

        var issue = Assert.Single(issues);
        Assert.Equal(ManifestIssueKind.Seats, issue.Kind);
        Assert.Equal(1, issue.LegNumber);
        Assert.Equal("SBMT", issue.From);
        Assert.Equal("SBSJ", issue.To);
        Assert.StartsWith("Perna 1 (SBMT ➔ SBSJ): ", issue.Message);
    }

    [Fact]
    public void CheckLegs_ExclusivaLocalMaisCargaEmRota_SemAviso()
    {
        var instrucao = MakeMission(subId: "instrucao_local", title: "Instrução", pax: 1, payloadLbs: 170, origin: "SBMT", dest: "SBMT");
        var carga = MakeMission(subId: "carga_paletizada", title: "Carga", pax: 0, payloadLbs: 200, cargoWeightLbs: 200, origin: "SBMT", dest: "SBSJ");

        var legs = BriefingLegPlanner.Plan(new[] { instrucao, carga }, "SBMT");
        var limits = AircraftLoadLimits.From(maxPax: 2, maxPayloadLbs: 800, configuration: null, hasConvertibleCabin: false);

        var issues = ManifestRules.CheckLegs(legs, limits);

        Assert.DoesNotContain(issues, i => i.Kind == ManifestIssueKind.ExclusiveCabin);
        Assert.Empty(issues);
    }

    [Fact]
    public void CheckLegs_ExemploABC()
    {
        // A e B (SBMT -> SBSJ, 2 pax cada = 4 pax na perna 1) + C (SBMT -> SBTA, 1 pax = 1 pax na perna 2)
        // Com MaxPax = 4 e MaxPayload = 900: perna 1 tem A+B+C = 5 pax e 900+ lbs; perna 2 (SBSJ -> SBTA) tem só C = 1 pax e 200 lbs.
        var a = MakeMission(title: "A", pax: 2, payloadLbs: 380, origin: "SBMT", dest: "SBSJ");
        var b = MakeMission(title: "B", pax: 2, payloadLbs: 380, origin: "SBMT", dest: "SBSJ");
        var c = MakeMission(title: "C", pax: 1, payloadLbs: 200, origin: "SBMT", dest: "SBTA");

        var legs = BriefingLegPlanner.Plan(new[] { a, b, c }, "SBMT");
        var limits = AircraftLoadLimits.From(maxPax: 4, maxPayloadLbs: 1500, configuration: null, hasConvertibleCabin: false);

        var issues = ManifestRules.CheckLegs(legs, limits);

        var issue = Assert.Single(issues);
        Assert.Equal(ManifestIssueKind.Seats, issue.Kind);
        Assert.Equal(1, issue.LegNumber);
        Assert.Equal("SBMT", issue.From);
        Assert.Equal("SBSJ", issue.To);
        Assert.DoesNotContain(issues, i => i.LegNumber == 2);
    }

    [Fact]
    public void FormatWarning_Vazio_StringVazia()
    {
        Assert.Equal(string.Empty, ManifestRules.FormatWarning(Array.Empty<ManifestIssue>()));
    }

    [Fact]
    public void FormatWarning_AcimaDoMaximo_MostraEMais()
    {
        var issues = new[]
        {
            new ManifestIssue(ManifestIssueKind.Seats, 1, "SBMT", "SBSJ", "A1"),
            new ManifestIssue(ManifestIssueKind.Payload, 1, "SBMT", "SBSJ", "A2"),
            new ManifestIssue(ManifestIssueKind.CargoOverHold, 1, "SBMT", "SBSJ", "A3"),
            new ManifestIssue(ManifestIssueKind.DangerousGoods, 1, "SBMT", "SBSJ", "A4"),
            new ManifestIssue(ManifestIssueKind.ExclusiveCabin, 2, "SBSJ", "SBTA", "A5"),
            new ManifestIssue(ManifestIssueKind.Mtow, 2, "SBSJ", "SBTA", "A6")
        };

        string text = ManifestRules.FormatWarning(issues, maxListed: 4);

        Assert.Equal("• A1\n• A2\n• A3\n• A4\n• e mais 2 aviso(s).", text);
    }

    [Fact]
    public void MtowIssue_FormataPernaEMtowPtBr()
    {
        var issue = ManifestRules.MtowIssue(2, "SBSJ", "SBTA", 2650, 2500);

        Assert.Equal(ManifestIssueKind.Mtow, issue.Kind);
        Assert.Equal(2, issue.LegNumber);
        Assert.Equal("SBSJ", issue.From);
        Assert.Equal("SBTA", issue.To);
        Assert.Equal("Perna 2 (SBSJ ➔ SBTA): decolagem com 2.650 lbs para MTOW de 2.500 lbs.", issue.Message);
    }

    [Fact]
    public void AircraftLoadLimits_CabineCarga_PayloadUsaCapacidadeExpandida()
    {
        // 4 assentos × 170 = 680 a mais, limitado a 1.200 × 1,3 = 1.560.
        var limits = AircraftLoadLimits.From(maxPax: 4, maxPayloadLbs: 1200, configuration: CabinConversion.ConfigCargo, hasConvertibleCabin: true);
        Assert.Equal(1560, limits.MaxPayloadLbs, 3);

        var carga = new FlightCareer.Domain.Entities.Mission { Title = "Carga", OriginICAO = "SBMT", DestinationICAO = "SBSJ", PayloadLbs = 1500, CargoWeightLbs = 1500, IsAccepted = true };
        Assert.DoesNotContain(ManifestRules.CheckLoad(new[] { carga }, limits), i => i.Kind == ManifestIssueKind.Payload);
    }

    [Fact]
    public void CheckLoad_InstrucaoComCarga_Bloqueia()
    {
        var limits = AircraftLoadLimits.From(maxPax: 4, maxPayloadLbs: 1500, configuration: null, hasConvertibleCabin: false);
        var vip = MakeMission(subId: "vip_internacional", title: "VIP", pax: 1, payloadLbs: 200);
        var tgl = MakeMission(subId: "circuito_tgl", title: "Circuito TGL", pax: 0, payloadLbs: 0);
        var carga = MakeMission(subId: "carga_paletizada", title: "Carga", pax: 0, payloadLbs: 150, cargoWeightLbs: 150);

        var issues = ManifestRules.CheckLoad(new[] { vip, tgl, carga }, limits);

        var issue = Assert.Single(issues);
        Assert.Equal(ManifestIssueKind.ExclusiveCabin, issue.Kind);
        Assert.True(issue.IsBlocking);
        Assert.Contains("voo de instrução/cheque", issue.Message);
        Assert.Contains("Circuito TGL", issue.Message);
    }

    [Fact]
    public void CheckLoad_CheckFlightComPax_Bloqueia()
    {
        var limits = AircraftLoadLimits.From(maxPax: 4, maxPayloadLbs: 1500, configuration: null, hasConvertibleCabin: false);
        var checkFlight = MakeMission(subId: "check_flight", title: "Voo de Teste", pax: 0, payloadLbs: 0);
        var pax = MakeMission(subId: "transporte_passageiros", title: "Pax", pax: 1, payloadLbs: 170);

        var issues = ManifestRules.CheckLoad(new[] { checkFlight, pax }, limits);

        var issue = Assert.Single(issues);
        Assert.Equal(ManifestIssueKind.ExclusiveCabin, issue.Kind);
        Assert.True(issue.IsBlocking);
        Assert.Contains("voo de instrução/cheque", issue.Message);
    }

    [Fact]
    public void CheckLoad_VipComOutro_SoAvisa()
    {
        var limits = AircraftLoadLimits.From(maxPax: 4, maxPayloadLbs: 1500, configuration: null, hasConvertibleCabin: false);
        var vip = MakeMission(subId: "vip_internacional", title: "VIP Executivo", pax: 1, payloadLbs: 200);
        var carga = MakeMission(subId: "carga_paletizada", title: "Carga Extra", pax: 0, payloadLbs: 100, cargoWeightLbs: 100);

        var issues = ManifestRules.CheckLoad(new[] { vip, carga }, limits);

        var issue = Assert.Single(issues);
        Assert.Equal(ManifestIssueKind.ExclusiveCabin, issue.Kind);
        Assert.False(issue.IsBlocking);
        Assert.Contains("exige cabine exclusiva", issue.Message);
    }

    [Fact]
    public void CheckLegs_NavegacaoVfrComCargaParaEscala_Bloqueia()
    {
        var contractData = JsonSerializer.Serialize(new MultiStopContractData
        {
            Stops = new List<StopPoint>
            {
                new() { Icao = "SNZG", Lat = -21.5, Lon = -46.5, ElevationFt = 2600 }
            },
            StopMode = "full_stop"
        });

        var nav = MakeMission(subId: "navegacao_vfr", title: "Navegação VFR", pax: 0, payloadLbs: 0, origin: "SDCO", dest: "SDCO");
        nav.ContractData = contractData;
        var carga = MakeMission(subId: "carga_paletizada", title: "Carga", pax: 0, payloadLbs: 150, cargoWeightLbs: 150, origin: "SDCO", dest: "SNZG");

        var legs = BriefingLegPlanner.Plan(new[] { nav, carga }, "SDCO");
        var limits = AircraftLoadLimits.From(maxPax: 4, maxPayloadLbs: 1500, configuration: null, hasConvertibleCabin: false);

        var issues = ManifestRules.CheckLegs(legs, limits);

        var blocking = ManifestRules.Blocking(issues);
        Assert.Contains(blocking, i =>
            i.Kind == ManifestIssueKind.ExclusiveCabin &&
            i.LegNumber == 1 &&
            i.From == "SDCO" &&
            i.To == "SNZG" &&
            i.IsBlocking);
        Assert.All(blocking, i => Assert.True(i.IsBlocking));
    }

    [Fact]
    public void CheckLegs_InstrucaoLocalECargaEmRota_NaoBloqueia()
    {
        var instrucao = MakeMission(subId: "instrucao_local", title: "Instrução Local", pax: 0, payloadLbs: 0, origin: "SBMT", dest: "SBMT");
        var carga = MakeMission(subId: "carga_paletizada", title: "Carga", pax: 0, payloadLbs: 200, cargoWeightLbs: 200, origin: "SBMT", dest: "SBSJ");

        var legs = BriefingLegPlanner.Plan(new[] { instrucao, carga }, "SBMT");
        var limits = AircraftLoadLimits.From(maxPax: 2, maxPayloadLbs: 800, configuration: null, hasConvertibleCabin: false);

        var issues = ManifestRules.CheckLegs(legs, limits);

        Assert.Empty(ManifestRules.Blocking(issues));
        Assert.Empty(issues);
    }

    [Fact]
    public void Blocking_FiltraSoBloqueantes()
    {
        Assert.Empty(ManifestRules.Blocking(null));

        var issues = new[]
        {
            new ManifestIssue(ManifestIssueKind.Seats, 1, "SBMT", "SBSJ", "A1", IsBlocking: false),
            new ManifestIssue(ManifestIssueKind.ExclusiveCabin, 1, "SBMT", "SBSJ", "B1", IsBlocking: true),
            new ManifestIssue(ManifestIssueKind.Payload, 1, "SBMT", "SBSJ", "A2", IsBlocking: false),
            new ManifestIssue(ManifestIssueKind.ExclusiveCabin, 2, "SBSJ", "SBMT", "B2", IsBlocking: true)
        };

        var blocking = ManifestRules.Blocking(issues);

        Assert.Equal(2, blocking.Count);
        Assert.Equal(new[] { "B1", "B2" }, blocking.Select(b => b.Message).ToArray());
    }

    [Fact]
    public void FormatWarning_BloqueantesPrimeiro()
    {
        var issues = new[]
        {
            new ManifestIssue(ManifestIssueKind.Seats, 1, "SBMT", "SBSJ", "A1", IsBlocking: false),
            new ManifestIssue(ManifestIssueKind.ExclusiveCabin, 1, "SBMT", "SBSJ", "B1", IsBlocking: true),
            new ManifestIssue(ManifestIssueKind.Payload, 1, "SBMT", "SBSJ", "A2", IsBlocking: false),
            new ManifestIssue(ManifestIssueKind.ExclusiveCabin, 2, "SBSJ", "SBMT", "B2", IsBlocking: true)
        };

        Assert.Equal("• B1\n• B2\n• A1\n• A2", ManifestRules.FormatWarning(issues));
        Assert.Equal("• B1\n• B2\n• e mais 2 aviso(s).", ManifestRules.FormatWarning(issues, maxListed: 2));
    }

    [Fact]
    public void Catalogo_ExclusiveBlocking_Exatamente11Ids()
    {
        var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "instrucao_local",
            "circuito_tgl",
            "navegacao_vfr",
            "navegacao_vfr_ida",
            "instrucao_ifr",
            "adaptacao_noturna",
            "cheque",
            "instrucao_stol",
            "check_flight",
            "translado_manutencao",
            "ferry_permit"
        };

        var blockingDefs = MissionCatalog.Shared.Missions.Values
            .Where(m => m.ExclusiveBlocking)
            .ToList();

        var actual = blockingDefs.Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Equal(11, actual.Count);
        Assert.True(expected.SetEquals(actual));
        Assert.All(blockingDefs, m => Assert.True(m.ExclusiveCabin, $"{m.Id} deveria também ter ExclusiveCabin=true"));
    }
}
