namespace AssetStudio
{
    public sealed class TextAsset : NamedObject
    {
        private readonly long _scriptOffset;

        public byte[] m_Script
        {
            get
            {
                lock (reader.BaseStream)
                {
                    reader.Position = _scriptOffset;
                    return reader.ReadUInt8Array();
                }
            }
        }

        public TextAsset(ObjectReader reader) : base(reader)
        {
            _scriptOffset = reader.Position;
        }
    }
}
