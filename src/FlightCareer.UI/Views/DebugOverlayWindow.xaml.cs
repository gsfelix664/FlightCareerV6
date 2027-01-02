using System;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using FlightCareer.Domain.Utils;
using FlightCareer.UI.Services;
using FlightCareer.UI.Utils;
using FlightCareer.UI.ViewModels;
using FlightCareer.UI.Views.Controls;
using Microsoft.Extensions.DependencyInjection;

namespace FlightCareer.UI.Views
{
    public partial class DebugOverlayWindow : Window
    {
        private const int WM_MOUSEACTIVATE = 0x0021;
        private static readonly IntPtr MA_NOACTIVATE = new(3);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        private DebugOverlayViewModel? _attachedVm;
        private HwndSource? _hwndSource;
        private bool _isClosed;
        private INotifyCollectionChanged? _alertToasts;

        public DebugOverlayWindow()
        {
            InitializeComponent();
            ApplySavedOrDefaultPosition();
            SourceInitialized += OnSourceInitialized;
            DataContextChanged += DebugOverlayWindow_DataContextChanged;
            Closing += (s, e) => SavePosition();
            Closed += (s, e) =>
            {
                _isClosed = true;
                _attachedVm?.SetWindowVisible(false);
                DetachVm();
                if (_hwndSource != null)
                {
                    _hwndSource.RemoveHook(WndProc);
                    _hwndSource = null;
                }
            };
            IsVisibleChanged += (s, e) =>
            {
                _attachedVm?.SetWindowVisible(IsOnScreen);
                if (!IsVisible)
                {
                    SavePosition();
                }
                else if (_attachedVm?.IsTabletMode == true)
                {
                    ScrollAlertsToEnd();
                }
            };
            StateChanged += (s, e) => _attachedVm?.SetWindowVisible(IsOnScreen);
        }

        // Minimizado pela barra de tarefas continua "IsVisible": sem isto os avisos ficariam num HUD que ninguém vê
        private bool IsOnScreen => IsVisible && WindowState != WindowState.Minimized;

        public static DebugOverlayWindow ShowOrActivate(
            IServiceProvider serviceProvider,
            Action<DebugOverlayViewModel>? configure = null)
        {
            var existing = System.Windows.Application.Current?.Windows
                .OfType<DebugOverlayWindow>()
                .FirstOrDefault(w => !w._isClosed);

            var window = existing ?? serviceProvider.GetRequiredService<DebugOverlayWindow>();
            if (configure != null && window.DataContext is DebugOverlayViewModel vm)
            {
                configure(vm);
            }

            if (window.WindowState == WindowState.Minimized)
            {
                window.WindowState = WindowState.Normal;
            }
            if (!window.IsVisible)
            {
                window.Show();
            }
            window.Activate();
            return window;
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                _hwndSource = HwndSource.FromHwnd(hwnd);
                _hwndSource?.AddHook(WndProc);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[DebugOverlay] Falha ao registrar hook WM_MOUSEACTIVATE: {ex.Message}");
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_MOUSEACTIVATE && IsCursorOverAlertBanner())
            {
                handled = true;
                return MA_NOACTIVATE;
            }
            return IntPtr.Zero;
        }

        private bool IsCursorOverAlertBanner()
        {
            if (AlertBannerHost == null || AlertBannerHost.Visibility != Visibility.Visible || !AlertBannerHost.IsLoaded)
            {
                return false;
            }

            try
            {
                if (!GetCursorPos(out var pt)) return false;
                var local = AlertBannerHost.PointFromScreen(new Point(pt.X, pt.Y));
                return local.X >= 0 && local.X <= AlertBannerHost.ActualWidth
                    && local.Y >= 0 && local.Y <= AlertBannerHost.ActualHeight;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[DebugOverlay] Falha ao verificar cursor sobre avisos: {ex.Message}");
                return false;
            }
        }

        private void DetachVm()
        {
            if (_alertToasts != null)
            {
                _alertToasts.CollectionChanged -= OnAlertToastsChanged;
                _alertToasts = null;
            }

            if (_attachedVm == null) return;
            _attachedVm.RequestClose -= OnVmRequestClose;
            _attachedVm.DisplayModeChanged -= OnVmDisplayModeChanged;
            _attachedVm = null;
        }

        private void OnVmRequestClose() => Close();

        private void OnVmDisplayModeChanged(HudDisplayMode mode) => ApplyDisplayMode(mode);

        private void OnAlertToastsChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Add && _attachedVm?.IsTabletMode == true)
            {
                ScrollAlertsToEnd();
            }
        }

        private void ScrollAlertsToEnd()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => AlertScrollViewer?.ScrollToEnd());
        }

        private void ApplyDisplayMode(HudDisplayMode mode)
        {
            var dims = HudLayoutRules.GetDimensions(mode);
            if (dims.AutoHeight)
            {
                Width = dims.Width;
                Height = double.NaN;
                SizeToContent = SizeToContent.Height;
            }
            else
            {
                SizeToContent = SizeToContent.Manual;
                Width = dims.Width;
                Height = dims.Height ?? HudLayoutRules.TabletHeight;
            }

            var virtualArea = new WindowRect(
                SystemParameters.VirtualScreenLeft,
                SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth,
                SystemParameters.VirtualScreenHeight);

            var clamped = HudLayoutRules.ClampAfterResize(Left, Top, mode, virtualArea);
            Left = clamped.Left;
            Top = clamped.Top;

            if (mode == HudDisplayMode.Tablet)
            {
                ScrollAlertsToEnd();
            }
        }

        private void ApplySavedOrDefaultPosition()
        {
            if (WindowPositionStore.Shared.TryGet("hud", out var pos))
            {
                var virtualArea = new WindowRect(
                    SystemParameters.VirtualScreenLeft,
                    SystemParameters.VirtualScreenTop,
                    SystemParameters.VirtualScreenWidth,
                    SystemParameters.VirtualScreenHeight);

                double w = !double.IsNaN(Width) && Width > 0 ? Width : 340;
                double h = !double.IsNaN(Height) && Height > 0 ? Height : 200;

                var clamped = WindowPlacement.ClampToArea(new WindowRect(pos.X, pos.Y, w, h), virtualArea);
                Left = clamped.Left;
                Top = clamped.Top;
            }
            else
            {
                Left = 40;
                Top = 80;
            }
        }

        private void SavePosition()
        {
            WindowPositionStore.Shared.Save("hud", Left, Top);
        }

        private void DebugOverlayWindow_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            DetachVm();
            if (e.NewValue is DebugOverlayViewModel vm)
            {
                _attachedVm = vm;
                vm.RequestClose += OnVmRequestClose;
                vm.DisplayModeChanged += OnVmDisplayModeChanged;
                _alertToasts = vm.AlertOverlayViewModel?.Toasts;
                if (_alertToasts != null)
                {
                    _alertToasts.CollectionChanged += OnAlertToastsChanged;
                }
                ApplyDisplayMode(vm.DisplayMode);
                if (IsOnScreen)
                {
                    vm.SetWindowVisible(true);
                }
            }
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                    SavePosition();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[DebugOverlay] DragMove: {ex.Message}");
                }
            }
        }

        private void MainBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Evitar disparar o arrasto da janela quando o clique vier do mapa tático, faixa de avisos ou botões
            if (e.OriginalSource is DependencyObject dep)
            {
                if (FindVisualParent<FlightMapControl>(dep) != null) return;
                if (FindVisualParent<AlertToastList>(dep) != null) return;
                if (FindVisualParent<ButtonBase>(dep) != null) return;
                if (FindVisualParent<Button>(dep) != null) return;
                if (FindVisualParent<TextBox>(dep) != null) return;
                if (FindVisualParent<Slider>(dep) != null) return;
                if (FindVisualParent<Thumb>(dep) != null) return;
                if (FindVisualParent<ScrollBar>(dep) != null) return;
                if (FindVisualParent<CheckBox>(dep) != null) return;
                if (FindVisualParent<ComboBox>(dep) != null) return;
            }

            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                    SavePosition();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[DebugOverlay] DragMove: {ex.Message}");
                }
            }
        }

        private static T? FindVisualParent<T>(DependencyObject child) where T : DependencyObject
        {
            if (child is T self) return self;
            DependencyObject? parentObj = child is Visual or Visual3D
                ? VisualTreeHelper.GetParent(child)
                : LogicalTreeHelper.GetParent(child);
            if (parentObj == null) return null;
            if (parentObj is T parent) return parent;
            return FindVisualParent<T>(parentObj);
        }
    }
}
