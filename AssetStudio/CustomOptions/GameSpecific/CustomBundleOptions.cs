namespace AssetStudio.CustomOptions.GameSpecific
{
    public sealed class CustomBundleOptions : CustomOption
    {
        public const string DefaultUnityCnKey = "z4l23bh5#35h&321";
        public const string DefaultUnityCnSignature = "#$manjuuunity*!@";

        private CompressionType _customBlockCompression = CompressionType.Auto;
        private CompressionType _customBlockInfoCompression = CompressionType.Auto;
        private string _unityCnKey = DefaultUnityCnKey;
        private string _unityCnSignature = DefaultUnityCnSignature;

        public CompressionType CustomBlockCompression
        {
            get => _customBlockCompression;
            set => _customBlockCompression = SetOption(nameof(CustomBlockCompression), value, _customBlockCompression);
        }

        public CompressionType CustomBlockInfoCompression
        {
            get => _customBlockInfoCompression;
            set => _customBlockInfoCompression = SetOption(nameof(CustomBlockInfoCompression), value, _customBlockInfoCompression);
        }

        public string UnityCnKey
        {
            get => _unityCnKey;
            set => _unityCnKey = SetOption(nameof(UnityCnKey), value ?? string.Empty, _unityCnKey);
        }

        public string UnityCnSignature
        {
            get => _unityCnSignature;
            set => _unityCnSignature = SetOption(nameof(UnityCnSignature), value ?? string.Empty, _unityCnSignature);
        }

        public CustomBundleOptions() { }
    }
}
