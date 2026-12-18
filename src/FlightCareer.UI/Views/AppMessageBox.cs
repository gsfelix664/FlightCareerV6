using System;
using System.Diagnostics;
using System.Windows;

namespace FlightCareer.UI.Views
{
    /// <summary>
    /// Substituto da <see cref="MessageBox"/> do Windows com o visual do app (<see cref="ThemedDialog"/>).
    /// Mesmas assinaturas e mesmos <see cref="MessageBoxResult"/>; pode ser chamado de qualquer thread.
    /// Se o diálogo temático falhar (ex.: erro fatal na inicialização), cai na MessageBox nativa.
    /// </summary>
    public static class AppMessageBox
    {
        public static MessageBoxResult Show(string message)
            => Show(message, string.Empty, MessageBoxButton.OK, MessageBoxImage.Information);

        public static MessageBoxResult Show(string message, string title)
            => Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);

        public static MessageBoxResult Show(string message, string title, MessageBoxButton button)
            => Show(message, title, button, button == MessageBoxButton.OK ? MessageBoxImage.Information : MessageBoxImage.Question);

        public static MessageBoxResult Show(string message, string title, MessageBoxButton button, MessageBoxImage image)
            => Show(message, title, button, KindFor(image));

        /// <summary>Versão com o tipo do app (permite <see cref="DialogKind.Success"/>).</summary>
        public static MessageBoxResult Show(string message, string title, DialogKind kind)
            => Show(message, title, MessageBoxButton.OK, kind);

        public static MessageBoxResult Show(string message, string title, MessageBoxButton button, DialogKind kind)
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                return dispatcher.Invoke(() => Show(message, title, button, kind));
            }

            try
            {
                return ThemedDialog.Show(title, message, kind, ButtonsFor(button), CancelResultFor(button));
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[AppMessageBox] Diálogo temático falhou, usando o nativo: {ex.Message}");
                return MessageBox.Show(message, title, button, ImageFor(kind));
            }
        }

        private static ThemedDialog.DialogButton<MessageBoxResult>[] ButtonsFor(MessageBoxButton button) => button switch
        {
            MessageBoxButton.YesNo => new[]
            {
                new ThemedDialog.DialogButton<MessageBoxResult>("Não", MessageBoxResult.No),
                new ThemedDialog.DialogButton<MessageBoxResult>("Sim", MessageBoxResult.Yes, IsPrimary: true)
            },
            MessageBoxButton.YesNoCancel => new[]
            {
                new ThemedDialog.DialogButton<MessageBoxResult>("Cancelar", MessageBoxResult.Cancel),
                new ThemedDialog.DialogButton<MessageBoxResult>("Não", MessageBoxResult.No),
                new ThemedDialog.DialogButton<MessageBoxResult>("Sim", MessageBoxResult.Yes, IsPrimary: true)
            },
            MessageBoxButton.OKCancel => new[]
            {
                new ThemedDialog.DialogButton<MessageBoxResult>("Cancelar", MessageBoxResult.Cancel),
                new ThemedDialog.DialogButton<MessageBoxResult>("OK", MessageBoxResult.OK, IsPrimary: true)
            },
            _ => new[] { new ThemedDialog.DialogButton<MessageBoxResult>("OK", MessageBoxResult.OK, IsPrimary: true) }
        };

        /// <summary>Esc/fechar: "Não" no Sim/Não (como a MessageBox nativa, que não deixa fechar), Cancelar ou OK.</summary>
        private static MessageBoxResult CancelResultFor(MessageBoxButton button) => button switch
        {
            MessageBoxButton.YesNo => MessageBoxResult.No,
            MessageBoxButton.YesNoCancel or MessageBoxButton.OKCancel => MessageBoxResult.Cancel,
            _ => MessageBoxResult.OK
        };

        private static DialogKind KindFor(MessageBoxImage image) => image switch
        {
            MessageBoxImage.Error => DialogKind.Danger,           // Error = Hand = Stop
            MessageBoxImage.Warning => DialogKind.Warning,        // Warning = Exclamation
            MessageBoxImage.Question => DialogKind.Question,
            _ => DialogKind.Info
        };

        private static MessageBoxImage ImageFor(DialogKind kind) => kind switch
        {
            DialogKind.Danger => MessageBoxImage.Error,
            DialogKind.Warning => MessageBoxImage.Warning,
            DialogKind.Question => MessageBoxImage.Question,
            _ => MessageBoxImage.Information
        };
    }
}
