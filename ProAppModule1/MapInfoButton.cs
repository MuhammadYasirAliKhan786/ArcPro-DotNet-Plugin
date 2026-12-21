using ArcGIS.Desktop.Framework.Contracts;
using ArcGIS.Desktop.Framework.Dialogs;
using ArcGIS.Desktop.Framework.Threading.Tasks;
using ArcGIS.Desktop.Mapping;
using System.Linq;

namespace ProAppModule1
{
    internal class MapInfoButton : Button
    {
        protected override async void OnClick()
        {
            // 1. Check if a map view is currently open (UI Thread)
            var activeMapView = MapView.Active;
            if (activeMapView == null)
            {
                MessageBox.Show("Please open a map first!", "Map Inspector");
                return;
            }

            // 2. Switch to the MCT (Main CIM Thread) to safely read map data
            string summary = await QueuedTask.Run(() =>
            {
                Map map = activeMapView.Map;
                var featureLayers = map.GetLayersAsFlattenedList()
                                       .OfType<FeatureLayer>()
                                       .ToList();

                return $"Active Map: {map.Name}\n" +
                       $"Total Layers: {map.Layers.Count}\n" +
                       $"Feature Layers: {featureLayers.Count}";
            });

            // 3. Back on the UI Thread: display the result
            MessageBox.Show(summary, "Map Inspector");
        }
    }
}
