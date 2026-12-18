using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using FlightCareer.Infrastructure.Replay;

namespace FlightCareer.TestPilot.Engine
{
    /// <summary>
    /// Exporta as entradas de entrada (<c>SimInputEntry</c>) de uma <see cref="FlightTimeline"/>
    /// no formato <c>-input.jsonl.gz</c> lido por <c>SimInputLogReader</c>.
    /// </summary>
    public static class TimelineExporter
    {
        public static int Export(string path, FlightTimeline timeline)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("Caminho de exportação não informado.", nameof(path));
            }
            ArgumentNullException.ThrowIfNull(timeline);

            string fullPath = Path.GetFullPath(path);
            string? dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using var file = File.Create(fullPath);
            Stream stream = fullPath.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
                ? new GZipStream(file, CompressionLevel.Optimal)
                : file;
            using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            int count = 0;
            DateTime metaUtc = timeline.StartUtc == DateTime.MinValue ? DateTime.UtcNow : timeline.StartUtc;
            writer.Write("{\"t\":\"");
            writer.Write(metaUtc.ToString("O"));
            writer.Write("\",\"k\":\"meta\",\"d\":{\"version\":1,\"app\":\"FlightCareer\",\"fuzz\":true}}");
            writer.WriteLine();
            count++;

            foreach (var e in timeline.Events)
            {
                if (e.Input == null || string.Equals(e.Input.Kind, "meta", StringComparison.Ordinal))
                {
                    continue;
                }

                writer.Write("{\"t\":\"");
                writer.Write(e.Utc.ToString("O"));
                writer.Write("\",\"k\":");
                writer.Write(JsonSerializer.Serialize(e.Input.Kind));
                writer.Write(",\"d\":");
                writer.Write(e.Input.Data.GetRawText());
                writer.WriteLine("}");
                count++;
            }

            writer.Flush();
            return count;
        }
    }
}
