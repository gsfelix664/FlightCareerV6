using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FlightCareer.Domain.Missions;

public enum GateStatus
{
    Ok,
    Warning,
    Fail,
    Pending
}

public sealed record GateItem(string Key, string Title, string Detail, GateStatus Status);

public sealed record GateResult(IReadOnlyList<GateItem> Items, int PassedCount, bool CanStart, string BlockReason);

public sealed record GateInput(
    bool Connected,
    bool AircraftOk,
    string HangarModel,
    string SimTitle,
    bool AirportOk,
    string ExpectedAirport,
    string SimAirportText,
    bool PayloadOk,
    bool FuelOk,
    double PlannedPayloadLbs,
    double SimPayloadLbs,
    double PlannedFuelGal,
    double SimFuelGal,
    int PlannedPax = 0,
    double PlannedPaxLbs = 0,
    double PilotLbs = 170,
    double PlannedCargoLbs = 0);

/// <summary>
/// Avaliação pura dos 4 itens do Telemetry Gatekeeper (pré-voo) do briefing EFB.
/// </summary>
public static class PreFlightGate
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static GateResult Evaluate(GateInput i)
    {
        ArgumentNullException.ThrowIfNull(i);

        var items = new List<GateItem>(4)
        {
            EvaluateAircraft(i),
            EvaluateAirport(i),
            EvaluatePayload(i),
            EvaluateFuel(i)
        };

        int passedCount = items.Count(x => x.Status == GateStatus.Ok);
        bool canStart = i.Connected && items.All(x => x.Status == GateStatus.Ok);
        string blockReason = BuildBlockReason(i);

        return new GateResult(items, passedCount, canStart, blockReason);
    }

    private static GateItem EvaluateAircraft(GateInput i)
    {
        const string key = "aircraft";
        const string title = "Aeronave carregada no simulador";

        if (!i.Connected)
            return new GateItem(key, title, "Aguardando simulador", GateStatus.Pending);

        if (i.AircraftOk)
        {
            string detail = string.IsNullOrWhiteSpace(i.SimTitle) ? i.HangarModel : i.SimTitle;
            return new GateItem(key, title, detail, GateStatus.Ok);
        }

        if (string.IsNullOrWhiteSpace(i.SimTitle))
            return new GateItem(key, title, "Aguardando dados", GateStatus.Pending);

        return new GateItem(key, title, i.SimTitle, GateStatus.Fail);
    }

    private static GateItem EvaluateAirport(GateInput i)
    {
        const string key = "airport";
        const string title = "Posição no pátio";

        if (!i.Connected)
            return new GateItem(key, title, "Aguardando simulador", GateStatus.Pending);

        string simIcao = string.IsNullOrWhiteSpace(i.SimAirportText)
            ? "Fora de aeródromo"
            : i.SimAirportText.Trim();

        return new GateItem(key, title, simIcao, i.AirportOk ? GateStatus.Ok : GateStatus.Fail);
    }

    /// <summary>
    /// Dica para o piloto distribuir o peso à mão no tablet do MSFS: total a alcançar, composição e quanto falta ou sobra.
    /// </summary>
    public static string BuildWeightHint(GateInput i, bool includeNoCargoTip = true)
    {
        ArgumentNullException.ThrowIfNull(i);

        string pax = i.PlannedPax == 1 ? "1 passageiro" : string.Create(PtBr, $"{i.PlannedPax} passageiros");
        string hint = string.Create(PtBr, $"Total a bordo: {i.PlannedPayloadLbs:N0} lb\nPiloto {i.PilotLbs:N0}");
        if (i.PlannedPax > 0) hint += string.Create(PtBr, $" + {pax} {i.PlannedPaxLbs:N0}");
        if (i.PlannedCargoLbs > 0) hint += string.Create(PtBr, $" + carga/bagagem {i.PlannedCargoLbs:N0}");

        if (i.Connected)
        {
            double diff = i.SimPayloadLbs - i.PlannedPayloadLbs;
            hint += i.PayloadOk
                ? "\nPeso certo. Pode redistribuir, mantendo o total e o CG no limite."
                : string.Create(PtBr, $"\n{(diff < 0 ? "Faltam" : "Sobram")} {Math.Abs(diff):N0} lb. Distribua como quiser, com o CG no limite, e aplique em \"Carregar a aeronave\".");
        }

        if (includeNoCargoTip && i.PlannedCargoLbs > 0)
            hint += "\nSem aba de carga no tablet? Some a carga ao peso do copiloto ou à média dos passageiros.";

        return hint;
    }

    private static GateItem EvaluatePayload(GateInput i)
    {
        const string key = "payload";
        const string title = "Payload e PAX";

        if (!i.Connected)
            return new GateItem(key, title, "Aguardando simulador", GateStatus.Pending);

        string baseDetail = string.Create(
            PtBr,
            $"PAX {i.PlannedPax} ({i.PlannedPaxLbs:N0}) · Piloto {i.PilotLbs:N0} · Carga/bag. {i.PlannedCargoLbs:N0} = {i.PlannedPayloadLbs:N0} lbs · sim {i.SimPayloadLbs:N0}");

        if (i.PayloadOk)
            return new GateItem(key, title, baseDetail, GateStatus.Ok);

        double diff = i.SimPayloadLbs - i.PlannedPayloadLbs;
        string diffStr = diff > 0
            ? string.Create(PtBr, $"+{diff:N0} lbs")
            : (diff < 0 ? string.Create(PtBr, $"−{Math.Abs(diff):N0} lbs") : "0 lbs");

        return new GateItem(key, title, $"{baseDetail} ({diffStr})", GateStatus.Warning);
    }

    private static GateItem EvaluateFuel(GateInput i)
    {
        const string key = "fuel";
        const string title = "Combustível";

        if (!i.Connected)
            return new GateItem(key, title, "Aguardando simulador", GateStatus.Pending);

        string baseDetail = string.Create(
            PtBr,
            $"Plano {i.PlannedFuelGal:0.#} gal · sim {i.SimFuelGal:0.#} gal");

        if (i.FuelOk)
            return new GateItem(key, title, baseDetail, GateStatus.Ok);

        double diff = i.SimFuelGal - i.PlannedFuelGal;
        string diffStr = diff > 0
            ? string.Create(PtBr, $"+{diff:F1} gal")
            : (diff < 0 ? string.Create(PtBr, $"−{Math.Abs(diff):F1} gal") : "0,0 gal");

        return new GateItem(key, title, $"{baseDetail} ({diffStr})", GateStatus.Warning);
    }

    private static string BuildBlockReason(GateInput i)
    {
        if (!i.Connected)
            return "Voo bloqueado: Simulador MSFS desconectado.";

        if (!i.AircraftOk)
        {
            string modelClean = (i.HangarModel ?? string.Empty).Split('(')[0].Trim();
            string simTitle = string.IsNullOrWhiteSpace(i.SimTitle) ? "Não identificada" : i.SimTitle;
            return $"Voo bloqueado: A aeronave carregada no MSFS ({simTitle}) não coincide com o modelo ativo ({modelClean}).";
        }

        if (!i.AirportOk)
        {
            return string.IsNullOrWhiteSpace(i.SimAirportText)
                ? $"Voo bloqueado: Sua aeronave está em {i.ExpectedAirport}, mas o simulador está fora de aeródromo."
                : $"Voo bloqueado: Sua aeronave está em {i.ExpectedAirport}, mas o simulador reportou estar em {i.SimAirportText.Trim()}.";
        }

        if (!i.FuelOk)
            return string.Create(PtBr, $"Voo bloqueado: Ajuste o combustível nos tanques do MSFS para {i.PlannedFuelGal:F1} galões.");

        if (!i.PayloadOk)
            return string.Create(PtBr, $"Voo bloqueado: Ajuste o Peso e Balanceamento (W&B) no MSFS para {i.PlannedPayloadLbs:F0} lbs.");

        return string.Empty;
    }
}
