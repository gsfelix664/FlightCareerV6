using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;

namespace FlightCareer.UI.Views
{
    /// <summary>
    /// Aviso discreto no canto da janela principal: confirma o que o piloto acabou de fazer e some sozinho.
    /// Use para sucesso e informação. Erro, bloqueio e decisão continuam em <see cref="AppMessageBox"/> / <see cref="ThemedDialog"/>.
    /// </summary>
    public static class AppToast
    {
        public const int MaxVisible = 3;

        public static ObservableCollection<ToastItem> Items { get; } = new();

        /// <summary>Quantos <see cref="Controls.ToastHost"/> estão carregados; sem nenhum, o aviso cai na caixa do app.</summary>
        internal static int HostCount { get; set; }

        /// <summary>Pode ser chamado de qualquer thread; não bloqueia quem chamou.</summary>
        public static void Show(string title, string message = "", DialogKind kind = DialogKind.Success)
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null) return;
            if (!dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(() => Show(title, message, kind));
                return;
            }

            if (HostCount == 0)
            {
                AppMessageBox.Show(message, title, kind);
                return;
            }

            while (Items.Count >= MaxVisible) Dismiss(Items[0]);
            var item = new ToastItem(title, message, kind);
            Items.Add(item);
            item.Resume();
        }

        internal static void Dismiss(ToastItem item)
        {
            item.Pause();
            Items.Remove(item);
        }

        /// <summary>Tempo na tela conforme o tamanho do texto: de 5 a 12 segundos.</summary>
        internal static TimeSpan DurationFor(string title, string message)
            => TimeSpan.FromSeconds(Math.Clamp(3.0 + (title.Length + message.Length) / 15.0, 5.0, 12.0));
    }

    /// <summary>Um aviso na tela; o relógio para enquanto o mouse está em cima.</summary>
    public sealed class ToastItem
    {
        private readonly DispatcherTimer _timer;

        public ToastItem(string title, string message, DialogKind kind)
        {
            Title = title;
            Message = message;
            (Glyph, Accent) = kind switch
            {
                DialogKind.Success => ("✓", Brush("#2ECC71")),
                DialogKind.Warning => ("!", Brush("#F59E0B")),
                DialogKind.Danger => ("!", Brush("#FF5252")),
                _ => ("i", Brush("#00E5FF"))
            };
            DismissCommand = new RelayCommand(() => AppToast.Dismiss(this));
            _timer = new DispatcherTimer { Interval = AppToast.DurationFor(title, message) };
            _timer.Tick += (_, _) => AppToast.Dismiss(this);
        }

        public string Title { get; }
        public string Message { get; }
        public string Glyph { get; }
        public Brush Accent { get; }
        public Visibility MessageVisibility => string.IsNullOrWhiteSpace(Message) ? Visibility.Collapsed : Visibility.Visible;
        public IRelayCommand DismissCommand { get; }

        public void Pause() => _timer.Stop();
        public void Resume() => _timer.Start();

        private static Brush Brush(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }
    }
}
