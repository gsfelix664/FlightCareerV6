using System;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using Xunit;

namespace FlightCareer.Tests.Missions;

public class ManifestFitTests
{
    private static Mission MakeMission(
        Guid? id = null,
        string? subId = "transporte_passageiros",
        string title = "Contrato",
        int pax = 0,
        double payloadLbs = 0,
        double cargoWeightLbs = 0,
        string origin = "SBMT",
        string dest = "SBSJ",
        string? cargoKind = null) => new()
    {
        Id = id ?? Guid.NewGuid(),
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
    public void Remaining_SemContratos_LimitesCheios()
    {
        var limits = AircraftLoadLimits.From(maxPax: 4, maxPayloadLbs: 950, configuration: null, hasConvertibleCabin: false);

        var remaining = ManifestFit.Remaining(Array.Empty<Mission>(), "SBMT", limits);

        Assert.Equal(4, remaining.FreeSeats);
        Assert.Equal(950, remaining.FreePayloadLbs);
        Assert.False(remaining.CabinLocked);
    }

    [Fact]
    public void Remaining_DoisPaxACaminho_DescontaAssentosEPeso()
    {
        var limits = AircraftLoadLimits.From(maxPax: 4, maxPayloadLbs: 950, configuration: null, hasConvertibleCabin: false);
        var onboard = new[]
        {
            MakeMission(pax: 2, payloadLbs: 340, origin: "SBMT", dest: "SBSJ")
        };

        var remaining = ManifestFit.Remaining(onboard, "SBMT", limits);

        Assert.Equal(2, remaining.FreeSeats);
        Assert.Equal(610, remaining.FreePayloadLbs);
        Assert.False(remaining.CabinLocked);
    }

    [Fact]
    public void Remaining_CabineExclusivaABordo_CabinLocked()
    {
        var limits = AircraftLoadLimits.From(maxPax: 4, maxPayloadLbs: 950, configuration: null, hasConvertibleCabin: false);
        var vip = MakeMission(subId: "vip_internacional", title: "VIP Executivo", pax: 2, payloadLbs: 380);

        var remaining = ManifestFit.Remaining(new[] { vip }, "SBMT", limits);

        Assert.True(remaining.CabinLocked);
        Assert.Equal("Cabine exclusiva a bordo", ManifestFit.FormatRemaining(new[] { vip }, "SBMT", limits));
    }

    [Fact]
    public void Remaining_AcimaDoLimite_NaoFicaNegativo()
    {
        var limits = AircraftLoadLimits.From(maxPax: 2, maxPayloadLbs: 500, configuration: null, hasConvertibleCabin: false);
        var heavy = MakeMission(pax: 4, payloadLbs: 800);

        var remaining = ManifestFit.Remaining(new[] { heavy }, "SBMT", limits);

        Assert.Equal(0, remaining.FreeSeats);
        Assert.Equal(0, remaining.FreePayloadLbs);
    }

    [Fact]
    public void Fits_CandidatoCabe_True()
    {
        var limits = AircraftLoadLimits.From(maxPax: 4, maxPayloadLbs: 950, configuration: null, hasConvertibleCabin: false);
        var onboard = new[] { MakeMission(pax: 2, payloadLbs: 340, origin: "SBMT", dest: "SBSJ") };
        var candidate = MakeMission(pax: 2, payloadLbs: 340, origin: "SBMT", dest: "SBSJ");

        Assert.True(ManifestFit.Fits(onboard, candidate, "SBMT", limits));
    }

    [Fact]
    public void Fits_ExcedeAssentosNaPrimeiraPerna_False()
    {
        var limits = AircraftLoadLimits.From(maxPax: 4, maxPayloadLbs: 2000, configuration: null, hasConvertibleCabin: false);
        var onboard = new[] { MakeMission(pax: 2, payloadLbs: 340, origin: "SBMT", dest: "SBSJ") };
        var candidate = MakeMission(pax: 3, payloadLbs: 510, origin: "SBMT", dest: "SBTA");

        Assert.False(ManifestFit.Fits(onboard, candidate, "SBMT", limits));
    }

    [Fact]
    public void Fits_VipComCargaABordo_False()
    {
        var limits = AircraftLoadLimits.From(maxPax: 6, maxPayloadLbs: 2000, configuration: null, hasConvertibleCabin: false);
        var cargo = MakeMission(subId: "carga_paletizada", title: "Carga", pax: 0, payloadLbs: 200, cargoWeightLbs: 200);
        var vip = MakeMission(subId: "vip_internacional", title: "VIP Executivo", pax: 2, payloadLbs: 340);

        Assert.False(ManifestFit.Fits(new[] { cargo }, vip, "SBMT", limits));
    }

    [Fact]
    public void Fits_JaABordo_True()
    {
        var limits = AircraftLoadLimits.From(maxPax: 2, maxPayloadLbs: 400, configuration: null, hasConvertibleCabin: false);
        var sharedId = Guid.NewGuid();
        var onboardMission = MakeMission(id: sharedId, pax: 2, payloadLbs: 340);
        var sameIdCopy = MakeMission(id: sharedId, pax: 2, payloadLbs: 340);

        Assert.True(ManifestFit.Fits(new[] { onboardMission }, onboardMission, "SBMT", limits));
        Assert.True(ManifestFit.Fits(new[] { onboardMission }, sameIdCopy, "SBMT", limits));
    }

    [Fact]
    public void Fits_DuasLevasAcimaDaCapacidade_SegundaNaoCabe()
    {
        var limits = AircraftLoadLimits.From(maxPax: 4, maxPayloadLbs: 950, configuration: null, hasConvertibleCabin: false);
        var firstBatch = MakeMission(pax: 3, payloadLbs: 510, origin: "SBMT", dest: "SBSJ");
        var secondBatch = MakeMission(pax: 2, payloadLbs: 340, origin: "SBMT", dest: "SBSJ");

        // Isoladamente a segunda leva cabe, mas com a primeira a bordo estoura assentos (5 > 4).
        Assert.True(ManifestFit.Fits(Array.Empty<Mission>(), firstBatch, "SBMT", limits));
        Assert.True(ManifestFit.Fits(Array.Empty<Mission>(), secondBatch, "SBMT", limits));
        Assert.False(ManifestFit.Fits(new[] { firstBatch }, secondBatch, "SBMT", limits));
    }

    [Fact]
    public void FormatRemaining_ComContratos_ExibeABordoELivre()
    {
        var limits = AircraftLoadLimits.From(maxPax: 4, maxPayloadLbs: 950, configuration: null, hasConvertibleCabin: false);
        var onboard = new[] { MakeMission(pax: 2, payloadLbs: 340, origin: "SBMT", dest: "SBSJ") };

        string text = ManifestFit.FormatRemaining(onboard, "SBMT", limits);

        Assert.Equal("A bordo: 2 pax · 340 lb — livre: 2 assentos · 610 lb", text);
    }
}
