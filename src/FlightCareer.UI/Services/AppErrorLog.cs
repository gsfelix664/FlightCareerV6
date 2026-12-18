using System;
using System.Diagnostics;
using System.IO;

namespace FlightCareer.UI.Services
{
    /// <summary>
    /// Registra erros de execução em <c>logs/app-errors.log</c> sem nunca lançar exceção.
    /// </summary>
    public static class AppErrorLog
    {
        private static readonly object _lock = new();
        private static readonly string LogFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "app-errors.log");

        public static void Write(string where, Exception ex)
        {
            if (ex == null) return;
            var header = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{where}] {ex.GetType().Name}: {ex.Message}";
            var entry = $"{header}{Environment.NewLine}{ex}{Environment.NewLine}";
            Debug.WriteLine(header);
            AppendLineSafe(entry);
        }

        public static void Write(string where, string message)
        {
            var entry = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{where}] {message}{Environment.NewLine}";
            Debug.WriteLine($"[{where}] {message}");
            AppendLineSafe(entry);
        }

        private static void AppendLineSafe(string text)
        {
            try
            {
                lock (_lock)
                {
                    var dir = Path.GetDirectoryName(LogFilePath);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }
                    File.AppendAllText(LogFilePath, text);
                }
            }
            catch (Exception logEx)
            {
                Debug.WriteLine($"[AppErrorLog] Falha ao gravar log em '{LogFilePath}': {logEx.Message}");
            }
        }
    }
}
