using System.Collections.Generic;
using System.Text.Json.Serialization;
using FlightCareer.TestPilot.Audit;

namespace FlightCareer.TestPilot.Fuzz
{
    public sealed record FuzzCase(
        [property: JsonPropertyName("iteracao")] int Iteracao,
        [property: JsonPropertyName("sementeMestre")] int SementeMestre,
        [property: JsonPropertyName("sementeCaso")] int SementeCaso,
        [property: JsonPropertyName("voo")] string Voo,
        [property: JsonPropertyName("arquivoVoo")] string ArquivoVoo,
        [property: JsonPropertyName("aviao")] string? Aviao,
        [property: JsonPropertyName("escolhaMissao")] string EscolhaMissao,
        [property: JsonPropertyName("mutacoes")] string Mutacoes,
        [property: JsonPropertyName("caos")] string Caos,
        [property: JsonPropertyName("estado")] string Estado,
        [property: JsonPropertyName("inicio")] string Inicio = "auto",
        [property: JsonPropertyName("desfecho")] string Desfecho = "auto",
        [property: JsonPropertyName("pernas")] int Pernas = 1);

    public sealed record FuzzExportedOutcome(
        [property: JsonPropertyName("success")] bool Success,
        [property: JsonPropertyName("revenue")] double Revenue,
        [property: JsonPropertyName("xp")] int Xp,
        [property: JsonPropertyName("message")] string Message);

    public sealed record FuzzExportedResult(
        [property: JsonPropertyName("rotulo")] string Rotulo,
        [property: JsonPropertyName("started")] bool Started,
        [property: JsonPropertyName("finished")] bool Finished,
        [property: JsonPropertyName("cancelled")] bool Cancelled,
        [property: JsonPropertyName("totalLoss")] bool TotalLoss,
        [property: JsonPropertyName("outcome")] FuzzExportedOutcome? Outcome,
        [property: JsonPropertyName("missao")] string? Missao,
        [property: JsonPropertyName("missaoSubId")] string? MissaoSubId,
        [property: JsonPropertyName("aviaoUsado")] string? AviaoUsado,
        [property: JsonPropertyName("minutosVirtuais")] double MinutosVirtuais);

    public sealed record FuzzExportedCheck(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("status")] string Status,
        [property: JsonPropertyName("classe")] string Classe,
        [property: JsonPropertyName("esperado")] string Esperado,
        [property: JsonPropertyName("observado")] string Observado,
        [property: JsonPropertyName("detalhe")] string Detalhe);

    public sealed record FuzzExportedException(
        [property: JsonPropertyName("tipo")] string Tipo,
        [property: JsonPropertyName("mensagem")] string Mensagem,
        [property: JsonPropertyName("pilha")] string Pilha);

    public sealed record FuzzExportedCase(
        [property: JsonPropertyName("caso")] FuzzCase Caso,
        [property: JsonPropertyName("db")] string? Db,
        [property: JsonPropertyName("pilot")] string? Pilot,
        [property: JsonPropertyName("comando")] string Comando,
        [property: JsonPropertyName("resultado")] FuzzExportedResult? Resultado,
        [property: JsonPropertyName("checks")] IReadOnlyList<FuzzExportedCheck> Checks,
        [property: JsonPropertyName("excecao")] FuzzExportedException? Excecao);

    public sealed record FuzzCaseRecord(
        FuzzCase Case,
        string AircraftUsed,
        string MissionLabel,
        string ActiveMutations,
        string OutcomeLabel,
        int OkCount,
        int WarnCount,
        int FailCount,
        IReadOnlyList<string> BrokenInvariantIds,
        IReadOnlyList<AuditCheck> AllChecks,
        double? DeltaMainTires,
        double? DeltaNoseTire,
        double? DeltaBrakes,
        double? DeltaNoseSteering,
        double VirtualMinutes,
        double WallSeconds,
        bool IsFailure,
        string CaseRelativeDir,
        string Command,
        string? ExceptionType,
        string? ExceptionFirstLine,
        string RouteDescriptions = "");
}
