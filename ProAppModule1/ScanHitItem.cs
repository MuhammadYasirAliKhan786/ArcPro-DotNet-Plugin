using ArcGIS.Desktop.Framework.Contracts;
using ArcGIS.Desktop.Mapping;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace ProAppModule1
{
    internal class ScanHitItem
    {
        public FeatureLayer Layer { get; set; }
        public List<long> ObjectIds { get; set; } = new List<long>();
        public string DisplayTitle => $"{Layer.Name}: {ObjectIds.Count} feature(s)";
    }

    internal class EditableAttribute : PropertyChangedBase
    {
        public string FieldName { get; set; }
        public string FieldAlias { get; set; }
        public bool IsReadOnly { get; set; }

        private string _value;
        public string Value
        {
            get => _value;
            set => SetProperty(ref _value, value);
        }
    }
}
