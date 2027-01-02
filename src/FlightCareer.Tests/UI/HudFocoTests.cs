using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace FlightCareer.Tests.UI;

/// <summary>
/// Um controle clicado que aceita foco ativa a janela do HUD e tira o foco do MSFS (falha do F8 em 02/01/2027).
/// </summary>
public class HudFocoTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static XDocument LoadView(string relativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "src"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return XDocument.Load(Path.Combine(dir!.FullName, "src", "FlightCareer.UI", "Views", relativePath));
    }

    [Fact]
    public void AlertToastList_NaoAceitaFoco()
    {
        var controls = LoadView(Path.Combine("Controls", "AlertToastList.xaml")).Descendants()
            .Where(e => e.Name.LocalName is "Button" or "ItemsControl")
            .ToList();

        Assert.True(controls.Count >= 4, $"Esperados ao menos 4 controles, achados {controls.Count}.");
        Assert.All(controls, c => Assert.Equal("False", (string?)c.Attribute("Focusable")));
    }

    [Fact]
    public void FaixaDeAvisosDoHud_NaoAceitaFoco()
    {
        var scroll = LoadView("DebugOverlayWindow.xaml").Descendants()
            .Single(e => (string?)e.Attribute(X + "Name") == "AlertScrollViewer");

        Assert.Equal("False", (string?)scroll.Attribute("Focusable"));
    }
}
