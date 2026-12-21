using ArcGIS.Core.CIM;
using ArcGIS.Core.Data;
using ArcGIS.Core.Geometry;
using ArcGIS.Desktop.Framework.Threading.Tasks;
using ArcGIS.Desktop.Mapping;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;

namespace ProAppModule1
{
    internal class ProximityScannerTool : MapTool
    {
        private static IDisposable _currentCircleOverlay;

        public ProximityScannerTool()
        {
            IsSketchTool = false;
            Cursor = Cursors.Cross;
        }

        public static void ClearOverlay()
        {
            _currentCircleOverlay?.Dispose();
            _currentCircleOverlay = null;
        }

        protected override Task OnToolActivateAsync(bool hasMapViewChanged)
        {
            ScannerDockpaneViewModel.Show();
            return base.OnToolActivateAsync(hasMapViewChanged);
        }

        protected override void OnToolMouseDown(MapViewMouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
                e.Handled = true;
        }

        protected override async Task HandleMouseDownAsync(MapViewMouseButtonEventArgs e)
        {
            var mapView = MapView.Active;
            if (mapView == null) return;

            var vm = ScannerDockpaneViewModel.Current;
            double meters = vm?.ScanRadius ?? 1000.0;

            var scanData = await QueuedTask.Run(() =>
            {
                double radius = mapView.Map.SpatialReference.IsProjected
                    ? meters
                    : meters / 111320.0;

                MapPoint clickPoint = mapView.ClientToMap(e.ClientPoint);
                Polygon searchCircle = GeometryEngine.Instance.Buffer(clickPoint, radius) as Polygon;

                // Clear any previous ring and draw the new one
                ClearOverlay();
                var fillSymbol = SymbolFactory.Instance.ConstructPolygonSymbol(
                    ColorFactory.Instance.CreateRGBColor(0, 200, 255, 50),
                    SimpleFillStyle.Solid,
                    SymbolFactory.Instance.ConstructStroke(
                        ColorFactory.Instance.CreateRGBColor(0, 220, 255, 255), 2.0, SimpleLineStyle.Solid));

                _currentCircleOverlay = mapView.AddOverlay(searchCircle, fillSymbol.MakeSymbolReference());

                // Build a padded extent around the full buffer circle for zooming
                Envelope zoomExtent = searchCircle.Extent.Expand(1.2, 1.2, true);

                var featureLayers = mapView.Map.GetLayersAsFlattenedList()
                                               .OfType<FeatureLayer>()
                                               .Where(lyr => lyr.IsVisible);

                var results = new List<ScanHitItem>();
                var flashDict = new Dictionary<MapMember, List<long>>();
                var spatialFilter = new SpatialQueryFilter
                {
                    FilterGeometry = searchCircle,
                    SpatialRelationship = SpatialRelationship.Intersects
                };

                foreach (var layer in featureLayers)
                {
                    using RowCursor cursor = layer.Search(spatialFilter);
                    var oids = new List<long>();
                    while (cursor.MoveNext())
                    {
                        using Row row = cursor.Current;
                        oids.Add(row.GetObjectID());
                    }

                    if (oids.Count > 0)
                    {
                        flashDict[layer] = oids;
                        results.Add(new ScanHitItem { Layer = layer, ObjectIds = oids });
                    }
                }

                if (flashDict.Count > 0)
                    mapView.FlashFeature(SelectionSet.FromDictionary(flashDict));

                return (Results: results, ZoomExtent: zoomExtent);
            });

            // Smoothly zoom the map to fit the entire buffer circle
            if (scanData.ZoomExtent != null)
            {
                await mapView.ZoomToAsync(scanData.ZoomExtent, TimeSpan.FromSeconds(0.5));
            }

            if (vm != null)
            {
                vm.ScanResults.Clear();
                vm.Attributes.Clear();
                foreach (var item in scanData.Results)
                    vm.ScanResults.Add(item);

                vm.StatusMessage = scanData.Results.Count > 0
                    ? "Click a layer below to select, zoom & edit attributes:"
                    : $"No features found within {meters:N0} m.";
            }
        }

        protected override Task OnToolDeactivateAsync(bool hasMapViewChanged)
        {
            ClearOverlay();
            return base.OnToolDeactivateAsync(hasMapViewChanged);
        }
    }
}
