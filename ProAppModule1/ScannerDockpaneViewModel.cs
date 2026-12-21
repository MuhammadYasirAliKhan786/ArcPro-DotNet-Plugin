using ArcGIS.Core.Data;
using ArcGIS.Desktop.Editing;
using ArcGIS.Desktop.Editing.Attributes;
using ArcGIS.Desktop.Framework;
using ArcGIS.Desktop.Framework.Contracts;
using ArcGIS.Desktop.Framework.Threading.Tasks;
using ArcGIS.Desktop.Mapping;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;

namespace ProAppModule1
{
    internal class ScannerDockpaneViewModel : DockPane
    {
        private const string _dockPaneID = "ProAppModule1_ScannerDockpane";

        public static ScannerDockpaneViewModel Current =>
            FrameworkApplication.DockPaneManager.Find(_dockPaneID) as ScannerDockpaneViewModel;

        private double _scanRadius = 1000.0;
        public double ScanRadius
        {
            get => _scanRadius;
            set => SetProperty(ref _scanRadius, value);
        }

        private string _statusMessage = "Activate Proximity Scanner and click anywhere on the map.";
        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value);
        }

        private int _currentFeatureIndex;
        private string _featureNavLabel = "No feature loaded";
        public string FeatureNavLabel
        {
            get => _featureNavLabel;
            set => SetProperty(ref _featureNavLabel, value);
        }

        public ObservableCollection<ScanHitItem> ScanResults { get; } = new ObservableCollection<ScanHitItem>();
        public ObservableCollection<EditableAttribute> Attributes { get; } = new ObservableCollection<EditableAttribute>();

        private ScanHitItem _selectedHit;
        public ScanHitItem SelectedHit
        {
            get => _selectedHit;
            set
            {
                if (SetProperty(ref _selectedHit, value) && value != null)
                {
                    _currentFeatureIndex = 0;
                    _ = LoadFeatureAtIndexAsync(value, _currentFeatureIndex, zoomToAll: true);
                }
            }
        }

        public ICommand PrevFeatureCommand => new RelayCommand(async () =>
        {
            if (SelectedHit == null || SelectedHit.ObjectIds.Count == 0) return;

            _currentFeatureIndex = (_currentFeatureIndex - 1 + SelectedHit.ObjectIds.Count) % SelectedHit.ObjectIds.Count;
            await LoadFeatureAtIndexAsync(SelectedHit, _currentFeatureIndex, zoomToAll: false);
        });

        public ICommand NextFeatureCommand => new RelayCommand(async () =>
        {
            if (SelectedHit == null || SelectedHit.ObjectIds.Count == 0) return;

            _currentFeatureIndex = (_currentFeatureIndex + 1) % SelectedHit.ObjectIds.Count;
            await LoadFeatureAtIndexAsync(SelectedHit, _currentFeatureIndex, zoomToAll: false);
        });

        private async Task LoadFeatureAtIndexAsync(ScanHitItem hit, int index, bool zoomToAll)
        {
            var mapView = MapView.Active;
            if (mapView == null || hit?.Layer == null || hit.ObjectIds.Count == 0) return;

            long activeOid = hit.ObjectIds[index];
            Attributes.Clear();

            var loadedAttrs = await QueuedTask.Run(() =>
            {
                // 1. Select either all hits in the layer (initial click) or the single active feature (Prev/Next)
                mapView.Map.ClearSelection();
                var targetIds = zoomToAll ? hit.ObjectIds : new List<long> { activeOid };
                hit.Layer.Select(new QueryFilter { ObjectIDs = targetIds }, SelectionCombinationMethod.New);

                // Flash the active feature so it stands out on the map
                mapView.FlashFeature(hit.Layer, activeOid);

                // 2. Load the active feature's attributes into Inspector
                var inspector = new Inspector();
                inspector.Load(hit.Layer, activeOid);

                return inspector
                    .Where(attr => attr.FieldType != FieldType.Geometry && attr.FieldType != FieldType.Raster)
                    .Select(attr => new EditableAttribute
                    {
                        FieldName = attr.FieldName,
                        FieldAlias = attr.FieldAlias,
                        IsReadOnly = !attr.IsEditable,
                        Value = attr.CurrentValue?.ToString() ?? string.Empty
                    })
                    .ToList();
            });

            // 3. Smoothly zoom to the selection
            await mapView.ZoomToSelectedAsync(TimeSpan.FromSeconds(0.4));

            // 4. Update UI attributes & counter label
            foreach (var item in loadedAttrs)
                Attributes.Add(item);

            FeatureNavLabel = $"Feature {index + 1} of {hit.ObjectIds.Count} (OID #{activeOid})";
            StatusMessage = $"Inspecting '{hit.Layer.Name}' — use < Prev / Next > to cycle features.";
        }

        public ICommand SaveEditsCommand => new RelayCommand(async () =>
        {
            if (SelectedHit == null || SelectedHit.ObjectIds.Count == 0) return;

            long targetOid = SelectedHit.ObjectIds[_currentFeatureIndex];
            var layer = SelectedHit.Layer;
            var editableFields = Attributes.Where(a => !a.IsReadOnly).ToList();

            bool success = await QueuedTask.Run(() =>
            {
                var inspector = new Inspector();
                inspector.Load(layer, targetOid);

                foreach (var field in editableFields)
                {
                    var attr = inspector.FirstOrDefault(a => a.FieldName == field.FieldName);
                    if (attr == null) continue;

                    object convertedVal = string.IsNullOrWhiteSpace(field.Value)
                        ? DBNull.Value
                        : ConvertValue(field.Value, attr.FieldType);

                    inspector[field.FieldName] = convertedVal;
                }

                var editOp = new EditOperation
                {
                    Name = $"Update {layer.Name} (OID {targetOid})"
                };
                editOp.Modify(inspector);
                return editOp.Execute();
            });

            StatusMessage = success
                ? $"Saved edits to OID #{targetOid} in '{layer.Name}'! (Click Edit > Save in Pro ribbon to commit)"
                : "Edit failed—check if the layer is editable.";
        });

        private static object ConvertValue(string input, FieldType fieldType)
        {
            return fieldType switch
            {
                FieldType.Integer => int.TryParse(input, out int i) ? i : input,
                FieldType.SmallInteger => short.TryParse(input, out short s) ? s : input,
                FieldType.BigInteger => long.TryParse(input, out long l) ? l : input,
                FieldType.Double => double.TryParse(input, out double d) ? d : input,
                FieldType.Single => float.TryParse(input, out float f) ? f : input,
                FieldType.Date => DateTime.TryParse(input, out DateTime dt) ? dt : input,
                _ => input
            };
        }

        public ICommand ClearCommand => new RelayCommand(async () =>
        {
            ProximityScannerTool.ClearOverlay();

            var mapView = MapView.Active;
            if (mapView?.Map != null)
            {
                await QueuedTask.Run(() => mapView.Map.ClearSelection());
            }

            ScanResults.Clear();
            Attributes.Clear();
            SelectedHit = null;
            _currentFeatureIndex = 0;
            FeatureNavLabel = "No feature loaded";
            StatusMessage = "Results, selection, and scan ring cleared.";
        });

        public static void Show()
        {
            DockPane pane = FrameworkApplication.DockPaneManager.Find(_dockPaneID);
            pane?.Activate();
        }
    }

    internal class ScannerDockpane_ShowButton : Button
    {
        protected override void OnClick() => ScannerDockpaneViewModel.Show();
    }
}
