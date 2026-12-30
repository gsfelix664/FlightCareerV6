using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using FlightCareer.Domain.Entities;

namespace FlightCareer.Domain.Economy
{
    /// <summary>Definição de um plano de seguro aeronáutico (RETA e cobertura de casco).</summary>
    public sealed record InsurancePlan(
        string Id,
        string Name,
        string Badge,
        string Description,
        double HullAnnualRate,
        double HullCoverage,
        double DeductibleRate);

    /// <summary>Regras e tabela de prêmios do seguro em 3 planos carregadas de insurance_plans.json.</summary>
    public sealed record InsuranceRules(
        int TermDays,
        double HullMinMonthly,
        IReadOnlyDictionary<string, double> RetaMonthlyByClass,
        double RetaMonthlyDefault,
        IReadOnlyList<InsurancePlan> Plans,
        double AccidentWindowFlightHours = 100.0,
        double AccidentSurchargePerLoss = 0.5,
        double AccidentSurchargeMax = 3.0,
        double AccidentDeductiblePerLoss = 0.10,
        double AccidentDeductibleMax = 0.50)
    {
        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        private static readonly Lazy<InsuranceRules> _default = new(() => LoadDefault());
        public static InsuranceRules Default => _default.Value;

        public static InsuranceRules LoadDefault() => Load(null);

        public static InsuranceRules Load(string? directory = null)
        {
            string[] candidates = directory != null
                ? new[] { Path.Combine(directory, "insurance_plans.json") }
                : new[]
                {
                    Path.Combine(AppContext.BaseDirectory, "Data", "insurance_plans.json"),
                    Path.Combine(Directory.GetCurrentDirectory(), "Data", "insurance_plans.json"),
                    Path.Combine(Directory.GetCurrentDirectory(), "src", "FlightCareer.Infrastructure", "Data", "insurance_plans.json"),
                    Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "FlightCareer.Infrastructure", "Data", "insurance_plans.json")
                };

            foreach (var path in candidates)
            {
                try
                {
                    if (File.Exists(path))
                    {
                        return LoadFromJson(File.ReadAllText(path));
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[InsuranceRules] Falha ao ler '{path}': {ex.Message}");
                }
            }

            return CreateFallback();
        }

        public static InsuranceRules LoadFromJson(string json)
        {
            var dto = JsonSerializer.Deserialize<InsuranceRulesDto>(json, JsonOpts);
            if (dto == null) return CreateFallback();

            var fallback = CreateFallback();
            var retaMap = dto.RetaMonthlyByClass != null
                ? new Dictionary<string, double>(dto.RetaMonthlyByClass, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, double>(fallback.RetaMonthlyByClass, StringComparer.OrdinalIgnoreCase);

            var plans = dto.Plans is { Count: > 0 }
                ? dto.Plans.Select(p => new InsurancePlan(
                    p.Id ?? InsurancePolicy.BasicPlanId,
                    p.Name ?? string.Empty,
                    p.Badge ?? string.Empty,
                    p.Description ?? string.Empty,
                    p.HullAnnualRate,
                    p.HullCoverage,
                    p.DeductibleRate)).ToList()
                : fallback.Plans;

            return new InsuranceRules(
                dto.TermDays > 0 ? dto.TermDays : fallback.TermDays,
                dto.HullMinMonthly >= 0 ? dto.HullMinMonthly : fallback.HullMinMonthly,
                retaMap,
                dto.RetaMonthlyDefault > 0 ? dto.RetaMonthlyDefault : fallback.RetaMonthlyDefault,
                plans,
                dto.AccidentWindowFlightHours is > 0 ? dto.AccidentWindowFlightHours.Value : fallback.AccidentWindowFlightHours,
                dto.AccidentSurchargePerLoss is >= 0 ? dto.AccidentSurchargePerLoss.Value : fallback.AccidentSurchargePerLoss,
                dto.AccidentSurchargeMax is >= 0 ? dto.AccidentSurchargeMax.Value : fallback.AccidentSurchargeMax,
                dto.AccidentDeductiblePerLoss is >= 0 ? dto.AccidentDeductiblePerLoss.Value : fallback.AccidentDeductiblePerLoss,
                dto.AccidentDeductibleMax is >= 0 ? dto.AccidentDeductibleMax.Value : fallback.AccidentDeductibleMax);
        }

        private static InsuranceRules CreateFallback()
        {
            var reta = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
            {
                ["A"] = 35,
                ["B"] = 55,
                ["C"] = 65,
                ["D"] = 55,
                ["E"] = 110,
                ["F"] = 220,
                ["G"] = 600,
                ["H"] = 1200,
                ["I"] = 6000,
                ["J"] = 12000
            };

            var plans = new List<InsurancePlan>
            {
                new("basic", "Básico (RETA)", "RETA BÁSICO",
                    "Obrigatório por lei. Cobre só danos a terceiros; o casco não tem cobertura.",
                    0.0, 0.0, 0.0),
                new("standard", "Padrão (Casco + RETA)", "CASCO+RETA",
                    "RETA e 80 % do casco na perda total (acidente ou dano irreparável).",
                    0.015, 0.80, 0.05),
                new("total", "Total (Casco 95 % + RETA)", "ALL-RISK",
                    "RETA e 95 % do casco na perda total, com franquia menor.",
                    0.025, 0.95, 0.02)
            };

            return new InsuranceRules(30, 50.0, reta, 55.0, plans, 100.0, 0.5, 3.0, 0.10, 0.50);
        }

        private sealed class InsuranceRulesDto
        {
            public int TermDays { get; set; }
            public double HullMinMonthly { get; set; }
            public double? AccidentWindowFlightHours { get; set; }
            public double? AccidentSurchargePerLoss { get; set; }
            public double? AccidentSurchargeMax { get; set; }
            public double? AccidentDeductiblePerLoss { get; set; }
            public double? AccidentDeductibleMax { get; set; }
            public Dictionary<string, double>? RetaMonthlyByClass { get; set; }
            public double RetaMonthlyDefault { get; set; }
            public List<InsurancePlanDto>? Plans { get; set; }
        }

        private sealed class InsurancePlanDto
        {
            public string? Id { get; set; }
            public string? Name { get; set; }
            public string? Badge { get; set; }
            public string? Description { get; set; }
            public double HullAnnualRate { get; set; }
            public double HullCoverage { get; set; }
            public double DeductibleRate { get; set; }
        }
    }

    /// <summary>Regras puras de cálculo, vigência, renovação e bloqueio por RETA vencido.</summary>
    public static class InsurancePolicy
    {
        public const string BasicPlanId = "basic";

        public static InsurancePlan ResolvePlan(InsuranceRules r, string? planId)
        {
            if (!string.IsNullOrWhiteSpace(planId))
            {
                foreach (var p in r.Plans)
                {
                    if (string.Equals(p.Id, planId.Trim(), StringComparison.OrdinalIgnoreCase))
                        return p;
                }
            }

            foreach (var p in r.Plans)
            {
                if (string.Equals(p.Id, BasicPlanId, StringComparison.OrdinalIgnoreCase))
                    return p;
            }

            return r.Plans[0];
        }

        public static string NormalizePlanId(InsuranceRules r, string? planId) => ResolvePlan(r, planId).Id;

        public static double AccidentMultiplier(InsuranceRules r, int recentLosses)
        {
            int losses = Math.Max(0, recentLosses);
            if (losses == 0) return 1.0;

            double surcharge = Math.Min(
                Math.Max(0.0, r.AccidentSurchargeMax),
                Math.Max(0.0, r.AccidentSurchargePerLoss) * losses);

            return 1.0 + surcharge;
        }

        public static double MonthlyPremium(InsuranceRules r, string? planId, string? classKey, double hullValue, int recentLosses = 0)
        {
            var plan = ResolvePlan(r, planId);
            double reta = !string.IsNullOrWhiteSpace(classKey) && r.RetaMonthlyByClass.TryGetValue(classKey.Trim(), out var v)
                ? v
                : r.RetaMonthlyDefault;

            double hullMonthly = plan.HullAnnualRate > 0.0
                ? Math.Max(r.HullMinMonthly, Math.Max(0.0, hullValue) * plan.HullAnnualRate / 12.0)
                : 0.0;

            return Math.Round((reta + hullMonthly) * AccidentMultiplier(r, recentLosses), 2);
        }

        public static double Payout(InsuranceRules r, string? planId, double hullValue)
        {
            var plan = ResolvePlan(r, planId);
            return Math.Round(Math.Max(0.0, hullValue) * plan.HullCoverage, 2);
        }

        /// <summary>Pontos somados à franquia (0,10 = 10 % do casco) pelos acidentes recentes do piloto.</summary>
        public static double AccidentDeductibleExtra(InsuranceRules r, int priorLosses) =>
            Math.Min(Math.Max(0.0, r.AccidentDeductibleMax), Math.Max(0.0, r.AccidentDeductiblePerLoss) * Math.Max(0, priorLosses));

        /// <summary>
        /// Franquia do plano com o histórico anterior ao acidente. Nunca passa da cobertura; plano sem casco não tem franquia.
        /// </summary>
        public static double DeductibleRate(InsuranceRules r, string? planId, int priorLosses = 0)
        {
            var plan = ResolvePlan(r, planId);
            if (plan.HullCoverage <= 0.0) return 0.0;
            return Math.Min(plan.HullCoverage, plan.DeductibleRate + AccidentDeductibleExtra(r, priorLosses));
        }

        public static double Deductible(InsuranceRules r, string? planId, double hullValue, int priorLosses = 0) =>
            Math.Round(Math.Max(0.0, hullValue) * DeductibleRate(r, planId, priorLosses), 2);

        public static bool IsActive(DateTime? expiration, DateTime clock)
        {
            return expiration.HasValue && expiration.Value > clock;
        }

        /// <summary>
        /// Motivo para recusar a contratação, ou null se permitida. O mesmo plano só é renovado depois de vencido;
        /// trocar de plano com a apólice ativa continua permitido.
        /// </summary>
        public static string? RenewalBlockReason(DateTime? expiration, string? currentPlanId, string? newPlanId, DateTime clock)
        {
            if (!IsActive(expiration, clock)) return null;

            string current = string.IsNullOrWhiteSpace(currentPlanId) ? BasicPlanId : currentPlanId.Trim();
            string next = string.IsNullOrWhiteSpace(newPlanId) ? BasicPlanId : newPlanId.Trim();
            if (!string.Equals(current, next, StringComparison.OrdinalIgnoreCase)) return null;

            return $"O seguro já está pago e ativo até {expiration!.Value:dd/MM/yyyy}. A renovação só é aceita depois do vencimento.";
        }

        public static int DaysLeft(DateTime? expiration, DateTime clock)
        {
            if (!IsActive(expiration, clock)) return 0;
            return Math.Max(0, (int)Math.Floor((expiration!.Value - clock).TotalDays));
        }

        public static string? BlockReason(DateTime? expiration, DateTime clock, string prefix)
        {
            if (IsActive(expiration, clock)) return null;
            return $"Seguro RETA vencido: a {prefix} não pode voar. Renove no Hangar.";
        }

        /// <summary>
        /// Concede RETA inicial de 30 dias apenas para aeronaves antigas sem data gravada (null).
        /// Aeronaves que já tiveram seguro vencido não são renovadas automaticamente.
        /// </summary>
        public static bool EnsureInitialRetaIfUnset(PilotAircraft aircraft, DateTime clock, int termDays = 30)
        {
            if (aircraft.InsuranceExpirationDate != null) return false;
            aircraft.InsurancePlanId = BasicPlanId;
            aircraft.InsuranceExpirationDate = clock.AddDays(termDays);
            return true;
        }
    }
}
