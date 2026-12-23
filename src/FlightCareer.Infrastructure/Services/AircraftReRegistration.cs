using System;
using System.Linq;
using System.Threading.Tasks;
using FlightCareer.Domain.Components;
using FlightCareer.Domain.Economy;
using FlightCareer.Domain.Entities;
using FlightCareer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlightCareer.Infrastructure.Services
{
    /// <summary>
    /// Troca a matrícula do avião por uma do país onde ele está. É sorteada, e só vale quando a atual é de outro país:
    /// assim não dá para repetir a troca até sair a matrícula desejada.
    /// </summary>
    public static class AircraftReRegistration
    {
        public static async Task<(RegistrationCountry? Country, string? Block)> CheckAsync(
            AppDbContext context, PilotAircraft aircraft, AircraftRegistrations? registrations = null)
        {
            string? code = await context.Airports.AsNoTracking()
                .Where(a => a.ICAO == aircraft.CurrentLocationICAO)
                .Select(a => a.Country)
                .FirstOrDefaultAsync();
            var country = (registrations ?? AircraftRegistrations.Default).For(code);

            if (country == null)
                return (null, $"Não há registro de aeronaves disponível no país onde o avião está ({aircraft.CurrentLocationICAO}).");
            if (country.Matches(aircraft.Prefix))
                return (null, $"{aircraft.Prefix} já é uma matrícula do país onde o avião está ({country.Name}). Para trocar, leve o avião a outro país.");
            return (country, null);
        }

        public static async Task<(bool Success, string Message)> ApplyAsync(
            AppDbContext context, Guid aircraftId, IRandomSource random, AircraftRegistrations? registrations = null)
        {
            var aircraft = await context.PilotAircrafts.FirstOrDefaultAsync(a => a.Id == aircraftId);
            if (aircraft == null) return (false, "Aeronave não encontrada.");

            var (country, block) = await CheckAsync(context, aircraft, registrations);
            if (country == null) return (false, block!);

            string old = aircraft.Prefix;
            aircraft.Prefix = await NewPrefixAsync(context, country, random);

            // Se estiver à venda, o anúncio acompanha
            var listing = await context.MarketListings.FirstOrDefaultAsync(l => l.PlayerAircraftId == aircraftId && !l.IsSold);
            if (listing != null) listing.Prefix = aircraft.Prefix;

            await context.SaveChangesAsync();
            return (true, $"{old} agora é {aircraft.Prefix} ({country.Name}).");
        }

        /// <summary>Matrícula sorteada que ainda não existe na frota nem no Mercado.</summary>
        public static async Task<string> NewPrefixAsync(AppDbContext context, RegistrationCountry country, IRandomSource random)
        {
            string prefix = country.Generate(random);
            for (int i = 0; i < 20; i++)
            {
                bool used = context.MarketListings.Local.Any(l => l.Prefix == prefix)
                    || await context.PilotAircrafts.AnyAsync(a => a.Prefix == prefix)
                    || await context.MarketListings.AnyAsync(l => l.Prefix == prefix);
                if (!used) break;
                prefix = country.Generate(random);
            }
            return prefix;
        }
    }
}
