using System;
using System.Diagnostics;

namespace FlightCareer.Domain.Utils
{
    /// <summary>Relógio injetável: o app usa o do sistema; o piloto de teste usa um virtual.</summary>
    public interface IClock
    {
        DateTime Now { get; }
        DateTime UtcNow { get; }
        TimeSpan Elapsed { get; }
    }

    public sealed class SystemClock : IClock
    {
        public static SystemClock Instance { get; } = new();
        private readonly Stopwatch _stopwatch = Stopwatch.StartNew();

        public DateTime Now => DateTime.Now;
        public DateTime UtcNow => DateTime.UtcNow;
        public TimeSpan Elapsed => _stopwatch.Elapsed;
    }

    /// <summary>Relógio avançado à mão (testes e piloto de teste). Seguro entre threads (lock).</summary>
    public sealed class VirtualClock : IClock
    {
        private readonly object _lock = new();
        private readonly DateTime _startUtc;
        private DateTime _utcNow;

        public VirtualClock(DateTime start)
        {
            _startUtc = ToUtc(start);
            _utcNow = _startUtc;
        }

        public DateTime UtcNow
        {
            get { lock (_lock) return _utcNow; }
        }

        public DateTime Now
        {
            get { lock (_lock) return _utcNow.ToLocalTime(); }
        }

        public TimeSpan Elapsed
        {
            get { lock (_lock) return _utcNow - _startUtc; }
        }

        public void Advance(TimeSpan delta)
        {
            if (delta < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(delta), delta, "O avanço do relógio não pode ser negativo.");

            lock (_lock)
            {
                _utcNow += delta;
            }
        }

        public void AdvanceTo(DateTime utc)
        {
            var target = ToUtc(utc);
            lock (_lock)
            {
                if (target > _utcNow)
                    _utcNow = target;
            }
        }

        private static DateTime ToUtc(DateTime dt) => dt.Kind switch
        {
            DateTimeKind.Utc => dt,
            DateTimeKind.Local => dt.ToUniversalTime(),
            _ => DateTime.SpecifyKind(dt, DateTimeKind.Utc)
        };
    }
}
