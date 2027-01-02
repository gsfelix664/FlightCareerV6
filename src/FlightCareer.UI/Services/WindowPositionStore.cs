using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;

namespace FlightCareer.UI.Services
{
    public sealed class WindowPositionItem
    {
        [JsonPropertyName("left")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Left { get; set; }

        [JsonPropertyName("top")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Top { get; set; }

        [JsonPropertyName("mode")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Mode { get; set; }
    }

    public sealed class WindowPositionStore
    {
        private static readonly Lazy<WindowPositionStore> _shared = new(() => new WindowPositionStore());
        public static WindowPositionStore Shared => _shared.Value;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        private readonly string _filePath;
        private readonly object _lock = new();
        private Dictionary<string, WindowPositionItem>? _cache;

        public WindowPositionStore(string? filePath = null)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                _filePath = Path.Combine(localAppData, "FlightCareer", "window-positions.json");
            }
            else
            {
                _filePath = filePath;
            }
        }

        private void EnsureLoadedLocked()
        {
            if (_cache != null) return;

            _cache = new Dictionary<string, WindowPositionItem>(StringComparer.OrdinalIgnoreCase);

            if (!File.Exists(_filePath))
            {
                return;
            }

            try
            {
                string json = File.ReadAllText(_filePath);
                var items = JsonSerializer.Deserialize<Dictionary<string, WindowPositionItem>>(json, JsonOptions);
                if (items != null)
                {
                    foreach (var kvp in items)
                    {
                        _cache[kvp.Key] = kvp.Value;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WindowPositionStore] Falha ao carregar posições: {ex.Message}");
            }
        }

        public bool TryGet(string key, out Point pos)
        {
            lock (_lock)
            {
                EnsureLoadedLocked();
                if (_cache != null && _cache.TryGetValue(key, out var item) &&
                    item.Left.HasValue && item.Top.HasValue &&
                    !double.IsNaN(item.Left.Value) && !double.IsInfinity(item.Left.Value) &&
                    !double.IsNaN(item.Top.Value) && !double.IsInfinity(item.Top.Value))
                {
                    pos = new Point(item.Left.Value, item.Top.Value);
                    return true;
                }

                pos = default;
                return false;
            }
        }

        public bool TryGetMode(string key, out string mode)
        {
            lock (_lock)
            {
                EnsureLoadedLocked();
                if (_cache != null && _cache.TryGetValue(key, out var item) &&
                    !string.IsNullOrWhiteSpace(item.Mode))
                {
                    mode = item.Mode;
                    return true;
                }

                mode = string.Empty;
                return false;
            }
        }

        public void Save(string key, double left, double top)
        {
            if (double.IsNaN(left) || double.IsInfinity(left) ||
                double.IsNaN(top) || double.IsInfinity(top))
            {
                return;
            }

            lock (_lock)
            {
                EnsureLoadedLocked();
                _cache!.TryGetValue(key, out var existing);
                _cache[key] = new WindowPositionItem
                {
                    Left = Math.Round(left, 1),
                    Top = Math.Round(top, 1),
                    Mode = existing?.Mode
                };

                PersistLocked();
            }
        }

        public void SaveMode(string key, string mode)
        {
            if (string.IsNullOrWhiteSpace(mode))
            {
                return;
            }

            lock (_lock)
            {
                EnsureLoadedLocked();
                _cache!.TryGetValue(key, out var existing);
                _cache[key] = new WindowPositionItem
                {
                    Left = existing?.Left,
                    Top = existing?.Top,
                    Mode = mode
                };

                PersistLocked();
            }
        }

        private void PersistLocked()
        {
            try
            {
                string? dir = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string tempPath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                string json = JsonSerializer.Serialize(_cache, JsonOptions);
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, _filePath, overwrite: true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WindowPositionStore] Falha ao gravar posições: {ex.Message}");
            }
        }
    }
}
