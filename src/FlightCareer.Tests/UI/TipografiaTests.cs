using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Xunit;

namespace FlightCareer.Tests.UI;

public class TipografiaTests
{
    private static readonly IReadOnlyDictionary<string, double> EscalaEsperada = new Dictionary<string, double>
    {
        ["FontCaption"] = 12.0,
        ["FontBody"] = 13.0,
        ["FontEmphasis"] = 14.0,
        ["FontCardTitle"] = 16.0,
        ["FontSection"] = 20.0,
        ["FontScreen"] = 24.0,
        ["FontDisplay"] = 32.0
    };

    private static readonly HashSet<string> XamlExcecoes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Views/DebugOverlayWindow.xaml",
        "Views/DebugWindow.xaml",
        "Views/AlertOverlayWindow.xaml",
        "Views/ObjectiveCardWindow.xaml",
        "Views/Controls/AlertToastList.xaml",
        "Views/Controls/ObjectiveList.xaml",
        "Views/SplashWindow.xaml",
        "Views/Controls/AircraftDiagram.xaml",
        "Themes/Typography.xaml"
    };

    private static readonly Regex StaticResourceRegex = new(
        @"^\{StaticResource\s+([A-Za-z0-9_]+)\}$",
        RegexOptions.Compiled);

    private static readonly Regex LiteralNumberRegex = new(
        @"^\d+(\.\d+)?$",
        RegexOptions.Compiled);

    private static readonly Regex CodeLiteralFontSizeRegex = new(
        @"\bFontSize\s*=\s*\d",
        RegexOptions.Compiled);

    private static string FindUiDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "src")))
        {
            dir = dir.Parent;
        }

        string srcDir = dir != null
            ? Path.Combine(dir.FullName, "src")
            : Path.Combine(Directory.GetCurrentDirectory(), "src");

        string uiDir = Path.Combine(srcDir, "FlightCareer.UI");
        Assert.True(Directory.Exists(uiDir), $"Pasta não encontrada: {uiDir}");
        return uiDir;
    }

    [Fact]
    public void TypographyXaml_DefineSeteRecursosComValoresDaEscala()
    {
        string uiDir = FindUiDirectory();
        string typographyPath = Path.Combine(uiDir, "Themes", "Typography.xaml");
        Assert.True(File.Exists(typographyPath), $"Arquivo não encontrado: {typographyPath}");

        var doc = XDocument.Load(typographyPath);
        XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";
        var recursos = new Dictionary<string, double>(StringComparer.Ordinal);

        foreach (var el in doc.Root!.Elements())
        {
            Assert.Equal("Double", el.Name.LocalName);
            string? key = el.Attribute(xNs + "Key")?.Value;
            Assert.False(string.IsNullOrWhiteSpace(key));
            double valor = double.Parse(el.Value.Trim(), CultureInfo.InvariantCulture);
            recursos[key!] = valor;
        }

        Assert.Equal(EscalaEsperada.Count, recursos.Count);
        foreach (var (chave, esperado) in EscalaEsperada)
        {
            Assert.True(recursos.TryGetValue(chave, out double atual), $"Recurso ausente: {chave}");
            Assert.Equal(esperado, atual);
        }

        // Garante que App.xaml mescla Themes/Typography.xaml
        string appPath = Path.Combine(uiDir, "App.xaml");
        var appDoc = XDocument.Load(appPath);
        XNamespace presNs = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var mergedSources = appDoc.Descendants(presNs + "ResourceDictionary")
            .Select(d => d.Attribute("Source")?.Value)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();

        Assert.Contains(mergedSources, s => string.Equals(s, "Themes/Typography.xaml", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void XamlsForaDasExcecoes_NaoContemFontSizeLiteral()
    {
        string uiDir = FindUiDirectory();
        var xamlFiles = Directory.GetFiles(uiDir, "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                     && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var violations = new List<string>();

        foreach (string file in xamlFiles)
        {
            string relative = Path.GetRelativePath(uiDir, file).Replace('\\', '/');
            if (XamlExcecoes.Contains(relative))
                continue;

            var doc = XDocument.Load(file, LoadOptions.SetLineInfo);
            foreach (var element in doc.Descendants())
            {
                foreach (var attr in element.Attributes())
                {
                    if (IsFontSizeName(attr.Name.LocalName))
                    {
                        ValidateFontSizeValue(relative, ((IXmlLineInfo)attr).LineNumber, attr.Value, violations);
                    }
                }

                if (element.Name.LocalName == "Setter")
                {
                    string? prop = element.Attribute("Property")?.Value;
                    if (!string.IsNullOrEmpty(prop) && IsFontSizeName(prop))
                    {
                        string? value = element.Attribute("Value")?.Value;
                        if (value == null)
                        {
                            var setterValue = element.Elements().FirstOrDefault(e => e.Name.LocalName == "Setter.Value");
                            value = setterValue?.Value?.Trim();
                        }

                        int line = ((IXmlLineInfo)element).LineNumber;
                        ValidateFontSizeValue(relative, line, value ?? string.Empty, violations);
                    }
                }
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void TelasEmCodigo_NaoContemFontSizeLiteralForaDeMarcadoresDoMapa()
    {
        string uiDir = FindUiDirectory();
        var csFiles = Directory.GetFiles(uiDir, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                     && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var violations = new List<string>();

        foreach (string file in csFiles)
        {
            string relative = Path.GetRelativePath(uiDir, file).Replace('\\', '/');
            if (string.Equals(relative, "Utils/FlightMapControl.xaml.cs", StringComparison.OrdinalIgnoreCase))
                continue;

            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].TrimStart();
                if (trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("*", StringComparison.Ordinal))
                    continue;

                if (CodeLiteralFontSizeRegex.IsMatch(lines[i]))
                {
                    violations.Add($"{relative}:{i + 1} -> {lines[i].Trim()}");
                }
            }
        }

        Assert.Empty(violations);
    }

    private static bool IsFontSizeName(string name)
        => string.Equals(name, "FontSize", StringComparison.Ordinal)
        || name.EndsWith(".FontSize", StringComparison.Ordinal);

    private static void ValidateFontSizeValue(string relative, int line, string rawValue, List<string> violations)
    {
        string value = rawValue.Trim();
        if (LiteralNumberRegex.IsMatch(value))
        {
            violations.Add($"{relative}:{line} -> FontSize literal \"{value}\"");
            return;
        }

        var match = StaticResourceRegex.Match(value);
        if (!match.Success || !EscalaEsperada.ContainsKey(match.Groups[1].Value))
        {
            violations.Add($"{relative}:{line} -> FontSize inesperado \"{value}\"");
        }
    }
}
