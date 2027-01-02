using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using FlightCareer.UI.ViewModels;
using FlightCareer.UI.Views;

namespace FlightCareer.UI.Services
{
    /// <summary>
    /// Mostra as mensagens do voo no overlay por cima do simulador em vez de caixas modais no app.
    /// A janela é criada na primeira mensagem e escondida quando a fila esvazia. Pode ser chamado de qualquer thread.
    /// </summary>
    public class AlertOverlayService
    {
        private readonly AlertOverlayViewModel _viewModel = new();
        private readonly HudPresence? _hudPresence;
        private AlertOverlayWindow? _window;

        public AlertOverlayViewModel ViewModel => _viewModel;

        public AlertOverlayService(HudPresence? hudPresence = null)
        {
            _hudPresence = hudPresence;
            _viewModel.HasToastsChanged += _ => SyncWindowVisibility();
            if (_hudPresence != null)
            {
                _hudPresence.Changed += OnHudPresenceChanged;
            }
        }

        private void OnHudPresenceChanged()
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
                return;

            dispatcher.BeginInvoke(() =>
            {
                if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
                    return;

                try
                {
                    SyncWindowVisibility();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[AlertOverlay] Falha ao alternar overlay: {ex.Message}");
                }
            });
        }

        private void SyncWindowVisibility()
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
                return;

            bool shouldShow = _viewModel.Toasts.Count > 0 && !(_hudPresence?.IsHosting ?? false);
            if (shouldShow)
            {
                _window ??= new AlertOverlayWindow { DataContext = _viewModel };
                if (!_window.IsVisible)
                {
                    _window.Show();
                }
            }
            else if (_window != null && _window.IsVisible)
            {
                _window.Hide();
            }
        }

        public void Show(string title, string message, AlertKind kind, bool sticky = false) =>
            Show(title, message, kind, sticky, actions: null);

        public void Show(
            string title,
            string message,
            AlertKind kind,
            bool sticky,
            IReadOnlyList<AlertAction>? actions)
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
                return;

            dispatcher.BeginInvoke(() =>
            {
                if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
                    return;

                try
                {
                    _viewModel.Show(title, message, kind, sticky, actions);
                    SyncWindowVisibility();
                }
                catch (Exception ex)
                {
                    // Sem overlay, a mensagem não pode se perder: volta para a caixa do app
                    Debug.WriteLine($"[AlertOverlay] Falha ao mostrar no overlay: {ex.Message}");
                    Views.AppMessageBox.Show(message, title, MessageBoxButton.OK,
                        kind == AlertKind.Error ? MessageBoxImage.Error : MessageBoxImage.Information);
                }
            });
        }
    }
}
