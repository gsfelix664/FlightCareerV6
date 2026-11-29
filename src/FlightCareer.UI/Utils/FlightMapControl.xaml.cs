using GMap.NET;
using GMap.NET.MapProviders;
using GMap.NET.WindowsPresentation;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using FlightCareer.Domain.Entities;
using FlightCareer.Domain.Missions;
using FlightCareer.Domain.Utils;
using FlightCareer.UI.ViewModels;

namespace FlightCareer.UI.Utils
{
    public partial class FlightMapControl : UserControl
    {
        private GMapMarker? _aircraftMarker;
        private GMapMarker? _originMarker;
        private GMapMarker? _destinationMarker;
        private GMapRoute? _destinationRoute;
        private GMapRoute? _recordedFlightRoute;
        private GMapMarker? _originPinMarker;
        private GMapMarker? _destPinMarker;
        private readonly List<GMapRoute> _multiLegRoutes = new List<GMapRoute>();
        private readonly List<GMapMarker> _multiLegMarkers = new List<GMapMarker>();
        private readonly List<GMapMarker> _airportMarkers = new List<GMapMarker>();
        private readonly List<GMapMarker> _missionClusterMarkers = new List<GMapMarker>();
        private PointLatLng? _expandedFanCenter;
        private bool _suppressNextMapClick;
        private IReadOnlyList<MissionPinPlacement> _cachedPlacements = Array.Empty<MissionPinPlacement>();
        private readonly List<INotifyPropertyChanged> _subscribedMissionItems = new List<INotifyPropertyChanged>();
        private bool _rebuildPlacementsPending;
        private MissionDisplayItem? _detailModalMission;
        private readonly List<GMapRoute> _hoverPreviewRoutes = new List<GMapRoute>();
        private readonly List<GMapRoute> _batchMissionRoutes = new List<GMapRoute>();
        private readonly List<GMapMarker> _contractMarkers = new List<GMapMarker>();
        private readonly List<GMapRoute> _contractRoutes = new List<GMapRoute>();
        private readonly List<PointLatLng> _routeFramingPoints = new List<PointLatLng>();
        private readonly List<PointLatLng> _contractFramingPoints = new List<PointLatLng>();

        // Dependency Properties
        public static readonly DependencyProperty RecordedPathProperty = DependencyProperty.Register("RecordedPath", typeof(System.Collections.IEnumerable), typeof(FlightMapControl), new PropertyMetadata(null, OnRecordedPathChanged));
        public static readonly DependencyProperty RouteLegsProperty = DependencyProperty.Register("RouteLegs", typeof(System.Collections.IEnumerable), typeof(FlightMapControl), new PropertyMetadata(null, OnRouteLegsChanged));
        /// <summary>
        /// Contratos a desenhar (áreas, pontos, zonas de salto, faixa de varredura). Aceita uma
        /// <see cref="Mission"/>, um <see cref="MissionDisplayItem"/> ou uma coleção deles; o próprio
        /// controle monta os visuais com <see cref="ContractMarkerBuilder"/> (quadro, briefing e HUD iguais).
        /// </summary>
        public static readonly DependencyProperty ContractMissionsProperty = DependencyProperty.Register(nameof(ContractMissions), typeof(object), typeof(FlightMapControl), new PropertyMetadata(null, OnContractMissionsChanged));
        public static readonly DependencyProperty ShowContractLabelsProperty = DependencyProperty.Register(nameof(ShowContractLabels), typeof(bool), typeof(FlightMapControl), new PropertyMetadata(true, OnShowContractLabelsChanged));
        public static readonly DependencyProperty AircraftLatProperty = DependencyProperty.Register("AircraftLat", typeof(double), typeof(FlightMapControl), new PropertyMetadata(0.0, OnAircraftPosChanged));
        public static readonly DependencyProperty AircraftLonProperty = DependencyProperty.Register("AircraftLon", typeof(double), typeof(FlightMapControl), new PropertyMetadata(0.0, OnAircraftPosChanged));
        public static readonly DependencyProperty OriginLatProperty = DependencyProperty.Register("OriginLat", typeof(double), typeof(FlightMapControl), new PropertyMetadata(0.0, OnOriginChanged));
        public static readonly DependencyProperty OriginLonProperty = DependencyProperty.Register("OriginLon", typeof(double), typeof(FlightMapControl), new PropertyMetadata(0.0, OnOriginChanged));
        public static readonly DependencyProperty DestLatProperty = DependencyProperty.Register("DestLat", typeof(double), typeof(FlightMapControl), new PropertyMetadata(0.0, OnDestinationChanged));
        public static readonly DependencyProperty DestLonProperty = DependencyProperty.Register("DestLon", typeof(double), typeof(FlightMapControl), new PropertyMetadata(0.0, OnDestinationChanged));
        public static readonly DependencyProperty OriginIcaoProperty = DependencyProperty.Register("OriginIcao", typeof(string), typeof(FlightMapControl), new PropertyMetadata(string.Empty, OnIcaoChanged));
        public static readonly DependencyProperty DestIcaoProperty = DependencyProperty.Register("DestIcao", typeof(string), typeof(FlightMapControl), new PropertyMetadata(string.Empty, OnIcaoChanged));
        public static readonly DependencyProperty AirportsProperty = DependencyProperty.Register("Airports", typeof(System.Collections.ObjectModel.ObservableCollection<Airport>), typeof(FlightMapControl), new PropertyMetadata(null, OnAirportsChanged));

        // Propriedades de telemetria em tempo real
        public static readonly DependencyProperty IsOnGroundProperty = DependencyProperty.Register("IsOnGround", typeof(bool), typeof(FlightMapControl), new PropertyMetadata(true, OnTelemetryChanged));
        public static readonly DependencyProperty AircraftHeadingProperty = DependencyProperty.Register("AircraftHeading", typeof(double), typeof(FlightMapControl), new PropertyMetadata(0.0, OnTelemetryChanged));
        public static readonly DependencyProperty AltitudeProperty = DependencyProperty.Register("Altitude", typeof(double), typeof(FlightMapControl), new PropertyMetadata(0.0, OnTelemetryChanged));
        public static readonly DependencyProperty GroundSpeedProperty = DependencyProperty.Register("GroundSpeed", typeof(double), typeof(FlightMapControl), new PropertyMetadata(0.0, OnTelemetryChanged));

        // Propriedades de Clustering e Seleção de Missões pelo Mapa
        public static readonly DependencyProperty MissionsSourceProperty = DependencyProperty.Register(
            nameof(MissionsSource),
            typeof(System.Collections.IEnumerable),
            typeof(FlightMapControl),
            new PropertyMetadata(null, OnMissionsSourceChanged));

        public static readonly DependencyProperty SelectedMissionProperty = DependencyProperty.Register(
            nameof(SelectedMission),
            typeof(object),
            typeof(FlightMapControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSelectedMissionChanged));

        public static readonly DependencyProperty ToggleBatchCommandProperty = DependencyProperty.Register(
            nameof(ToggleBatchCommand),
            typeof(ICommand),
            typeof(FlightMapControl),
            new PropertyMetadata(null));

        public static readonly DependencyProperty OriginWeatherTextProperty = DependencyProperty.Register(
            nameof(OriginWeatherText),
            typeof(string),
            typeof(FlightMapControl),
            new PropertyMetadata(string.Empty, OnOriginWeatherTextChanged));

        public static readonly DependencyProperty AutoFrameOnRouteChangeProperty = DependencyProperty.Register(
            nameof(AutoFrameOnRouteChange),
            typeof(bool),
            typeof(FlightMapControl),
            new PropertyMetadata(true));

        public System.Collections.IEnumerable? RecordedPath { get => (System.Collections.IEnumerable?)GetValue(RecordedPathProperty); set => SetValue(RecordedPathProperty, value); }
        public System.Collections.IEnumerable? RouteLegs { get => (System.Collections.IEnumerable?)GetValue(RouteLegsProperty); set => SetValue(RouteLegsProperty, value); }
        public double AircraftLat { get => (double)GetValue(AircraftLatProperty); set => SetValue(AircraftLatProperty, value); }
        public double AircraftLon { get => (double)GetValue(AircraftLonProperty); set => SetValue(AircraftLonProperty, value); }
        public double OriginLat { get => (double)GetValue(OriginLatProperty); set => SetValue(OriginLatProperty, value); }
        public double OriginLon { get => (double)GetValue(OriginLonProperty); set => SetValue(OriginLonProperty, value); }
        public double DestLat { get => (double)GetValue(DestLatProperty); set => SetValue(DestLatProperty, value); }
        public double DestLon { get => (double)GetValue(DestLonProperty); set => SetValue(DestLonProperty, value); }
        public string OriginIcao { get => (string)GetValue(OriginIcaoProperty); set => SetValue(OriginIcaoProperty, value); }
        public string DestIcao { get => (string)GetValue(DestIcaoProperty); set => SetValue(DestIcaoProperty, value); }
        public System.Collections.ObjectModel.ObservableCollection<Airport> Airports { get => (System.Collections.ObjectModel.ObservableCollection<Airport>)GetValue(AirportsProperty); set => SetValue(AirportsProperty, value); }
        public bool IsOnGround { get => (bool)GetValue(IsOnGroundProperty); set => SetValue(IsOnGroundProperty, value); }
        public double AircraftHeading { get => (double)GetValue(AircraftHeadingProperty); set => SetValue(AircraftHeadingProperty, value); }
        public double Altitude { get => (double)GetValue(AltitudeProperty); set => SetValue(AltitudeProperty, value); }
        public double GroundSpeed { get => (double)GetValue(GroundSpeedProperty); set => SetValue(GroundSpeedProperty, value); }
        public System.Collections.IEnumerable? MissionsSource { get => (System.Collections.IEnumerable?)GetValue(MissionsSourceProperty); set => SetValue(MissionsSourceProperty, value); }
        public object? SelectedMission { get => GetValue(SelectedMissionProperty); set => SetValue(SelectedMissionProperty, value); }
        public ICommand? ToggleBatchCommand { get => (ICommand?)GetValue(ToggleBatchCommandProperty); set => SetValue(ToggleBatchCommandProperty, value); }
        public string OriginWeatherText { get => (string)GetValue(OriginWeatherTextProperty); set => SetValue(OriginWeatherTextProperty, value); }
        public object? ContractMissions { get => GetValue(ContractMissionsProperty); set => SetValue(ContractMissionsProperty, value); }
        public bool ShowContractLabels { get => (bool)GetValue(ShowContractLabelsProperty); set => SetValue(ShowContractLabelsProperty, value); }
        public bool AutoFrameOnRouteChange { get => (bool)GetValue(AutoFrameOnRouteChangeProperty); set => SetValue(AutoFrameOnRouteChangeProperty, value); }

        private const double AircraftAnchorToleranceDeg = 0.05; // ~3 NM
        private ContractMapVisuals _contractVisuals = new();
        private GeoPoint? _lastDrawnOriginAnchor;
        private GeoPoint? _lastDrawnDestAnchor;
        private bool _originAnchoredByAircraft;
        private object? _aircraftAnchorContractMissions;
        private string? _aircraftAnchorOriginIcao;

        public FlightMapControl()
        {
            InitializeComponent();
            InitMap();
        }

        private void InitMap()
        {
            // Configurações de acesso
            GMap.NET.MapProviders.GMapProvider.UserAgent = "FlightCareerV6/1.0 (WPF; Windows; https://github.com/gsfel/FlightCareerV6)";
            GMaps.Instance.Mode = AccessMode.ServerAndCache;

            // Camada Noturna Tática Escura (CartoDB Dark Matter / Esri Canvas)
            MainMap.MapProvider = CartoDbDarkMapProvider.Instance;

            MainMap.Position = new PointLatLng(0, 0);
            MainMap.MinZoom = 2;
            MainMap.MaxZoom = 16;
            MainMap.Zoom = 8;
            MainMap.ShowCenter = false;
            MainMap.CanDragMap = true;
            MainMap.DragButton = MouseButton.Left;
            MainMap.IgnoreMarkerOnMouseWheel = true;

            // Sincronizar clusters de missões ao alterar o nível de zoom
            MainMap.OnMapZoomChanged += MainMap_OnMapZoomChanged;
            // handledEventsToo: o GMap trata o botão esquerdo (arrasto) antes dos handlers comuns
            MainMap.AddHandler(UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler(MainMap_BackgroundMouseDown), true);

            Unloaded += (_, _) => HideAllPopupsImmediate();

            // Criar marcador da aeronave
            _aircraftMarker = new GMapMarker(new PointLatLng(0, 0))
            {
                ZIndex = 200
            };
            MainMap.Markers.Add(_aircraftMarker);
        }

        private void MainMap_OnMapZoomChanged()
        {
            HideAllPopupsImmediate();
            UpdateMissionClusters();
        }

        private void BtnRecenter_Click(object sender, RoutedEventArgs e)
        {
            if (AircraftLat != 0 || AircraftLon != 0)
            {
                MainMap.Position = new PointLatLng(AircraftLat, AircraftLon);
                MainMap.Zoom = 9;
            }
        }

        private void BtnFitSelection_Click(object sender, RoutedEventArgs e)
        {
            FrameSelectedMission();
        }

        private void FrameSelectedMission()
        {
            if (_routeFramingPoints.Count >= 2 || _contractFramingPoints.Count >= 2)
            {
                ApplyCombinedFraming(force: true);
                return;
            }

            if (SelectedMission == null) return;

            var origin = GetActiveOriginPoint();
            var points = new List<PointLatLng>();
            if (origin.HasValue) points.Add(origin.Value);

            var placement = _cachedPlacements.FirstOrDefault(p => ReferenceEquals(p.Key, SelectedMission));
            if (placement != null)
            {
                points.Add(new PointLatLng(placement.Lat, placement.Lon));
            }
            else
            {
                var coords = GetMissionCoords(SelectedMission);
                if (coords.HasValue && (coords.Value.lat != 0 || coords.Value.lon != 0))
                    points.Add(new PointLatLng(coords.Value.lat, coords.Value.lon));
            }

            if (points.Count == 1)
            {
                MainMap.Position = points[0];
                MainMap.Zoom = Math.Max(MainMap.Zoom, 10);
                return;
            }

            if (points.Count >= 2)
            {
                double minLat = points.Min(p => p.Lat);
                double maxLat = points.Max(p => p.Lat);
                double minLon = points.Min(p => p.Lng);
                double maxLon = points.Max(p => p.Lng);
                double latSpan = Math.Max(0.06, maxLat - minLat);
                double lonSpan = Math.Max(0.06, maxLon - minLon);

                var rect = RectLatLng.FromLTRB(
                    minLon - (lonSpan * 0.30),
                    maxLat + (latSpan * 0.30),
                    maxLon + (lonSpan * 0.30),
                    minLat - (latSpan * 0.30)
                );
                MainMap.SetZoomToFitRect(rect);
            }
        }

        #region Callbacks de Propriedades de Dependência

        private static void OnAircraftPosChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is FlightMapControl map)
            {
                map.UpdateAircraftPosition();
                map.RefreshContractAnchors();
            }
        }

        private static void OnTelemetryChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is FlightMapControl map)
            {
                map.UpdateAircraftPosition();
            }
        }

        private static void OnIcaoChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is FlightMapControl map)
            {
                map.UpdateAircraftPosition();
                map.UpdateDestinationRoute();
                map.RefreshContractAnchors();
            }
        }

        private static void OnOriginChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is FlightMapControl map)
            {
                map.UpdateDestinationRoute();
                map.RefreshContractAnchors();
            }
        }

        private static void OnDestinationChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is FlightMapControl map)
            {
                if (map.RouteLegs != null && map.RouteLegs.OfType<object>().Any())
                {
                    map.UpdateMultiLegRoute();
                }
                else
                {
                    map.UpdateDestinationRoute();
                }
                map.RefreshContractAnchors();
            }
        }

        private static void OnRouteLegsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is FlightMapControl map)
            {
                if (e.OldValue is System.Collections.Specialized.INotifyCollectionChanged oldColl)
                    oldColl.CollectionChanged -= map.RouteLegs_CollectionChanged;

                if (e.NewValue is System.Collections.Specialized.INotifyCollectionChanged newColl)
                    newColl.CollectionChanged += map.RouteLegs_CollectionChanged;

                map.UpdateMultiLegRoute();
            }
        }

        private void RouteLegs_CollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            UpdateMultiLegRoute();
        }

        private static void OnContractMissionsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is FlightMapControl map)
            {
                if (e.OldValue is System.Collections.Specialized.INotifyCollectionChanged oldColl)
                    oldColl.CollectionChanged -= map.ContractMissions_CollectionChanged;

                if (e.NewValue is System.Collections.Specialized.INotifyCollectionChanged newColl)
                    newColl.CollectionChanged += map.ContractMissions_CollectionChanged;

                map.RebuildContractVisuals();
            }
        }

        private static void OnShowContractLabelsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is FlightMapControl map)
            {
                map.UpdateContractVisuals();
            }
        }

        private void ContractMissions_CollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            RebuildContractVisuals();
        }

        private void RebuildContractVisuals()
        {
            var orig = ResolveAirport(OriginIcao);
            var dest = ResolveAirport(DestIcao);

            _lastDrawnOriginAnchor = orig;
            _lastDrawnDestAnchor = dest;
            _aircraftAnchorContractMissions = ContractMissions;
            _aircraftAnchorOriginIcao = OriginIcao;
            _originAnchoredByAircraft = (OriginLat == 0 && OriginLon == 0 && orig != null);

            _contractVisuals = ContractMarkerBuilder.Build(ExtractMissions(ContractMissions), ResolveAirport);
            UpdateContractVisuals();
        }

        private GeoPoint? ResolveAirport(string icao)
        {
            if (string.IsNullOrWhiteSpace(icao)) return null;

            if (string.Equals(icao, OriginIcao, StringComparison.OrdinalIgnoreCase))
            {
                if (OriginLat != 0 || OriginLon != 0)
                {
                    return new GeoPoint(OriginLat, OriginLon);
                }

                var cached = _originAnchoredByAircraft &&
                    ReferenceEquals(ContractMissions, _aircraftAnchorContractMissions) &&
                    string.Equals(OriginIcao, _aircraftAnchorOriginIcao, StringComparison.OrdinalIgnoreCase)
                        ? _lastDrawnOriginAnchor
                        : null;

                // Nunca ancorar a origem num avião em voo: fica a última posição em solo
                if (!IsOnGround || (AircraftLat == 0 && AircraftLon == 0)) return cached;

                // Táxi não redesenha o mapa; salto grande (troca de aeroporto, lat antes de lon) atualiza
                if (cached != null &&
                    Math.Abs(cached.Lat - AircraftLat) < AircraftAnchorToleranceDeg &&
                    Math.Abs(cached.Lon - AircraftLon) < AircraftAnchorToleranceDeg)
                {
                    return cached;
                }

                return new GeoPoint(AircraftLat, AircraftLon);
            }

            if (string.Equals(icao, DestIcao, StringComparison.OrdinalIgnoreCase))
            {
                if (DestLat != 0 || DestLon != 0)
                {
                    return new GeoPoint(DestLat, DestLon);
                }
                return null;
            }

            return null;
        }

        private void RefreshContractAnchors()
        {
            // Sem contrato não há linha a redesenhar (e o reenquadramento atrapalharia a rota)
            if (!ExtractMissions(ContractMissions).Any()) return;

            var currentOrigin = ResolveAirport(OriginIcao);
            var currentDest = ResolveAirport(DestIcao);

            bool originChanged = !AreAnchorsEqual(_lastDrawnOriginAnchor, currentOrigin);
            bool destChanged = !AreAnchorsEqual(_lastDrawnDestAnchor, currentDest);

            if (originChanged || destChanged)
            {
                RebuildContractVisuals();
            }
        }

        private static bool AreAnchorsEqual(GeoPoint? a, GeoPoint? b)
        {
            if (a == null && b == null) return true;
            if (a == null || b == null) return false;
            return Math.Abs(a.Lat - b.Lat) < 1e-7 && Math.Abs(a.Lon - b.Lon) < 1e-7;
        }

        private static IEnumerable<Mission> ExtractMissions(object? source)
        {
            switch (source)
            {
                case null: yield break;
                case Mission m: yield return m; yield break;
                case MissionDisplayItem item: yield return item.Mission; yield break;
                case System.Collections.IEnumerable list:
                    foreach (var o in list)
                    {
                        if (o is Mission lm) yield return lm;
                        else if (o is MissionDisplayItem li) yield return li.Mission;
                    }
                    yield break;
            }
        }

        private static List<PointLatLng> GenerateCirclePoints(double centerLat, double centerLon, double radiusNm, int segments = 36)
        {
            var points = new List<PointLatLng>(segments + 1);
            double latRad = centerLat * Math.PI / 180.0;
            double lonRad = centerLon * Math.PI / 180.0;
            double dR = radiusNm / 3440.065;

            for (int i = 0; i <= segments; i++)
            {
                double bearing = (i * 360.0 / segments) * Math.PI / 180.0;
                double pLat = Math.Asin(Math.Sin(latRad) * Math.Cos(dR) + Math.Cos(latRad) * Math.Sin(dR) * Math.Cos(bearing));
                double pLon = lonRad + Math.Atan2(Math.Sin(bearing) * Math.Sin(dR) * Math.Cos(latRad), Math.Cos(dR) - Math.Sin(latRad) * Math.Sin(pLat));
                points.Add(new PointLatLng(pLat * 180.0 / Math.PI, pLon * 180.0 / Math.PI));
            }
            return points;
        }

        private void UpdateContractVisuals()
        {
            foreach (var m in _contractMarkers) MainMap.Markers.Remove(m);
            _contractMarkers.Clear();
            foreach (var r in _contractRoutes) MainMap.Markers.Remove(r);
            _contractRoutes.Clear();
            _contractFramingPoints.Clear();

            var surveyArea = _contractVisuals.SurveyArea;
            // Sem contrato desenhado, o enquadramento fica com a rota (não muda o zoom)
            if (_contractVisuals.Markers.Count == 0 && surveyArea == null && _contractVisuals.Routes.Count == 0)
            {
                ApplyCombinedFraming();
                return;
            }

            if (OriginLat != 0 && OriginLon != 0)
            {
                _contractFramingPoints.Add(new PointLatLng(OriginLat, OriginLon));
            }
            else if (AircraftLat != 0 && AircraftLon != 0)
            {
                // Quadro de missões: a origem chega como posição da aeronave
                _contractFramingPoints.Add(new PointLatLng(AircraftLat, AircraftLon));
            }

            if (DestLat != 0 && DestLon != 0)
            {
                _contractFramingPoints.Add(new PointLatLng(DestLat, DestLon));
            }

            {
                foreach (var marker in _contractVisuals.Markers)
                {
                    {
                        var pos = new PointLatLng(marker.Lat, marker.Lon);
                        _contractFramingPoints.Add(pos);

                        switch (marker.Kind)
                        {
                            case ContractMarkerKind.Point:
                            {
                                var gMarker = CreateContractMarker(pos, marker.Label, "#FFD600", 120);
                                _contractMarkers.Add(gMarker);
                                MainMap.Markers.Add(gMarker);
                                break;
                            }

                            case ContractMarkerKind.Area:
                            {
                                double r = Math.Max(0.5, marker.RadiusNm);
                                var circlePts = GenerateCirclePoints(marker.Lat, marker.Lon, r);
                                _contractFramingPoints.AddRange(circlePts);

                                var circleRoute = new GMapRoute(circlePts)
                                {
                                    ZIndex = 95,
                                    Shape = new Path
                                    {
                                        Stroke = (Brush)new BrushConverter().ConvertFromString("#FFD600")!,
                                        StrokeThickness = 1.5,
                                        StrokeDashArray = new DoubleCollection { 4, 3 },
                                        Opacity = 0.9
                                    }
                                };
                                _contractRoutes.Add(circleRoute);
                                MainMap.Markers.Add(circleRoute);

                                var gMarker = CreateContractMarker(pos, marker.Label, "#FFD600", 120);
                                _contractMarkers.Add(gMarker);
                                MainMap.Markers.Add(gMarker);
                                break;
                            }

                            case ContractMarkerKind.DropZone:
                            {
                                double r = Math.Max(0.5, marker.RadiusNm);
                                var dzPts = GenerateCirclePoints(marker.Lat, marker.Lon, r);
                                _contractFramingPoints.AddRange(dzPts);

                                var dzRoute = new GMapRoute(dzPts)
                                {
                                    ZIndex = 95,
                                    Shape = new Path
                                    {
                                        Stroke = (Brush)new BrushConverter().ConvertFromString("#FF9100")!,
                                        StrokeThickness = 2.0,
                                        Opacity = 0.95
                                    }
                                };
                                _contractRoutes.Add(dzRoute);
                                MainMap.Markers.Add(dzRoute);

                                var gMarker = CreateContractMarker(pos, marker.Label, "#FF9100", 120);
                                _contractMarkers.Add(gMarker);
                                MainMap.Markers.Add(gMarker);
                                break;
                            }

                            case ContractMarkerKind.Stop:
                            {
                                var gMarker = CreateContractMarker(pos, marker.Label, "#B388FF", 121);
                                _contractMarkers.Add(gMarker);
                                MainMap.Markers.Add(gMarker);
                                break;
                            }
                        }
                    }
                }
            }

            if (surveyArea != null)
            {
                if (surveyArea.Corners != null && surveyArea.Corners.Count >= 3)
                {
                    var rectPts = surveyArea.Corners.Select(c => new PointLatLng(c.Lat, c.Lon)).ToList();
                    rectPts.Add(rectPts[0]); // close loop
                    _contractFramingPoints.AddRange(rectPts);

                    var surveyRect = new GMapRoute(rectPts)
                    {
                        ZIndex = 96,
                        Shape = new Path
                        {
                            Stroke = (Brush)new BrushConverter().ConvertFromString("#00E5FF")!,
                            StrokeThickness = 1.8,
                            Opacity = 0.95
                        }
                    };
                    _contractRoutes.Add(surveyRect);
                    MainMap.Markers.Add(surveyRect);
                }

                if (surveyArea.Legs != null)
                {
                    foreach (var leg in surveyArea.Legs)
                    {
                        if (leg == null || leg.Count < 2) continue;
                        var legPts = new List<PointLatLng>
                        {
                            new PointLatLng(leg[0].Lat, leg[0].Lon),
                            new PointLatLng(leg[1].Lat, leg[1].Lon)
                        };
                        _contractFramingPoints.AddRange(legPts);

                        var legRoute = new GMapRoute(legPts)
                        {
                            ZIndex = 94,
                            Shape = new Path
                            {
                                Stroke = (Brush)new BrushConverter().ConvertFromString("#8000E5FF")!,
                                StrokeThickness = 1.0,
                                StrokeDashArray = new DoubleCollection { 2, 2 }
                            }
                        };
                        _contractRoutes.Add(legRoute);
                        MainMap.Markers.Add(legRoute);
                    }
                }
            }

            if (_contractVisuals.Routes.Count > 0)
            {
                foreach (var route in _contractVisuals.Routes)
                {
                    if (route.Points == null || route.Points.Count < 2) continue;

                    var routePoints = new List<PointLatLng>();
                    for (int i = 0; i < route.Points.Count - 1; i++)
                    {
                        var pStart = new PointLatLng(route.Points[i].Lat, route.Points[i].Lon);
                        var pEnd = new PointLatLng(route.Points[i + 1].Lat, route.Points[i + 1].Lon);
                        var arc = GenerateGreatCircleArc(pStart, pEnd, 15);
                        if (routePoints.Count > 0 && arc.Count > 0)
                        {
                            routePoints.AddRange(arc.Skip(1));
                        }
                        else
                        {
                            routePoints.AddRange(arc);
                        }
                    }

                    if (routePoints.Count >= 2)
                    {
                        _contractFramingPoints.AddRange(routePoints);

                        var gRoute = new GMapRoute(routePoints)
                        {
                            ZIndex = 90,
                            Shape = new Path
                            {
                                Stroke = (Brush)new BrushConverter().ConvertFromString("#B388FF")!,
                                StrokeThickness = 1.8,
                                StrokeDashArray = new DoubleCollection { 2, 2 },
                                Opacity = 0.9
                            }
                        };
                        _contractRoutes.Add(gRoute);
                        MainMap.Markers.Add(gRoute);
                    }
                }
            }

            ApplyCombinedFraming();
        }

        private static void OnAirportsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is FlightMapControl map)
            {
                if (e.OldValue is System.Collections.Specialized.INotifyCollectionChanged oldColl)
                    oldColl.CollectionChanged -= map.Airports_CollectionChanged;

                if (e.NewValue is System.Collections.Specialized.INotifyCollectionChanged newColl)
                    newColl.CollectionChanged += map.Airports_CollectionChanged;

                map.UpdateAirportMarkers();
            }
        }

        private void Airports_CollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            UpdateAirportMarkers();
        }

        private static void OnMissionsSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is FlightMapControl map)
            {
                if (e.OldValue is System.Collections.Specialized.INotifyCollectionChanged oldColl)
                    oldColl.CollectionChanged -= map.Missions_CollectionChanged;

                if (e.NewValue is System.Collections.Specialized.INotifyCollectionChanged newColl)
                    newColl.CollectionChanged += map.Missions_CollectionChanged;

                var boardUiVisibility = e.NewValue != null ? Visibility.Visible : Visibility.Collapsed;
                if (map.BtnFitSelection != null)
                    map.BtnFitSelection.Visibility = boardUiVisibility;
                if (map.MissionLegendBorder != null)
                    map.MissionLegendBorder.Visibility = boardUiVisibility;

                map._expandedFanCenter = null;
                map.HideAllPopupsImmediate();
                map.RebuildMissionPlacements();
            }
        }

        private void Missions_CollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            // Agrupa alterações consecutivas num único rebuild sem fechar o leque se o grupo continuar existindo
            HideAllPopupsImmediate();
            if (_rebuildPlacementsPending) return;
            _rebuildPlacementsPending = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
            {
                _rebuildPlacementsPending = false;
                RebuildMissionPlacements();
            }));
        }

        private static void OnSelectedMissionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is FlightMapControl map)
            {
                if (e.NewValue != null)
                {
                    var coords = GetMissionCoords(e.NewValue);
                    if (coords.HasValue && (coords.Value.lat != 0 || coords.Value.lon != 0))
                    {
                        map.DestLat = coords.Value.lat;
                        map.DestLon = coords.Value.lon;
                        map.DestIcao = coords.Value.icao;
                        map.UpdateDestinationRoute();
                        // A rota acabou de reenquadrar: volta a incluir a área/pontos do contrato
                        map.UpdateContractVisuals();
                    }
                }

                if (map.MissionsSource != null)
                {
                    map.UpdateMissionClusters();
                    map.RefreshOpenDetailModal();
                }
            }
        }

        private static void OnOriginWeatherTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is FlightMapControl map)
            {
                map.RefreshOpenDetailModal();
            }
        }

        #endregion

        #region Renderização Tática de Aeronave & Rotas

        /// <summary>
        /// Atualiza a posição da aeronave com visual limpo de cockpit:
        /// Apenas o aviãozinho vetorial girando no heading (em voo) e o radar ping de rampa (em solo).
        /// Zero caixas de texto flutuantes.
        /// </summary>
        private void UpdateAircraftPosition()
        {
            if (_aircraftMarker != null)
            {
                var pos = new PointLatLng(AircraftLat, AircraftLon);
                _aircraftMarker.Position = pos;

                if (IsOnGround)
                {
                    // === MODO SOLO (ON GROUND) ===
                    // Apenas círculo tático de rampa com radar ping
                    var groundIcon = new Grid
                    {
                        Width = 18,
                        Height = 18,
                        ToolTip = $"AERONAVE EM SOLO • {OriginIcao}\nPosição: {AircraftLat:F4}, {AircraftLon:F4}"
                    };
                    groundIcon.Children.Add(new Ellipse
                    {
                        Width = 18,
                        Height = 18,
                        Fill = (Brush)new BrushConverter().ConvertFromString("#33FFB300")!,
                        Stroke = (Brush)new BrushConverter().ConvertFromString("#FFB300")!,
                        StrokeThickness = 1.5
                    });
                    groundIcon.Children.Add(new Ellipse
                    {
                        Width = 8,
                        Height = 8,
                        Fill = (Brush)new BrushConverter().ConvertFromString("#00E676")!,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    });

                    _aircraftMarker.ZIndex = 200;
                    _aircraftMarker.Shape = groundIcon;
                }
                else
                {
                    // === MODO EM VOO (AIRBORNE) ===
                    // APENAS a silhueta vetorial da aeronave ciano com rotação de proa em tempo real
                    var planeGrid = new Grid
                    {
                        Width = 28,
                        Height = 28,
                        ToolTip = $"EM VOO | ALT: {Altitude:N0} ft | GS: {GroundSpeed:N0} kt | HDG: {AircraftHeading:N0}°"
                    };

                    var planeGeom = System.Windows.Media.Geometry.Parse("M 12,2 L 15,9 L 25,13 L 25,15 L 15,14 L 14,21 L 18,23 L 18,25 L 12,24 L 6,25 L 6,23 L 10,21 L 9,14 L -1,15 L -1,13 L 9,9 Z");
                    var planePath = new Path
                    {
                        Data = planeGeom,
                        Fill = (Brush)new BrushConverter().ConvertFromString("#00E5FF")!, // Ciano Aviônica
                        Stroke = (Brush)new BrushConverter().ConvertFromString("#0B0F14")!,
                        StrokeThickness = 1.5,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        RenderTransformOrigin = new Point(0.5, 0.5),
                        RenderTransform = new RotateTransform(AircraftHeading)
                    };
                    planeGrid.Children.Add(planePath);

                    _aircraftMarker.ZIndex = 200;
                    _aircraftMarker.Shape = planeGrid;
                }

                // Centraliza o mapa se estiver no início
                if (MainMap.Position.Lat == 0 && MainMap.Position.Lng == 0 && (pos.Lat != 0 || pos.Lng != 0))
                {
                    MainMap.Position = pos;
                }
            }
        }

        /// <summary>
        /// Desenha a rota até o destino selecionado utilizando um arco geodésico curvo (Great-Circle)
        /// com 20 pontos intermediários interpolados esfericamente e marcador circular sutil.
        /// </summary>
        private void UpdateDestinationRoute()
        {
            if (_originMarker != null) MainMap.Markers.Remove(_originMarker);
            if (_destinationMarker != null) MainMap.Markers.Remove(_destinationMarker);
            if (_destinationRoute != null) MainMap.Markers.Remove(_destinationRoute);

            bool hasRouteLegs = RouteLegs != null && RouteLegs.OfType<object>().Any();
            if (!hasRouteLegs)
            {
                _routeFramingPoints.Clear();
            }

            // 1. Marcador circular sutil no ponto de partida (mesmo estilo do destino, ciano neon com tooltip ICAO)
            if (OriginLat != 0 || OriginLon != 0)
            {
                var pOrigin = new PointLatLng(OriginLat, OriginLon);
                if (!hasRouteLegs)
                {
                    _routeFramingPoints.Add(pOrigin);
                }

                var originCircle = new Ellipse
                {
                    Width = 9,
                    Height = 9,
                    Fill = (Brush)new BrushConverter().ConvertFromString("#00E5FF")!, // Ciano Aviônica
                    Stroke = (Brush)new BrushConverter().ConvertFromString("#0B0F14")!,
                    StrokeThickness = 1.5,
                    ToolTip = !string.IsNullOrWhiteSpace(OriginIcao) ? $"ORIGEM: {OriginIcao}" : "ORIGEM"
                };

                _originMarker = new GMapMarker(pOrigin)
                {
                    ZIndex = 110,
                    Shape = originCircle,
                    Offset = new Point(-4.5, -4.5)
                };
                MainMap.Markers.Add(_originMarker);
            }

            if (DestLat == 0 && DestLon == 0)
            {
                if (_contractFramingPoints.Count > 0)
                {
                    ApplyCombinedFraming();
                }
                return;
            }

            var pStart = (OriginLat != 0 || OriginLon != 0)
                ? new PointLatLng(OriginLat, OriginLon)
                : new PointLatLng(AircraftLat, AircraftLon);
            var pEnd = new PointLatLng(DestLat, DestLon);

            if (!hasRouteLegs)
            {
                _routeFramingPoints.Add(pEnd);
            }

            // 2. Gerar arco geodésico curvo (Great-Circle) com 20 pontos intermediários quando há origem válida
            if (pStart.Lat != 0 || pStart.Lng != 0)
            {
                var points = GenerateGreatCircleArc(pStart, pEnd, 20);
                if (!hasRouteLegs)
                {
                    _routeFramingPoints.AddRange(points);
                }

                _destinationRoute = new GMapRoute(points)
                {
                    Shape = new Path
                    {
                        Stroke = (Brush)new BrushConverter().ConvertFromString("#00E5FF")!, // Ciano Aviônica
                        StrokeThickness = 3,
                        StrokeDashArray = new DoubleCollection { 3, 2 },
                        Opacity = 0.95
                    }
                };
                MainMap.Markers.Add(_destinationRoute);
            }

            // 3. Marcador circular sutil no destino
            var destCircle = new Ellipse
            {
                Width = 9,
                Height = 9,
                Fill = (Brush)new BrushConverter().ConvertFromString("#00E676")!, // Verde Lucro / VFR
                Stroke = (Brush)new BrushConverter().ConvertFromString("#0B0F14")!,
                StrokeThickness = 1.5,
                ToolTip = $"DESTINO: {DestIcao}"
            };

            _destinationMarker = new GMapMarker(pEnd)
            {
                ZIndex = 110,
                Shape = destCircle,
                Offset = new Point(-4.5, -4.5)
            };
            MainMap.Markers.Add(_destinationMarker);

            // 4. Transição e enquadramento suave (fly-to / pan-zoom) apenas quando habilitado
            if (_contractFramingPoints.Count > 0)
            {
                ApplyCombinedFraming();
            }
            else if (AutoFrameOnRouteChange && _routeFramingPoints.Count >= 2)
            {
                double minLat = _routeFramingPoints.Min(p => p.Lat);
                double maxLat = _routeFramingPoints.Max(p => p.Lat);
                double minLon = _routeFramingPoints.Min(p => p.Lng);
                double maxLon = _routeFramingPoints.Max(p => p.Lng);

                double latSpan = Math.Max(0.08, maxLat - minLat);
                double lonSpan = Math.Max(0.08, maxLon - minLon);

                var rect = RectLatLng.FromLTRB(
                    minLon - (lonSpan * 0.35),
                    maxLat + (latSpan * 0.35),
                    maxLon + (lonSpan * 0.35),
                    minLat - (latSpan * 0.35)
                );

                MainMap.SetZoomToFitRect(rect);
            }
        }

        private void ClearMultiLegVisuals()
        {
            foreach (var r in _multiLegRoutes) MainMap.Markers.Remove(r);
            _multiLegRoutes.Clear();
            foreach (var m in _multiLegMarkers) MainMap.Markers.Remove(m);
            _multiLegMarkers.Clear();
        }

        private GMapMarker CreateRoutePointCircle(PointLatLng pos, string hexColor, string tooltip)
        {
            var circle = new Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = (Brush)new BrushConverter().ConvertFromString(hexColor)!,
                Stroke = (Brush)new BrushConverter().ConvertFromString("#0B0F14")!,
                StrokeThickness = 1.5,
                ToolTip = tooltip
            };

            return new GMapMarker(pos)
            {
                ZIndex = 120,
                Shape = circle
            };
        }

        public void UpdateMultiLegRoute()
        {
            _routeFramingPoints.Clear();
            ClearMultiLegVisuals();

            if (RouteLegs == null)
            {
                UpdateDestinationRoute();
                ApplyCombinedFraming();
                return;
            }

            var legs = RouteLegs.OfType<ViewModels.FlightLegModel>().ToList();
            if (!legs.Any())
            {
                UpdateDestinationRoute();
                ApplyCombinedFraming();
                return;
            }

            // Ocultar rota simples de destino único se estiver em modo multi-pernas
            if (_destinationRoute != null) MainMap.Markers.Remove(_destinationRoute);
            if (_destinationMarker != null) MainMap.Markers.Remove(_destinationMarker);
            if (_originMarker != null) MainMap.Markers.Remove(_originMarker);

            if (AircraftLat != 0 && AircraftLon != 0)
            {
                _routeFramingPoints.Add(new PointLatLng(AircraftLat, AircraftLon));
            }

            var plottedIcaos = new HashSet<string>();

            for (int i = 0; i < legs.Count; i++)
            {
                var leg = legs[i];
                bool isFirstLeg = (i == 0);
                bool isLastLeg = (i == legs.Count - 1);

                // 1. Circuito de Tráfego / Toque e Arremetida (TGL)
                if (leg.IsTglOrLocal)
                {
                    double lat0 = leg.OriginLat != 0 ? leg.OriginLat : AircraftLat;
                    double lon0 = leg.OriginLon != 0 ? leg.OriginLon : AircraftLon;

                    if (lat0 == 0 && lon0 == 0) continue;

                    double dLat = 0.018; // ~1.1 NM
                    double dLon = 0.024; // ~1.2 NM

                    var pRwy = new PointLatLng(lat0, lon0);
                    var pUpwind = new PointLatLng(lat0 - dLat, lon0);
                    var pCrosswind = new PointLatLng(lat0 - dLat, lon0 + dLon);
                    var pDownwind = new PointLatLng(lat0 + dLat, lon0 + dLon);
                    var pBase = new PointLatLng(lat0 + dLat, lon0);

                    var circuitPoints = new List<PointLatLng> { pRwy, pUpwind, pCrosswind, pDownwind, pBase, pRwy };
                    _routeFramingPoints.AddRange(circuitPoints);

                    var tglRoute = new GMapRoute(circuitPoints)
                    {
                        Shape = new Path
                        {
                            Stroke = (Brush)new BrushConverter().ConvertFromString("#FFB300")!, // Âmbar para Instrução/TGL
                            StrokeThickness = 2.8,
                            StrokeDashArray = new DoubleCollection { 3, 2 },
                            Opacity = 0.95
                        }
                    };
                    _multiLegRoutes.Add(tglRoute);
                    MainMap.Markers.Add(tglRoute);

                    var tglMarker = CreateRoutePointCircle(
                        new PointLatLng(lat0 + (dLat * 0.4), lon0 + dLon),
                        "#FFB300",
                        $"CIRCUITO DE TRÁFEGO • {leg.OriginICAO} (TGL) • {leg.DistanceNM:N0} NM");
                    _multiLegMarkers.Add(tglMarker);
                    MainMap.Markers.Add(tglMarker);

                    plottedIcaos.Add(leg.OriginICAO);
                }
                else if (leg.OriginICAO == leg.DestinationICAO)
                {
                    // Perna com origem = destino e !IsTglOrLocal (local): só o marcador de partida ("BASE: {icao}") se ainda não plotado, e o ponto entra no enquadramento; sem circuito.
                    double lat0 = leg.OriginLat != 0 ? leg.OriginLat : AircraftLat;
                    double lon0 = leg.OriginLon != 0 ? leg.OriginLon : AircraftLon;

                    if (lat0 != 0 || lon0 != 0)
                    {
                        var pBase = new PointLatLng(lat0, lon0);
                        _routeFramingPoints.Add(pBase);

                        if (!plottedIcaos.Contains(leg.OriginICAO))
                        {
                            var baseCircle = CreateRoutePointCircle(pBase, "#00E676", $"BASE: {leg.OriginICAO}");
                            _multiLegMarkers.Add(baseCircle);
                            MainMap.Markers.Add(baseCircle);
                            plottedIcaos.Add(leg.OriginICAO);
                        }
                    }
                }
                else
                {
                    // 2. Perna de Navegação entre Aeródromos Distintos com Arco Geodésico Curvo
                    var pStart = new PointLatLng(leg.OriginLat, leg.OriginLon);
                    var pEnd = new PointLatLng(leg.DestLat, leg.DestLon);

                    if (pStart.Lat == 0 && pStart.Lng == 0 && AircraftLat != 0)
                        pStart = new PointLatLng(AircraftLat, AircraftLon);

                    if (pEnd.Lat == 0 && pEnd.Lng == 0) continue;

                    var arcPoints = GenerateGreatCircleArc(pStart, pEnd, 15);
                    _routeFramingPoints.AddRange(arcPoints);

                    var legRoute = new GMapRoute(arcPoints)
                    {
                        Shape = new Path
                        {
                            Stroke = (Brush)new BrushConverter().ConvertFromString("#00E5FF")!, // Ciano Aviônica
                            StrokeThickness = 3,
                            StrokeDashArray = new DoubleCollection { 4, 2 },
                            Opacity = 0.95
                        }
                    };
                    _multiLegRoutes.Add(legRoute);
                    MainMap.Markers.Add(legRoute);

                    if (isFirstLeg && !plottedIcaos.Contains(leg.OriginICAO))
                    {
                        var originCircle = CreateRoutePointCircle(pStart, "#00E676", $"PARTIDA: {leg.OriginICAO}");
                        _multiLegMarkers.Add(originCircle);
                        MainMap.Markers.Add(originCircle);
                        plottedIcaos.Add(leg.OriginICAO);
                    }

                    string pinColor = isLastLeg ? "#00E676" : "#00E5FF";
                    string pinTooltip = isLastLeg 
                        ? $"DESTINO FINAL: {leg.DestinationICAO} ({leg.DistanceNM:N0} NM)"
                        : $"ESCALA / DESTINO: {leg.DestinationICAO} ({leg.DistanceNM:N0} NM)";

                    var destCircle = CreateRoutePointCircle(pEnd, pinColor, pinTooltip);
                    _multiLegMarkers.Add(destCircle);
                    MainMap.Markers.Add(destCircle);
                    plottedIcaos.Add(leg.DestinationICAO);
                }
            }

            ApplyCombinedFraming();
        }

        private void ApplyCombinedFraming(bool force = false)
        {
            if (!AutoFrameOnRouteChange && !force) return;

            try
            {
                var allPoints = new List<PointLatLng>(_routeFramingPoints.Count + _contractFramingPoints.Count);
                allPoints.AddRange(_routeFramingPoints);
                allPoints.AddRange(_contractFramingPoints);

                if (allPoints.Count < 2) return;

                double minLat = allPoints.Min(p => p.Lat);
                double maxLat = allPoints.Max(p => p.Lat);
                double minLon = allPoints.Min(p => p.Lng);
                double maxLon = allPoints.Max(p => p.Lng);

                double latSpan = Math.Max(0.06, maxLat - minLat);
                double lonSpan = Math.Max(0.06, maxLon - minLon);

                var rect = RectLatLng.FromLTRB(
                    minLon - (lonSpan * 0.30),
                    maxLat + (latSpan * 0.30),
                    maxLon + (lonSpan * 0.30),
                    minLat - (latSpan * 0.30)
                );

                MainMap.SetZoomToFitRect(rect);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FlightMapControl] Erro ao enquadrar mapa: {ex.Message}");
            }
        }

        #endregion

        #region Clustering Dinâmico de Missões no Mapa

        private PointLatLng? GetActiveOriginPoint()
        {
            if (OriginLat != 0 || OriginLon != 0)
                return new PointLatLng(OriginLat, OriginLon);
            if (AircraftLat != 0 || AircraftLon != 0)
                return new PointLatLng(AircraftLat, AircraftLon);
            return null;
        }

        private void RebuildMissionPlacements()
        {
            foreach (var sub in _subscribedMissionItems)
            {
                sub.PropertyChanged -= MissionItem_PropertyChanged;
            }
            _subscribedMissionItems.Clear();

            if (MissionsSource == null)
            {
                _cachedPlacements = Array.Empty<MissionPinPlacement>();
                UpdateMissionClusters();
                UpdateBatchRoutes();
                return;
            }

            var inputs = new List<MissionPinInput>();
            foreach (var item in MissionsSource)
            {
                if (item == null) continue;

                if (item is INotifyPropertyChanged npc)
                {
                    npc.PropertyChanged += MissionItem_PropertyChanged;
                    _subscribedMissionItems.Add(npc);
                }

                if (item is MissionDisplayItem mdi)
                {
                    inputs.Add(new MissionPinInput(mdi, mdi.Mission, mdi.DestLat, mdi.DestLon));
                }
            }

            _cachedPlacements = MissionPinLayout.Place(inputs);
            UpdateMissionClusters();
            UpdateBatchRoutes();
        }

        private void MissionItem_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MissionDisplayItem.IsSelectedForBatch))
            {
                UpdateMissionClusters();
                UpdateBatchRoutes();
                RefreshOpenDetailModal();
                return;
            }

            if ((e.PropertyName == nameof(MissionDisplayItem.WeatherCategory) ||
                 e.PropertyName == nameof(MissionDisplayItem.DestWindDisplay)) &&
                ReferenceEquals(_detailModalMission, sender))
            {
                RefreshOpenDetailModal();
            }
        }

        private void UpdateMissionClusters()
        {
            foreach (var m in _missionClusterMarkers)
            {
                MainMap.Markers.Remove(m);
            }
            _missionClusterMarkers.Clear();

            if (_cachedPlacements.Count == 0)
            {
                _expandedFanCenter = null;
                return;
            }

            var screenPins = new List<ScreenPin>(_cachedPlacements.Count);
            for (int i = 0; i < _cachedPlacements.Count; i++)
            {
                var p = _cachedPlacements[i];
                var pt = MainMap.FromLatLngToLocal(new PointLatLng(p.Lat, p.Lon));
                screenPins.Add(new ScreenPin(i, pt.X, pt.Y));
            }

            var clusters = MissionPinLayout.Cluster(screenPins, 45.0);
            var brushConv = new BrushConverter();
            bool fanRendered = false;

            foreach (var cluster in clusters)
            {
                var members = new List<MissionPinPlacement>(cluster.Members.Count);
                foreach (int idx in cluster.Members)
                {
                    members.Add(_cachedPlacements[idx]);
                }

                var center = new PointLatLng(
                    members.Average(m => m.Lat),
                    members.Average(m => m.Lon));

                if (members.Count > 1 && _expandedFanCenter.HasValue &&
                    Math.Abs(center.Lat - _expandedFanCenter.Value.Lat) < 1e-4 &&
                    Math.Abs(center.Lng - _expandedFanCenter.Value.Lng) < 1e-4)
                {
                    RenderMissionFan(center, members);
                    fanRendered = true;
                    continue;
                }

                if (members.Count > 1)
                {
                    bool samePoint = members.All(m =>
                        Math.Abs(m.Lat - members[0].Lat) < 1e-4 &&
                        Math.Abs(m.Lon - members[0].Lon) < 1e-4);

                    var memberIcaos = members
                        .Select(m => (m.Key as MissionDisplayItem)?.DestinationICAO ?? GetMissionCoords(m.Key)?.icao ?? string.Empty)
                        .Where(s => !string.IsNullOrWhiteSpace(s))
                        .Select(s => s.Trim().ToUpperInvariant())
                        .Distinct()
                        .ToList();

                    FrameworkElement clusterShape;
                    Point clusterOffset;

                    if (samePoint && memberIcaos.Count == 1)
                    {
                        // Marcador limpo de aeródromo estilo protótipo: quadrado arredondado + badge âmbar com contagem
                        var apGrid = new Grid { Cursor = Cursors.Hand };
                        var apBox = new Border
                        {
                            MinWidth = 42,
                            Height = 26,
                            Background = (Brush)brushConv.ConvertFromString("#F00F172A")!,
                            BorderBrush = (Brush)brushConv.ConvertFromString("#38BDF8")!,
                            BorderThickness = new Thickness(1.5),
                            CornerRadius = new CornerRadius(7),
                            Padding = new Thickness(7, 0, 7, 0),
                            Child = new TextBlock
                            {
                                Text = memberIcaos[0],
                                Foreground = (Brush)brushConv.ConvertFromString("#38BDF8")!,
                                FontWeight = FontWeights.Bold,
                                FontSize = 10.5,
                                FontFamily = new FontFamily("JetBrains Mono, Consolas, monospace"),
                                HorizontalAlignment = HorizontalAlignment.Center,
                                VerticalAlignment = VerticalAlignment.Center
                            }
                        };
                        var countBadge = new Border
                        {
                            MinWidth = 18,
                            Height = 18,
                            Background = (Brush)brushConv.ConvertFromString("#F59E0B")!,
                            BorderBrush = (Brush)brushConv.ConvertFromString("#0F172A")!,
                            BorderThickness = new Thickness(1.2),
                            CornerRadius = new CornerRadius(9),
                            Padding = new Thickness(4, 0, 4, 0),
                            HorizontalAlignment = HorizontalAlignment.Right,
                            VerticalAlignment = VerticalAlignment.Top,
                            Margin = new Thickness(0, -8, -8, 0),
                            Child = new TextBlock
                            {
                                Text = members.Count.ToString(CultureInfo.InvariantCulture),
                                Foreground = (Brush)brushConv.ConvertFromString("#0B1120")!,
                                FontWeight = FontWeights.Bold,
                                FontSize = 9.5,
                                FontFamily = new FontFamily("JetBrains Mono, Consolas, monospace"),
                                HorizontalAlignment = HorizontalAlignment.Center,
                                VerticalAlignment = VerticalAlignment.Center
                            }
                        };
                        apGrid.Children.Add(apBox);
                        apGrid.Children.Add(countBadge);
                        clusterShape = apGrid;
                        clusterOffset = new Point(-21, -13);
                    }
                    else
                    {
                        // Cluster regional afastado: círculo limpo com a contagem
                        clusterShape = new Border
                        {
                            Width = 34,
                            Height = 34,
                            Background = (Brush)brushConv.ConvertFromString("#F00F172A")!,
                            BorderBrush = (Brush)brushConv.ConvertFromString("#38BDF8")!,
                            BorderThickness = new Thickness(1.8),
                            CornerRadius = new CornerRadius(17),
                            Cursor = Cursors.Hand,
                            Child = new TextBlock
                            {
                                Text = members.Count.ToString(CultureInfo.InvariantCulture),
                                Foreground = Brushes.White,
                                FontWeight = FontWeights.Bold,
                                FontSize = 11.5,
                                FontFamily = new FontFamily("JetBrains Mono, Consolas, monospace"),
                                VerticalAlignment = VerticalAlignment.Center,
                                HorizontalAlignment = HorizontalAlignment.Center
                            }
                        };
                        clusterOffset = new Point(-17, -17);
                    }

                    // MouseLeftButtonDown (não Up): o GMap arrasta com o botão esquerdo e captura o mouse no Down,
                    // então o Up nunca chegava ao marcador. Handled no Down impede o início do arrasto.
                    clusterShape.MouseLeftButtonDown += (s, e) =>
                    {
                        e.Handled = true;
                        _suppressNextMapClick = true;
                        HideAllPopupsImmediate();

                        if (samePoint || MainMap.Zoom >= MainMap.MaxZoom - 1)
                        {
                            // Missões no mesmo ponto (ex.: locais na origem) não se separam com zoom: abre o leque radial.
                            _expandedFanCenter = center;
                            UpdateMissionClusters();
                            return;
                        }
                        MainMap.Position = center;
                        MainMap.Zoom += 2;
                    };

                    var clusterMarker = new GMapMarker(center)
                    {
                        ZIndex = 115,
                        Offset = clusterOffset,
                        Shape = clusterShape
                    };
                    _missionClusterMarkers.Add(clusterMarker);
                    MainMap.Markers.Add(clusterMarker);
                }
                else
                {
                    var single = members[0];
                    var mdi = single.Key as MissionDisplayItem;
                    var visual = ResolvePinVisual(single.Group, single.Key, mdi, single.IsLocal);

                    string icao = mdi?.DestinationICAO ?? GetMissionCoords(single.Key)?.icao ?? string.Empty;
                    string pinLabel = mdi != null
                        ? MissionPinLayout.PinLabel(mdi.Mission, single.HasOwnPoint)
                        : icao;
                    if (string.IsNullOrEmpty(pinLabel)) pinLabel = icao;

                    bool isLocalAreaPin = single.IsLocal && single.HasOwnPoint &&
                        MissionPinLayout.ExtractStopIcaos(mdi?.Mission).Count == 0;

                    string labelText = visual.IsBatched
                        ? $"✓ {visual.Glyph} {pinLabel}"
                        : $"{visual.Glyph} {pinLabel}";

                    var pinBorder = new Border
                    {
                        Background = (Brush)brushConv.ConvertFromString("#E60F172A")!,
                        BorderBrush = (Brush)brushConv.ConvertFromString(visual.ColorHex)!,
                        BorderThickness = new Thickness(visual.BorderThickness),
                        CornerRadius = new CornerRadius(isLocalAreaPin ? 11 : 6),
                        Padding = isLocalAreaPin ? new Thickness(7, 2.5, 7, 2.5) : new Thickness(6, 2.5, 6, 2.5),
                        Cursor = Cursors.Hand,
                        Child = new TextBlock
                        {
                            Text = labelText.Trim(),
                            Foreground = (Brush)brushConv.ConvertFromString(visual.ColorHex)!,
                            FontWeight = FontWeights.Bold,
                            FontSize = 10.5,
                            FontFamily = new FontFamily("JetBrains Mono, Consolas, monospace"),
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    };

                    if (mdi != null)
                    {
                        pinBorder.MouseEnter += (_, _) => ShowQuickTooltip(pinBorder, mdi, single);
                        pinBorder.MouseLeave += (_, _) => HideQuickTooltip();
                    }

                    pinBorder.MouseLeftButtonDown += (s, e) =>
                    {
                        e.Handled = true; // impede o GMap de capturar o mouse para arrastar (ver bolha acima)
                        _suppressNextMapClick = true;

                        if (e.ClickCount == 2)
                        {
                            if (mdi != null && ToggleBatchCommand != null && ToggleBatchCommand.CanExecute(mdi))
                                ToggleBatchCommand.Execute(mdi);
                            return;
                        }

                        var anchorPt = GetAnchorTopLeftOnMap(pinBorder, out double anchorW);
                        HideQuickTooltip();

                        var routeCoords = GetMissionCoords(single.Key);
                        var routePos = routeCoords.HasValue && (routeCoords.Value.lat != 0 || routeCoords.Value.lon != 0)
                            ? new PointLatLng(routeCoords.Value.lat, routeCoords.Value.lon)
                            : new PointLatLng(single.Lat, single.Lon);
                        SelectMissionFromMap(single.Key, routePos, routeCoords?.icao ?? icao);

                        if (mdi != null)
                            ShowMissionDetailModal(anchorPt, anchorW, mdi);
                    };

                    var pinMarker = new GMapMarker(new PointLatLng(single.Lat, single.Lon))
                    {
                        ZIndex = visual.ZIndex,
                        Shape = pinBorder
                    };
                    _missionClusterMarkers.Add(pinMarker);
                    MainMap.Markers.Add(pinMarker);
                }
            }

            if (_expandedFanCenter.HasValue && !fanRendered)
            {
                _expandedFanCenter = null;
            }
        }

        /// <summary>
        /// Leque radial ("spiderfy") estilo protótipo: círculo tático por missão (âmbar local / azul rota / verde no voo)
        /// com mini-pílula compacta de distância e pagamento abaixo. Geometria em <see cref="MissionPinFan"/>; centro fecha.
        /// </summary>
        private void RenderMissionFan(PointLatLng center, IReadOnlyList<MissionPinPlacement> members)
        {
            var centerPx = MainMap.FromLatLngToLocal(center);
            var offsets = MissionPinFan.Offsets(members.Count);
            var brushConv = new BrushConverter();
            var monoFont = new FontFamily("JetBrains Mono, Consolas, monospace");

            for (int i = 0; i < members.Count; i++)
            {
                var member = members[i];
                var pinPos = MainMap.FromLocalToLatLng((int)Math.Round(centerPx.X + offsets[i].Dx), (int)Math.Round(centerPx.Y + offsets[i].Dy));

                var spoke = new GMapRoute(new List<PointLatLng> { center, pinPos })
                {
                    ZIndex = 113,
                    Shape = new Path
                    {
                        Stroke = (Brush)brushConv.ConvertFromString(member.IsLocal ? "#FBBF24" : "#38BDF8")!,
                        StrokeThickness = 1.2,
                        StrokeDashArray = new DoubleCollection { 3, 3 },
                        Opacity = 0.6,
                        IsHitTestVisible = false
                    }
                };
                _missionClusterMarkers.Add(spoke);
                MainMap.Markers.Add(spoke);

                var mdi = member.Key as MissionDisplayItem;
                var visual = ResolvePinVisual(member.Group, member.Key, mdi, member.IsLocal, fanBaseZIndex: 116);
                bool isSelected = ReferenceEquals(SelectedMission, member.Key);

                string badgeFill = visual.IsBatched
                    ? "#10B981"
                    : (member.IsLocal ? "#F59E0B" : "#0EA5E9");
                string badgeBorder = isSelected
                    ? "#FFFFFF"
                    : (visual.IsBatched ? "#6EE7B7" : (member.IsLocal ? "#FDE68A" : "#7DD3FC"));
                string symbol = visual.IsBatched ? "✓" : (member.IsLocal ? "↻" : "✈");

                var nodeStack = new StackPanel
                {
                    Width = 88,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Cursor = Cursors.Hand
                };

                var circle = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(14),
                    Background = (Brush)brushConv.ConvertFromString(badgeFill)!,
                    BorderBrush = (Brush)brushConv.ConvertFromString(badgeBorder)!,
                    BorderThickness = new Thickness(isSelected ? 2.5 : 1.5),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = symbol,
                        Foreground = (Brush)brushConv.ConvertFromString("#0B1120")!,
                        FontWeight = FontWeights.Bold,
                        FontSize = 12,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                nodeStack.Children.Add(circle);

                if (mdi != null)
                {
                    var labelRow = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Center
                    };
                    labelRow.Children.Add(new TextBlock
                    {
                        Text = $"{mdi.DistanceNM.ToString("N0", CultureInfo.CurrentCulture)}NM",
                        Foreground = (Brush)brushConv.ConvertFromString("#CBD5E1")!,
                        FontSize = 8.5,
                        FontWeight = FontWeights.SemiBold,
                        FontFamily = monoFont
                    });
                    labelRow.Children.Add(new TextBlock
                    {
                        Text = "·",
                        Foreground = (Brush)brushConv.ConvertFromString("#64748B")!,
                        FontSize = 8.5,
                        FontFamily = monoFont,
                        Margin = new Thickness(2.5, 0, 2.5, 0)
                    });
                    labelRow.Children.Add(new TextBlock
                    {
                        Text = mdi.RewardMoney.ToString("C0", CultureInfo.CurrentCulture),
                        Foreground = (Brush)brushConv.ConvertFromString("#34D399")!,
                        FontSize = 8.5,
                        FontWeight = FontWeights.Bold,
                        FontFamily = monoFont
                    });

                    nodeStack.Children.Add(new Border
                    {
                        Background = (Brush)brushConv.ConvertFromString("#E60F172A")!,
                        BorderBrush = (Brush)brushConv.ConvertFromString(isSelected ? "#FFFFFF" : "#334155")!,
                        BorderThickness = new Thickness(isSelected ? 1.2 : 0.8),
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(4, 1, 4, 1),
                        Margin = new Thickness(0, 2, 0, 0),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Child = labelRow
                    });
                }

                if (mdi != null)
                {
                    var capturedMember = member;
                    int capturedIndex = i;
                    int totalCount = members.Count;
                    nodeStack.MouseEnter += (_, _) => ShowQuickTooltip(nodeStack, mdi, capturedMember, capturedIndex, totalCount);
                    nodeStack.MouseLeave += (_, _) => HideQuickTooltip();
                }

                nodeStack.MouseLeftButtonDown += (s, e) =>
                {
                    e.Handled = true; // impede o GMap de iniciar o arrasto
                    _suppressNextMapClick = true;

                    if (e.ClickCount == 2)
                    {
                        if (mdi != null && ToggleBatchCommand != null && ToggleBatchCommand.CanExecute(mdi))
                            ToggleBatchCommand.Execute(mdi);
                        return;
                    }

                    var anchorPt = GetAnchorTopLeftOnMap(nodeStack, out double anchorW);
                    HideQuickTooltip();

                    var routeCoords = GetMissionCoords(member.Key);
                    var routePos = routeCoords.HasValue && (routeCoords.Value.lat != 0 || routeCoords.Value.lon != 0)
                        ? new PointLatLng(routeCoords.Value.lat, routeCoords.Value.lon)
                        : new PointLatLng(member.Lat, member.Lon);
                    SelectMissionFromMap(member.Key, routePos, routeCoords?.icao ?? string.Empty);

                    if (mdi != null)
                        ShowMissionDetailModal(anchorPt, anchorW, mdi);
                };

                var pinMarker = new GMapMarker(pinPos)
                {
                    ZIndex = visual.ZIndex,
                    Offset = new Point(-44, -14),
                    Shape = nodeStack
                };
                _missionClusterMarkers.Add(pinMarker);
                MainMap.Markers.Add(pinMarker);
            }

            // Centro do leque: badge expandido do aeródromo estilo protótipo; clicar recolhe o leque
            var distinctIcaos = members
                .Select(m => (m.Key as MissionDisplayItem)?.OriginICAO ?? (m.Key as MissionDisplayItem)?.DestinationICAO)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s!.Trim().ToUpperInvariant())
                .Distinct()
                .ToList();
            string hubText = distinctIcaos.Count == 1 ? distinctIcaos[0] : "×";

            var hub = new Border
            {
                MinWidth = 42,
                Height = 26,
                Background = (Brush)brushConv.ConvertFromString("#38BDF8")!,
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(7, 0, 7, 0),
                Cursor = Cursors.Hand,
                ToolTip = "Recolher leque",
                Child = new TextBlock
                {
                    Text = hubText,
                    Foreground = (Brush)brushConv.ConvertFromString("#0B1120")!,
                    FontWeight = FontWeights.Bold,
                    FontSize = 10.5,
                    FontFamily = monoFont,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            hub.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                _suppressNextMapClick = true;
                HideAllPopupsImmediate();
                _expandedFanCenter = null;
                UpdateMissionClusters();
            };
            var hubMarker = new GMapMarker(center)
            {
                ZIndex = 117,
                Offset = new Point(-21, -13),
                Shape = hub
            };
            _missionClusterMarkers.Add(hubMarker);
            MainMap.Markers.Add(hubMarker);
        }

        private static string GlyphFor(MissionPinGroup group) => group switch
        {
            MissionPinGroup.Instrucao => "🎓",
            MissionPinGroup.Turismo => "📷",
            MissionPinGroup.Passageiros => "👤",
            MissionPinGroup.Carga => "📦",
            MissionPinGroup.TrabalhoAereo => "🛠",
            _ => "✈"
        };

        private (string Glyph, string ColorHex, double BorderThickness, bool IsBatched, int ZIndex) ResolvePinVisual(
            MissionPinGroup group,
            object key,
            MissionDisplayItem? mdi,
            bool isLocal = false,
            int fanBaseZIndex = 112)
        {
            bool isSelected = ReferenceEquals(SelectedMission, key);
            bool isBatched = mdi?.IsSelectedForBatch == true;
            string colorHex = isSelected
                ? "#FFB300"
                : (isBatched ? "#10B981" : (isLocal ? "#F59E0B" : "#38BDF8"));
            double borderThickness = isSelected ? 2.0 : (isBatched ? 1.5 : 1.2);
            int zIndex = isSelected ? 118 : (isBatched ? fanBaseZIndex + 2 : fanBaseZIndex);
            return (GlyphFor(group), colorHex, borderThickness, isBatched, zIndex);
        }

        private Point GetAnchorTopLeftOnMap(FrameworkElement anchor, out double anchorWidth)
        {
            anchorWidth = anchor.ActualWidth > 0 ? anchor.ActualWidth : 64;
            try
            {
                return anchor.TranslatePoint(new Point(0, 0), MainMap);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FlightMapControl] Falha ao obter posição do marcador no mapa: {ex.Message}");
                return Mouse.GetPosition(MainMap);
            }
        }

        private void ShowQuickTooltip(
            FrameworkElement anchor,
            MissionDisplayItem mdi,
            MissionPinPlacement? placement = null,
            int fanIndex = -1,
            int fanTotal = 0)
        {
            DrawHoverPreviewRoute(mdi, placement, fanIndex, fanTotal);

            // Não sobrepor o micro-tooltip quando o modal completo já estiver aberto para a mesma missão
            if (MissionDetailPopup != null && MissionDetailPopup.IsOpen && ReferenceEquals(_detailModalMission, mdi))
                return;

            if (MissionQuickTooltipPopup == null) return;

            MissionQuickTooltipContent.Content = BuildQuickTooltipContent(mdi);
            var anchorTopLeft = GetAnchorTopLeftOnMap(anchor, out double anchorW);
            PositionPopupNearAnchor(
                MissionQuickTooltipPopup,
                MissionQuickTooltipBorder,
                anchorTopLeft,
                anchorW,
                minW: 170,
                maxW: 240,
                fallbackH: 48,
                preferAbove: true);
        }

        private void HideQuickTooltip()
        {
            ClearHoverPreviewRoutes();
            if (MissionQuickTooltipPopup != null)
                MissionQuickTooltipPopup.IsOpen = false;
        }

        private void ShowMissionDetailModal(Point anchorTopLeft, double anchorW, MissionDisplayItem mdi)
        {
            if (MissionDetailPopup == null) return;

            _detailModalMission = mdi;
            MissionDetailContent.Content = BuildMissionDetailContent(mdi);
            PositionPopupNearAnchor(
                MissionDetailPopup,
                MissionDetailBorder,
                anchorTopLeft,
                anchorW,
                minW: 260,
                maxW: 330,
                fallbackH: 220,
                preferAbove: false);
        }

        private void RefreshOpenDetailModal()
        {
            if (MissionDetailPopup == null || !MissionDetailPopup.IsOpen) return;
            if (_detailModalMission != null)
            {
                MissionDetailContent.Content = BuildMissionDetailContent(_detailModalMission);
            }
        }

        private void PositionPopupNearAnchor(
            System.Windows.Controls.Primitives.Popup popup,
            Border border,
            Point anchorTopLeft,
            double anchorW,
            double minW,
            double maxW,
            double fallbackH,
            bool preferAbove)
        {
            popup.PlacementTarget = MainMap;

            double mapW = MainMap.ActualWidth > 0 ? MainMap.ActualWidth : 800;
            double mapH = MainMap.ActualHeight > 0 ? MainMap.ActualHeight : 500;

            border.Measure(new Size(maxW, double.PositiveInfinity));
            double cardW = Math.Max(minW, Math.Min(maxW, border.DesiredSize.Width));
            double cardH = Math.Max(fallbackH, border.DesiredSize.Height);

            double x;
            double y;

            if (preferAbove)
            {
                x = Math.Max(8, Math.Min(anchorTopLeft.X + (anchorW - cardW) / 2.0, mapW - cardW - 8));
                double aboveY = anchorTopLeft.Y - cardH - 8;
                y = aboveY >= 8 ? aboveY : Math.Min(anchorTopLeft.Y + 34, mapH - cardH - 8);
            }
            else
            {
                x = anchorTopLeft.X + anchorW + 8;
                if (x + cardW > mapW - 8)
                {
                    double leftSide = anchorTopLeft.X - cardW - 8;
                    x = leftSide >= 8 ? leftSide : Math.Max(8, mapW - cardW - 8);
                }
                y = Math.Max(8, Math.Min(anchorTopLeft.Y - 4, mapH - cardH - 8));
            }

            popup.HorizontalOffset = x;
            popup.VerticalOffset = y;
            popup.IsOpen = true;
        }

        private void HideDetailModalImmediate()
        {
            _detailModalMission = null;
            if (MissionDetailPopup != null)
                MissionDetailPopup.IsOpen = false;
        }

        private void HideAllPopupsImmediate()
        {
            HideQuickTooltip();
            HideDetailModalImmediate();
        }

        private void ClearHoverPreviewRoutes()
        {
            foreach (var r in _hoverPreviewRoutes) MainMap.Markers.Remove(r);
            _hoverPreviewRoutes.Clear();
        }

        private void DrawHoverPreviewRoute(
            MissionDisplayItem mdi,
            MissionPinPlacement? placement,
            int fanIndex = -1,
            int fanTotal = 0)
        {
            ClearHoverPreviewRoutes();
            var points = BuildRoutePreviewPoints(mdi, placement, fanIndex, fanTotal);
            if (points.Count < 2) return;

            bool isLocal = MissionPinLayout.IsLocal(mdi.Mission);
            string strokeHex = isLocal ? "#B8FBBF24" : "#B834D399";

            var route = new GMapRoute(points)
            {
                ZIndex = 85,
                Shape = new Path
                {
                    Stroke = (Brush)new BrushConverter().ConvertFromString(strokeHex)!,
                    StrokeThickness = 2.2,
                    StrokeDashArray = new DoubleCollection { 4, 3 },
                    IsHitTestVisible = false
                }
            };
            _hoverPreviewRoutes.Add(route);
            MainMap.Markers.Add(route);
        }

        private void UpdateBatchRoutes()
        {
            foreach (var r in _batchMissionRoutes) MainMap.Markers.Remove(r);
            _batchMissionRoutes.Clear();

            if (_cachedPlacements.Count == 0) return;

            var greenBrush = (Brush)new BrushConverter().ConvertFromString("#8810B981")!;
            foreach (var placement in _cachedPlacements)
            {
                if (placement.Key is not MissionDisplayItem mdi || !mdi.IsSelectedForBatch) continue;

                var points = BuildRoutePreviewPoints(mdi, placement);
                if (points.Count < 2) continue;

                var route = new GMapRoute(points)
                {
                    ZIndex = 88,
                    Shape = new Path
                    {
                        Stroke = greenBrush,
                        StrokeThickness = 2.0,
                        StrokeDashArray = new DoubleCollection { 3, 2 },
                        IsHitTestVisible = false
                    }
                };
                _batchMissionRoutes.Add(route);
                MainMap.Markers.Add(route);
            }
        }

        private List<PointLatLng> BuildRoutePreviewPoints(
            MissionDisplayItem mdi,
            MissionPinPlacement? placement,
            int fanIndex = -1,
            int fanTotal = 0)
        {
            var origin = GetActiveOriginPoint();
            if (!origin.HasValue) return new List<PointLatLng>();

            var stops = BriefingLegPlanner.ReadStops(mdi.Mission);
            var stopPoints = new List<PointLatLng>();
            foreach (var stop in stops)
            {
                if (stop.Lat != 0 || stop.Lon != 0)
                    stopPoints.Add(new PointLatLng(stop.Lat, stop.Lon));
            }

            bool isLocal = MissionPinLayout.IsLocal(mdi.Mission);

            if (stopPoints.Count > 0)
            {
                var waypoints = new List<PointLatLng> { origin.Value };
                waypoints.AddRange(stopPoints);
                if (isLocal)
                    waypoints.Add(origin.Value);
                else if (mdi.DestLat != 0 || mdi.DestLon != 0)
                    waypoints.Add(new PointLatLng(mdi.DestLat, mdi.DestLon));

                return SmoothArcs(waypoints);
            }

            if (isLocal)
            {
                if (placement != null && placement.HasOwnPoint)
                    return GenerateLocalLoopPoints(origin.Value, new PointLatLng(placement.Lat, placement.Lon));

                if (fanIndex >= 0 && fanTotal > 0)
                {
                    // Loop visual em gota ao redor da base para missões locais sem ponto próprio (ex.: TGL)
                    double angle = -Math.PI / 2.0 + fanIndex * 2.0 * Math.PI / fanTotal;
                    double reachDeg = Math.Max(0.03, 0.25 / Math.Pow(2.0, Math.Max(0, MainMap.Zoom - 8)));
                    var virtualTarget = new PointLatLng(
                        origin.Value.Lat + Math.Cos(angle) * reachDeg * 0.85,
                        origin.Value.Lng + Math.Sin(angle) * reachDeg);
                    return GenerateLocalLoopPoints(origin.Value, virtualTarget);
                }

                return new List<PointLatLng>();
            }

            if (mdi.DestLat != 0 || mdi.DestLon != 0)
            {
                return SmoothArcs(new[] { origin.Value, new PointLatLng(mdi.DestLat, mdi.DestLon) });
            }

            return new List<PointLatLng>();
        }

        private static List<PointLatLng> SmoothArcs(IReadOnlyList<PointLatLng> waypoints)
        {
            if (waypoints.Count < 2) return new List<PointLatLng>();

            var smooth = new List<PointLatLng>();
            for (int i = 0; i < waypoints.Count - 1; i++)
            {
                var arc = GenerateGreatCircleArc(waypoints[i], waypoints[i + 1], 14);
                if (smooth.Count > 0 && arc.Count > 0)
                    smooth.AddRange(arc.Skip(1));
                else
                    smooth.AddRange(arc);
            }
            return smooth;
        }

        private static List<PointLatLng> GenerateLocalLoopPoints(PointLatLng origin, PointLatLng target, int segments = 24)
        {
            double dx = target.Lng - origin.Lng;
            double dy = target.Lat - origin.Lat;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-6) return new List<PointLatLng>();

            // Vetores unitários paralelo e perpendicular para formar gota suave (Bézier cúbica fechada)
            double ux = dx / len;
            double uy = dy / len;
            double px = -uy;
            double py = ux;

            double reach = len * 1.32;
            double spread = len * 0.55;

            var cp1 = new PointLatLng(origin.Lat + uy * reach + py * spread, origin.Lng + ux * reach + px * spread);
            var cp2 = new PointLatLng(origin.Lat + uy * reach - py * spread, origin.Lng + ux * reach - px * spread);

            var pts = new List<PointLatLng>(segments + 1);
            for (int i = 0; i <= segments; i++)
            {
                double t = (double)i / segments;
                double omt = 1.0 - t;
                double b0 = omt * omt * omt;
                double b1 = 3.0 * omt * omt * t;
                double b2 = 3.0 * omt * t * t;
                double b3 = t * t * t;

                double lat = b0 * origin.Lat + b1 * cp1.Lat + b2 * cp2.Lat + b3 * origin.Lat;
                double lon = b0 * origin.Lng + b1 * cp1.Lng + b2 * cp2.Lng + b3 * origin.Lng;
                pts.Add(new PointLatLng(lat, lon));
            }
            return pts;
        }

        private UIElement BuildQuickTooltipContent(MissionDisplayItem mdi)
        {
            var brushConv = new BrushConverter();
            var interFont = new FontFamily("Inter, Segoe UI, sans-serif");
            var monoFont = new FontFamily("JetBrains Mono, Consolas, monospace");
            bool isLocal = MissionPinLayout.IsLocal(mdi.Mission);

            var root = new StackPanel();

            // Linha 1: rota curta + pagamento
            var top = new Grid { Margin = new Thickness(0, 0, 0, 3) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var routeText = new TextBlock
            {
                Text = mdi.RouteDisplay,
                Foreground = (Brush)brushConv.ConvertFromString(isLocal ? "#FBBF24" : "#34D399")!,
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                FontFamily = monoFont,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(routeText, 0);
            top.Children.Add(routeText);

            var payText = new TextBlock
            {
                Text = mdi.RewardMoney.ToString("C0", CultureInfo.CurrentCulture),
                Foreground = Brushes.White,
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                FontFamily = monoFont,
                Margin = new Thickness(8, 0, 0, 0)
            };
            Grid.SetColumn(payText, 1);
            top.Children.Add(payText);
            root.Children.Add(top);

            // Linha 2: título + distância
            var bottom = new Grid();
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleText = new TextBlock
            {
                Text = mdi.Title,
                Foreground = (Brush)brushConv.ConvertFromString("#E2E8F0")!,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                FontFamily = interFont,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(titleText, 0);
            bottom.Children.Add(titleText);

            var distText = new TextBlock
            {
                Text = $"{mdi.DistanceNM.ToString("N0", CultureInfo.CurrentCulture)} NM",
                Foreground = (Brush)brushConv.ConvertFromString("#94A3B8")!,
                FontSize = 10,
                FontFamily = monoFont,
                Margin = new Thickness(8, 0, 0, 0)
            };
            Grid.SetColumn(distText, 1);
            bottom.Children.Add(distText);
            root.Children.Add(bottom);

            return root;
        }

        private UIElement BuildMissionDetailContent(MissionDisplayItem mdi)
        {
            var brushConv = new BrushConverter();
            var interFont = new FontFamily("Inter, Segoe UI, sans-serif");
            var monoFont = new FontFamily("JetBrains Mono, Consolas, monospace");
            string glyph = GlyphFor(MissionPinLayout.GroupOf(mdi.Mission));

            var root = new StackPanel();

            // 1. Cabeçalho: tipo de voo + badge da fase + botão fechar (×)
            var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var typeText = new TextBlock
            {
                Text = $"{glyph} {mdi.FlightTypeDisplay}",
                Foreground = (Brush)brushConv.ConvertFromString("#38BDF8")!,
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                FontFamily = interFont,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(typeText, 0);
            headerGrid.Children.Add(typeText);

            var phaseBadge = new Border
            {
                Background = (Brush)brushConv.ConvertFromString("#1E293B")!,
                BorderBrush = (Brush)brushConv.ConvertFromString("#334155")!,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(5, 1.5, 5, 1.5),
                Margin = new Thickness(6, 0, 0, 0),
                ToolTip = mdi.RequiredPhaseTooltip,
                Child = new TextBlock
                {
                    Text = mdi.RequiredPhaseDisplay,
                    Foreground = (Brush)brushConv.ConvertFromString("#CBD5E1")!,
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = interFont
                }
            };
            Grid.SetColumn(phaseBadge, 1);
            headerGrid.Children.Add(phaseBadge);

            var closeBtn = new Button
            {
                Content = "✕",
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = (Brush)brushConv.ConvertFromString("#94A3B8")!,
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Padding = new Thickness(4, 0, 2, 0),
                Margin = new Thickness(6, 0, 0, 0),
                Cursor = Cursors.Hand,
                ToolTip = "Fechar"
            };
            closeBtn.Click += (_, _) => HideDetailModalImmediate();
            Grid.SetColumn(closeBtn, 2);
            headerGrid.Children.Add(closeBtn);
            root.Children.Add(headerGrid);

            // 2. Título
            root.Children.Add(new TextBlock
            {
                Text = mdi.Title,
                Foreground = (Brush)brushConv.ConvertFromString("#F0F4F8")!,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                FontFamily = interFont,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 4)
            });

            // 3. Descrição (até 3 linhas com reticências)
            if (!string.IsNullOrWhiteSpace(mdi.Description))
            {
                root.Children.Add(new TextBlock
                {
                    Text = mdi.Description,
                    Foreground = (Brush)brushConv.ConvertFromString("#94A3B8")!,
                    FontSize = 11,
                    FontFamily = interFont,
                    TextWrapping = TextWrapping.Wrap,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                    LineHeight = 15,
                    MaxHeight = 45,
                    Margin = new Thickness(0, 0, 0, 8)
                });
            }

            // 4. Avião, ETE, rota e janela horária
            var infoBorder = new Border
            {
                Background = (Brush)brushConv.ConvertFromString("#0B0F14")!,
                BorderBrush = (Brush)brushConv.ConvertFromString("#263545")!,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 6)
            };
            var infoStack = new StackPanel();

            var aircraftLine = new Grid { Margin = new Thickness(0, 0, 0, 3) };
            aircraftLine.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            aircraftLine.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var aircraftText = new TextBlock
            {
                Text = $"✈ {mdi.AircraftDisplay}",
                Foreground = (Brush)brushConv.ConvertFromString("#E2E8F0")!,
                FontSize = 11,
                FontFamily = interFont,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(aircraftText, 0);
            aircraftLine.Children.Add(aircraftText);

            var eteText = new TextBlock
            {
                Text = $"ETE {mdi.EteFormatted}",
                Foreground = (Brush)brushConv.ConvertFromString("#00E5FF")!,
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                FontFamily = monoFont,
                Margin = new Thickness(8, 0, 0, 0)
            };
            Grid.SetColumn(eteText, 1);
            aircraftLine.Children.Add(eteText);
            infoStack.Children.Add(aircraftLine);

            string routeLabel = mdi.RouteDisplay;
            string routeStr = string.IsNullOrWhiteSpace(mdi.GameTimeWindowDisplay)
                ? routeLabel
                : $"{routeLabel}  ·  {mdi.GameTimeWindowDisplay}";
            infoStack.Children.Add(new TextBlock
            {
                Text = routeStr,
                Foreground = (Brush)brushConv.ConvertFromString("#CBD5E1")!,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                FontFamily = monoFont,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            infoBorder.Child = infoStack;
            root.Children.Add(infoBorder);

            // 5. METAR origem e destino
            string originMetarLine = string.IsNullOrWhiteSpace(OriginWeatherText)
                ? "Origem: --"
                : $"Origem: {OriginWeatherText}";
            string destMetarLine = $"Destino: {mdi.WeatherCategory} · {mdi.DestWindDisplay}";

            root.Children.Add(new TextBlock
            {
                Text = originMetarLine,
                Foreground = (Brush)brushConv.ConvertFromString("#8B9BAE")!,
                FontSize = 10.5,
                FontFamily = monoFont,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            root.Children.Add(new TextBlock
            {
                Text = destMetarLine,
                Foreground = (Brush)brushConv.ConvertFromString(mdi.WeatherColor)!,
                FontSize = 10.5,
                FontFamily = monoFont,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 0, 8)
            });

            // 6. Carga / pagamento / XP
            var valuesGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            valuesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            valuesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var payloadText = new TextBlock
            {
                Text = mdi.PayloadFormatted,
                Foreground = (Brush)brushConv.ConvertFromString("#CBD5E1")!,
                FontSize = 11,
                FontFamily = monoFont,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(payloadText, 0);
            valuesGrid.Children.Add(payloadText);

            var rewardStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            rewardStack.Children.Add(new TextBlock
            {
                Text = mdi.RewardMoney.ToString("C0", CultureInfo.CurrentCulture),
                Foreground = (Brush)brushConv.ConvertFromString("#00E676")!,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                FontFamily = monoFont,
                Margin = new Thickness(0, 0, 8, 0)
            });
            rewardStack.Children.Add(new TextBlock
            {
                Text = mdi.XpDisplay,
                Foreground = (Brush)brushConv.ConvertFromString("#FFB300")!,
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                FontFamily = monoFont
            });
            Grid.SetColumn(rewardStack, 1);
            valuesGrid.Children.Add(rewardStack);
            root.Children.Add(valuesGrid);

            // 7. Botão adicionar / remover do voo
            bool batched = mdi.IsSelectedForBatch;
            string btnAccent = batched ? "#FF5252" : "#00E676";
            string btnBg = batched ? "#2E1214" : "#0D2B1E";
            var actionBtn = new Button
            {
                Content = batched ? "− REMOVER DO VOO" : "+ ADICIONAR AO VOO",
                Background = (Brush)brushConv.ConvertFromString(btnBg)!,
                Foreground = (Brush)brushConv.ConvertFromString(btnAccent)!,
                BorderBrush = (Brush)brushConv.ConvertFromString(btnAccent)!,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 6, 10, 6),
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                FontFamily = interFont,
                Cursor = Cursors.Hand
            };
            actionBtn.Click += (_, _) =>
            {
                if (ToggleBatchCommand != null && ToggleBatchCommand.CanExecute(mdi))
                    ToggleBatchCommand.Execute(mdi);
            };
            root.Children.Add(actionBtn);

            return root;
        }

        /// <summary>Clique no fundo do mapa fecha o leque (pinos e bolhas marcam <c>_suppressNextMapClick</c>).</summary>
        private void MainMap_BackgroundMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_suppressNextMapClick)
            {
                _suppressNextMapClick = false;
                return;
            }
            HideAllPopupsImmediate();
            if (_expandedFanCenter.HasValue)
            {
                _expandedFanCenter = null;
                UpdateMissionClusters();
            }
        }

        private void SelectMissionFromMap(object item, PointLatLng pos, string icao)
        {
            if (!ReferenceEquals(SelectedMission, item))
            {
                SelectedMission = item;
            }
            else
            {
                DestLat = pos.Lat;
                DestLon = pos.Lng;
                DestIcao = icao;
                UpdateDestinationRoute();
            }
        }

        private static (double lat, double lon, string icao)? GetMissionCoords(object item)
        {
            if (item == null) return null;

            if (item is MissionDisplayItem mdi)
            {
                return (mdi.DestLat, mdi.DestLon, mdi.DestinationICAO);
            }

            var propLat = item.GetType().GetProperty("DestLat") ?? item.GetType().GetProperty("DestinationLat");
            var propLon = item.GetType().GetProperty("DestLon") ?? item.GetType().GetProperty("DestinationLon");
            var propIcao = item.GetType().GetProperty("DestinationICAO") ?? item.GetType().GetProperty("DestIcao");

            if (propLat != null && propLon != null)
            {
                try
                {
                    double lat = Convert.ToDouble(propLat.GetValue(item));
                    double lon = Convert.ToDouble(propLon.GetValue(item));
                    string icao = propIcao?.GetValue(item)?.ToString() ?? string.Empty;
                    return (lat, lon, icao);
                }
                catch { }
            }

            return null;
        }

        #endregion

        #region Cálculo de Arco Geodésico Esférico (Great-Circle)

        /// <summary>
        /// Gera uma sequência de pontos esfericamente interpolados (Great-Circle / Slerp)
        /// entre as coordenadas de início e fim, formando um arco geodésico suave em projeções mercator.
        /// </summary>
        public static List<PointLatLng> GenerateGreatCircleArc(PointLatLng start, PointLatLng end, int segments = 20)
        {
            var points = new List<PointLatLng>();
            if (segments < 2) segments = 2;

            double lat1 = start.Lat * Math.PI / 180.0;
            double lon1 = start.Lng * Math.PI / 180.0;
            double lat2 = end.Lat * Math.PI / 180.0;
            double lon2 = end.Lng * Math.PI / 180.0;

            double dLat = lat2 - lat1;
            double dLon = lon2 - lon1;

            double a = Math.Sin(dLat / 2.0) * Math.Sin(dLat / 2.0) +
                       Math.Cos(lat1) * Math.Cos(lat2) * Math.Sin(dLon / 2.0) * Math.Sin(dLon / 2.0);
            double d = 2.0 * Math.Asin(Math.Min(1.0, Math.Sqrt(a)));

            if (d < 1e-6)
            {
                points.Add(start);
                points.Add(end);
                return points;
            }

            double sinD = Math.Sin(d);

            for (int i = 0; i <= segments; i++)
            {
                double f = (double)i / segments;
                double A = Math.Sin((1.0 - f) * d) / sinD;
                double B = Math.Sin(f * d) / sinD;

                double x = A * Math.Cos(lat1) * Math.Cos(lon1) + B * Math.Cos(lat2) * Math.Cos(lon2);
                double y = A * Math.Cos(lat1) * Math.Sin(lon1) + B * Math.Cos(lat2) * Math.Sin(lon2);
                double z = A * Math.Sin(lat1) + B * Math.Sin(lat2);

                double lat = Math.Atan2(z, Math.Sqrt(x * x + y * y)) * 180.0 / Math.PI;
                double lon = Math.Atan2(y, x) * 180.0 / Math.PI;

                points.Add(new PointLatLng(lat, lon));
            }

            return points;
        }

        #endregion

        #region Aeroportos e Trajetória Gravada

        private void UpdateAirportMarkers()
        {
            foreach (var m in _airportMarkers) MainMap.Markers.Remove(m);
            _airportMarkers.Clear();

            if (Airports == null) return;

            foreach (var airport in Airports)
            {
                var marker = new GMapMarker(new PointLatLng(airport.Latitude, airport.Longitude))
                {
                    ZIndex = 10,
                    Shape = new Ellipse
                    {
                        Width = 6,
                        Height = 6,
                        Fill = Brushes.Transparent,
                        Stroke = Brushes.White,
                        StrokeThickness = 1,
                        ToolTip = $"{airport.ICAO} - {airport.Name}"
                    }
                };
                _airportMarkers.Add(marker);
                MainMap.Markers.Add(marker);
            }
        }

        private static void OnRecordedPathChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is FlightMapControl map)
            {
                if (e.OldValue is System.Collections.Specialized.INotifyCollectionChanged oldColl)
                    oldColl.CollectionChanged -= map.RecordedPath_CollectionChanged;

                if (e.NewValue is System.Collections.Specialized.INotifyCollectionChanged newColl)
                    newColl.CollectionChanged += map.RecordedPath_CollectionChanged;

                map.UpdateRecordedPath();
            }
        }

        private void RecordedPath_CollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            UpdateRecordedPath();
        }

        public void UpdateRecordedPath()
        {
            if (_recordedFlightRoute != null)
            {
                MainMap.Markers.Remove(_recordedFlightRoute);
                _recordedFlightRoute = null;
            }
            if (_originPinMarker != null)
            {
                MainMap.Markers.Remove(_originPinMarker);
                _originPinMarker = null;
            }
            if (_destPinMarker != null)
            {
                MainMap.Markers.Remove(_destPinMarker);
                _destPinMarker = null;
            }

            var points = (RecordedPath as System.Collections.IEnumerable)?.OfType<PointLatLng>().ToList();
            if (points == null || points.Count == 0) return;

            // 1. Rota Ciano Neon de Trajetória Real
            _recordedFlightRoute = new GMapRoute(points)
            {
                Shape = new Path
                {
                    Stroke = (Brush)new BrushConverter().ConvertFromString("#00E5FF")!,
                    StrokeThickness = 3.5,
                    Opacity = 0.95
                },
                ZIndex = 80
            };
            MainMap.Markers.Add(_recordedFlightRoute);

            // 2. Pin de Decolagem / Origem (Verde)
            var pStart = points.First();
            _originPinMarker = new GMapMarker(pStart)
            {
                ZIndex = 110,
                Shape = CreatePinBadge(!string.IsNullOrWhiteSpace(OriginIcao) ? OriginIcao : "DECOLAGEM", "#00E676")
            };
            MainMap.Markers.Add(_originPinMarker);

            // 3. Pin de Pouso / Destino (Amarelo Ouro)
            var pEnd = points.Last();
            _destPinMarker = new GMapMarker(pEnd)
            {
                ZIndex = 110,
                Shape = CreatePinBadge(!string.IsNullOrWhiteSpace(DestIcao) ? DestIcao : "POUSO", "#FFB300")
            };
            MainMap.Markers.Add(_destPinMarker);

            // 4. Enquadramento e Zoom Automático da Rota
            try
            {
                double minLat = points.Min(p => p.Lat);
                double maxLat = points.Max(p => p.Lat);
                double minLon = points.Min(p => p.Lng);
                double maxLon = points.Max(p => p.Lng);

                double latSpan = Math.Max(0.04, maxLat - minLat);
                double lonSpan = Math.Max(0.04, maxLon - minLon);

                var rect = RectLatLng.FromLTRB(
                    minLon - (lonSpan * 0.25),
                    maxLat + (latSpan * 0.25),
                    maxLon + (lonSpan * 0.25),
                    minLat - (latSpan * 0.25)
                );

                MainMap.SetZoomToFitRect(rect);
            }
            catch { }
        }

        private GMapMarker CreateContractMarker(PointLatLng pos, string label, string colorHex, int zIndex = 120)
        {
            if (!ShowContractLabels)
            {
                return new GMapMarker(pos)
                {
                    ZIndex = zIndex,
                    Shape = new Ellipse
                    {
                        Width = 10,
                        Height = 10,
                        Fill = (Brush)new BrushConverter().ConvertFromString(colorHex)!,
                        Stroke = (Brush)new BrushConverter().ConvertFromString("#0B0F14")!,
                        StrokeThickness = 2
                    },
                    Offset = new Point(-5, -5)
                };
            }

            return new GMapMarker(pos)
            {
                ZIndex = zIndex,
                Shape = CreatePinBadge(label, colorHex),
                Offset = new Point(-5, -12)
            };
        }

        private FrameworkElement CreatePinBadge(string text, string colorHex)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            panel.Children.Add(new Ellipse
            {
                Width = 10,
                Height = 10,
                Fill = (Brush)new BrushConverter().ConvertFromString(colorHex)!,
                Stroke = (Brush)new BrushConverter().ConvertFromString("#0B0F14")!,
                StrokeThickness = 2,
                Margin = new Thickness(0, 0, 4, 0)
            });

            var border = new Border
            {
                Background = (Brush)new BrushConverter().ConvertFromString("#E6141C24")!,
                BorderBrush = (Brush)new BrushConverter().ConvertFromString(colorHex)!,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(5, 2, 5, 2),
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = (Brush)new BrushConverter().ConvertFromString("#F0F4F8")!,
                    FontFamily = new FontFamily("JetBrains Mono, Consolas, monospace")
                }
            };
            panel.Children.Add(border);
            return panel;
        }

        #endregion
    }

    /// <summary>
    /// Provedor de Camada de Referência e Rótulos Noturnos (Cidades, Fronteiras) sobreposta ao mapa escuro.
    /// </summary>
    public class EsriDarkReferenceMapProvider : GMapProvider
    {
        public static readonly EsriDarkReferenceMapProvider Instance;
        private readonly Guid _id = new Guid("E5A91D32-1234-4C5E-9876-0ABCDEF12345");
        public override Guid Id => _id;

        private readonly string _name = "Esri_Dark_Reference";
        public override string Name => _name;

        private GMapProvider[]? _overlays;
        public override GMapProvider[] Overlays
        {
            get
            {
                if (_overlays == null)
                {
                    _overlays = new GMapProvider[] { this };
                }
                return _overlays;
            }
        }

        public override PureProjection Projection => GMap.NET.Projections.MercatorProjection.Instance;

        static EsriDarkReferenceMapProvider()
        {
            Instance = new EsriDarkReferenceMapProvider();
        }

        public override PureImage? GetTileImage(GPoint pos, int zoom)
        {
            try
            {
                string url = $"https://server.arcgisonline.com/ArcGIS/rest/services/Canvas/World_Dark_Gray_Reference/MapServer/tile/{zoom}/{pos.Y}/{pos.X}";
                return GetTileImageUsingHttp(url);
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Provedor de Mapa Noturno / Dark Mode Tático Avionics baseado em ESRI World Dark Gray Canvas.
    /// Tile server de altíssima velocidade, 100% livre de marcas d'água / API keys e paleta ultra-escura (#0B0F14 / #141C24).
    /// </summary>
    public class CartoDbDarkMapProvider : GMapProvider
    {
        public static readonly CartoDbDarkMapProvider Instance;

        private readonly Guid _id = new Guid("B7E20F45-8899-4A1C-99BB-27F389A8E2E5");
        public override Guid Id => _id;

        private readonly string _name = "Esri_Dark_Canvas_Avionics";
        public override string Name => _name;

        private GMapProvider[]? _overlays;
        public override GMapProvider[] Overlays
        {
            get
            {
                if (_overlays == null)
                {
                    _overlays = new GMapProvider[] { this, EsriDarkReferenceMapProvider.Instance };
                }
                return _overlays;
            }
        }

        public override PureProjection Projection => GMap.NET.Projections.MercatorProjection.Instance;

        static CartoDbDarkMapProvider()
        {
            Instance = new CartoDbDarkMapProvider();
        }

        public override PureImage? GetTileImage(GPoint pos, int zoom)
        {
            try
            {
                string url = $"https://server.arcgisonline.com/ArcGIS/rest/services/Canvas/World_Dark_Gray_Base/MapServer/tile/{zoom}/{pos.Y}/{pos.X}";
                return GetTileImageUsingHttp(url);
            }
            catch
            {
                return null;
            }
        }
    }
}
