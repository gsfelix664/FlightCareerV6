using System;
using System.Text;

namespace FlightCareer.Domain.Utils
{
    /// <summary>
    /// Desfaz UTF-8 lido como Latin-1/Windows-1252 ("PindÃ³" → "Pindó"). Só altera quando o texto inteiro volta a bytes
    /// de uma página ocidental e esses bytes formam UTF-8 válido; nome correto ("São Paulo") sai igual.
    /// </summary>
    public static class MojibakeRepair
    {
        // Caracteres do Windows-1252 nas posições 0x80–0x9F ('\0' = posição sem caractere; vem como controle C1)
        private const string Cp1252High = "€\0‚ƒ„…†‡ˆ‰Š‹Œ\0Ž\0\0‘’“”•–—˜™š›œ\0žŸ";
        private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);

        public static string Fix(string? text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? string.Empty;

            // Há nomes corrompidos duas vezes ("ÃƒÂ\u0081stor" → "Ástor")
            for (int pass = 0; pass < 3; pass++)
            {
                string? decoded = DecodeOnce(text);
                if (decoded == null || decoded == text) break;
                text = decoded;
            }
            return text;
        }

        private static string? DecodeOnce(string text)
        {
            var bytes = new byte[text.Length];
            bool hasHigh = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c <= 0xFF)
                {
                    bytes[i] = (byte)c;
                }
                else
                {
                    int idx = Cp1252High.IndexOf(c);
                    if (idx < 0) return null;
                    bytes[i] = (byte)(0x80 + idx);
                }
                hasHigh |= bytes[i] >= 0x80;
            }
            if (!hasHigh) return null;

            try
            {
                return StrictUtf8.GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return null; // não era UTF-8: o texto já estava correto
            }
        }
    }
}
