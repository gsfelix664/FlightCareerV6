using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using FlightCareer.Domain.Components;

namespace FlightCareer.UI.Views
{
    public enum DialogKind
    {
        Info,
        Success,
        Warning,
        Danger,
        Question
    }

    public enum ServiceOption
    {
        Cancel,
        Normal,
        Express
    }

    /// <summary>
    /// Caixa de diálogo no tema "Avionics Dark" (substitui a MessageBox do Windows em todo o app).
    /// Cabeçalho com ícone colorido pelo tipo, texto rolável para mensagens longas,
    /// Esc cancela, Enter confirma e Ctrl+C copia título e mensagem.
    /// </summary>
    public static class ThemedDialog
    {
        private static readonly Brush Background = Brush("#141C24");
        private static readonly Brush HeaderBackground = Brush("#18222D");
        private static readonly Brush BorderBrush = Brush("#263545");
        private static readonly Brush TextPrimary = Brush("#F0F4F8");
        private static readonly Brush TextSecondary = Brush("#8B9BAE");
        private static readonly Brush ButtonNeutral = Brush("#1F2B37");
        private static readonly Brush ButtonNeutralHover = Brush("#2A3949");
        private static readonly Brush OnAccent = Brush("#0B0F14");
        private static readonly FontFamily UiFont = new("Inter, Segoe UI");

        /// <summary>Botão do diálogo: texto, valor devolvido e se é a ação principal (cor de destaque).</summary>
        public sealed record DialogButton<T>(string Text, T Result, bool IsPrimary = false);

        public static bool Confirm(string title, string message, string confirmText = "Confirmar", DialogKind kind = DialogKind.Info)
            => Show(title, message, kind,
                new[] { new DialogButton<bool>("Cancelar", false), new DialogButton<bool>(confirmText, true, IsPrimary: true) },
                cancelResult: false);

        public static void Info(string title, string message, DialogKind kind = DialogKind.Info)
            => Show(title, message, kind, new[] { new DialogButton<bool>("OK", true, IsPrimary: true) }, cancelResult: true);

        public static ServiceOption ConfirmService(
            string title,
            string message,
            double normalCost,
            double normalHours,
            double expressCost,
            double expressHours,
            DialogKind kind = DialogKind.Info)
            => Show(title, message, kind, new[]
                {
                    new DialogButton<ServiceOption>("Cancelar", ServiceOption.Cancel),
                    new DialogButton<ServiceOption>($"Normal ({WorkshopDowntime.FormatHours(normalHours)}) · {normalCost:C0}", ServiceOption.Normal),
                    new DialogButton<ServiceOption>($"⚡ Expresso ({WorkshopDowntime.FormatHours(expressHours)}) · {expressCost:C0}", ServiceOption.Express, IsPrimary: true)
                },
                cancelResult: ServiceOption.Cancel, enterSelectsPrimary: false, minWidth: 460);

        /// <summary>
        /// Diálogo genérico: devolve o valor do botão clicado; Esc (ou fechar) devolve <paramref name="cancelResult"/>
        /// e Enter aciona o botão principal quando <paramref name="enterSelectsPrimary"/>.
        /// </summary>
        public static T Show<T>(string title, string message, DialogKind kind, IReadOnlyList<DialogButton<T>> buttons,
            T cancelResult, bool enterSelectsPrimary = true, double minWidth = 400)
        {
            var accent = AccentFor(kind);
            T result = cancelResult;

            var window = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.WidthAndHeight,
                ShowInTaskbar = false,
                Topmost = ResolveOwner() == null,
                Title = string.IsNullOrWhiteSpace(title) ? "FlightCareer" : title
            };
            var owner = ResolveOwner();
            if (owner != null)
            {
                window.Owner = owner;
                window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                window.ShowInTaskbar = true;
            }

            // --- Cabeçalho: ícone redondo + título ---
            var icon = new System.Windows.Controls.Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(17),
                Background = Tint(accent, 0x26),
                BorderBrush = Tint(accent, 0x80),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = GlyphFor(kind),
                    Foreground = accent,
                    FontFamily = new FontFamily("Segoe UI Symbol, Segoe UI"),
                    FontWeight = FontWeights.Bold,
                    FontSize = ResolveFont("FontTitle", 16),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };

            var header = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(icon, Dock.Left);
            header.Children.Add(icon);
            header.Children.Add(new StackPanel
            {
                Margin = new Thickness(14, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock
                    {
                        Text = LabelFor(kind),
                        Foreground = TextSecondary,
                        FontFamily = UiFont,
                        FontSize = ResolveFont("FontCaption", 12),
                        FontWeight = FontWeights.SemiBold
                    },
                    new TextBlock
                    {
                        Text = string.IsNullOrWhiteSpace(title) ? LabelFor(kind) : title,
                        Foreground = TextPrimary,
                        FontFamily = UiFont,
                        FontSize = ResolveFont("FontTitle", 16),
                        FontWeight = FontWeights.Bold,
                        TextWrapping = TextWrapping.Wrap,
                        MaxWidth = 440
                    }
                }
            });

            var headerBox = new System.Windows.Controls.Border
            {
                Background = HeaderBackground,
                CornerRadius = new CornerRadius(10, 10, 0, 0),
                Padding = new Thickness(22, 16, 22, 16),
                Child = header
            };

            // --- Corpo: mensagem rolável ---
            var messageBlock = new TextBlock
            {
                Text = message ?? string.Empty,
                Foreground = TextPrimary,
                FontFamily = UiFont,
                FontSize = ResolveFont("FontBody", 13),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 21,
                MaxWidth = 500
            };
            var body = new ScrollViewer
            {
                Content = messageBlock,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MaxHeight = 420,
                Margin = new Thickness(22, 18, 22, 0)
            };

            // --- Rodapé: botões ---
            var buttonRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            bool first = true;
            foreach (var b in buttons)
            {
                var captured = b;
                var button = MakeButton(b.Text, b.IsPrimary ? accent : null, () => { result = captured.Result; window.Close(); });
                if (!first) button.Margin = new Thickness(10, 0, 0, 0);
                if (b.IsPrimary) button.Loaded += (_, _) => button.Focus();
                buttonRow.Children.Add(button);
                first = false;
            }
            var footer = new System.Windows.Controls.Border
            {
                Padding = new Thickness(22, 18, 22, 18),
                Child = buttonRow
            };

            var layout = new DockPanel();
            DockPanel.SetDock(headerBox, Dock.Top);
            DockPanel.SetDock(footer, Dock.Bottom);
            layout.Children.Add(headerBox);
            layout.Children.Add(footer);
            layout.Children.Add(body);

            var card = new System.Windows.Controls.Border
            {
                Background = Background,
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                MinWidth = minWidth,
                Child = new Grid
                {
                    Children =
                    {
                        layout,
                        // Faixa de cor do tipo no topo do cartão
                        new System.Windows.Controls.Border
                        {
                            Height = 3,
                            VerticalAlignment = VerticalAlignment.Top,
                            Background = accent,
                            CornerRadius = new CornerRadius(10, 10, 0, 0)
                        }
                    }
                },
                Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.55, Color = Colors.Black }
            };

            // Margem para a sombra caber na janela transparente
            window.Content = new System.Windows.Controls.Border { Padding = new Thickness(18), Child = card };

            window.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { result = cancelResult; window.Close(); }
                else if (e.Key == Key.Enter && enterSelectsPrimary && buttons.FirstOrDefault(b => b.IsPrimary) is { } primaryButton)
                {
                    result = primaryButton.Result; window.Close();
                }
                else if (e.Key == Key.C && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
                {
                    try { Clipboard.SetText($"{title}\n\n{message}"); }
                    catch (System.Exception ex) { System.Diagnostics.Debug.WriteLine($"[ThemedDialog] Falha ao copiar: {ex.Message}"); }
                }
            };
            card.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) window.DragMove(); };

            window.ShowDialog();
            return result;
        }

        /// <summary>Janela ativa visível do app (o login antes da principal); null se nenhuma.</summary>
        private static Window? ResolveOwner()
        {
            var app = System.Windows.Application.Current;
            if (app == null) return null;
            var windows = app.Windows.OfType<Window>().Where(w => w.IsVisible && w.IsLoaded).ToList();
            return windows.FirstOrDefault(w => w.IsActive)
                ?? (app.MainWindow is { IsVisible: true, IsLoaded: true } main ? main : null)
                ?? windows.FirstOrDefault();
        }

        private static Brush AccentFor(DialogKind kind) => kind switch
        {
            DialogKind.Success => Brush("#00E676"),
            DialogKind.Warning => Brush("#FFB300"),
            DialogKind.Danger => Brush("#FF5252"),
            DialogKind.Question => Brush("#7C9CFF"),
            _ => Brush("#00E5FF")
        };

        private static string GlyphFor(DialogKind kind) => kind switch
        {
            DialogKind.Success => "✓",
            DialogKind.Warning => "!",
            DialogKind.Danger => "✕",
            DialogKind.Question => "?",
            _ => "i"
        };

        private static string LabelFor(DialogKind kind) => kind switch
        {
            DialogKind.Success => "CONCLUÍDO",
            DialogKind.Warning => "ATENÇÃO",
            DialogKind.Danger => "ERRO",
            DialogKind.Question => "CONFIRMAÇÃO",
            _ => "INFORMAÇÃO"
        };

        private static Button MakeButton(string text, Brush? accent, System.Action onClick)
        {
            bool primary = accent != null;
            Brush normal = accent ?? ButtonNeutral;
            Brush hover = primary ? Tint(accent!, 0xD9) : ButtonNeutralHover;

            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(System.Windows.Controls.Border), "Bd");
            border.SetValue(System.Windows.Controls.Border.BackgroundProperty, normal);
            border.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new CornerRadius(6));
            border.SetValue(System.Windows.Controls.Border.PaddingProperty, new Thickness(18, 9, 18, 9));
            if (!primary)
            {
                border.SetValue(System.Windows.Controls.Border.BorderBrushProperty, BorderBrush);
                border.SetValue(System.Windows.Controls.Border.BorderThicknessProperty, new Thickness(1));
            }
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(System.Windows.Controls.Border.BackgroundProperty, hover, "Bd"));
            template.Triggers.Add(hoverTrigger);
            var focusTrigger = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focusTrigger.Setters.Add(new Setter(System.Windows.Controls.Border.BorderBrushProperty, TextPrimary, "Bd"));
            focusTrigger.Setters.Add(new Setter(System.Windows.Controls.Border.BorderThicknessProperty, new Thickness(1), "Bd"));
            template.Triggers.Add(focusTrigger);

            var button = new Button
            {
                Content = new TextBlock
                {
                    Text = text,
                    Foreground = primary ? OnAccent : TextPrimary,
                    FontFamily = UiFont,
                    FontWeight = FontWeights.Bold,
                    FontSize = ResolveFont("FontBody", 13)
                },
                Template = template,
                Cursor = Cursors.Hand,
                MinWidth = 96,
                FocusVisualStyle = null
            };
            button.Click += (_, _) => onClick();
            return button;
        }

        private static double ResolveFont(string key, double fallback)
            => System.Windows.Application.Current?.TryFindResource(key) is double size ? size : fallback;

        private static Brush Tint(Brush brush, byte alpha)
        {
            var c = ((SolidColorBrush)brush).Color;
            var tinted = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
            tinted.Freeze();
            return tinted;
        }

        private static Brush Brush(string hex)
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            brush.Freeze();
            return brush;
        }
    }
}
