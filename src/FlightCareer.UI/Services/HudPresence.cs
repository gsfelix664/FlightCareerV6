using System;
using FlightCareer.Domain.Utils;

namespace FlightCareer.UI.Services
{
    /// <summary>
    /// Estado compartilhado indicando se o HUD está visível e fixado (topmost) para hospedar
    /// os avisos e objetivos do voo. Uso exclusivo na thread da UI.
    /// </summary>
    public sealed class HudPresence
    {
        public bool IsHosting { get; private set; }

        public event Action? Changed;

        public void Update(bool visible, bool topmost)
        {
            bool next = HudMessageRules.HostsMessages(visible, topmost);
            if (next == IsHosting) return;

            IsHosting = next;
            Changed?.Invoke();
        }
    }
}
