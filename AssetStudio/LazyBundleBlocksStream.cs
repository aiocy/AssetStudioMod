using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace AssetStudio
{
    internal sealed class LazyBundleBlockProvider
    {
        internal struct BlockEntry
        {
            public long FileOffset;
            public long UncompressedOffset;
            public int CompressedSize;
            public int UncompressedSize;
            public CompressionType Compression;
            public bool Encrypted;
        }

        private readonly struct CacheKey : IEquatable<CacheKey>
        {
            public readonly long ProviderId;
            public readonly int BlockIndex;

            public CacheKey(long providerId, int blockIndex)
            {
                ProviderId = providerId;
                BlockIndex = blockIndex;
            }

            public bool Equals(CacheKey other) => ProviderId == other.ProviderId && BlockIndex == other.BlockIndex;
            public override bool Equals(object obj) => obj is CacheKey other && Equals(other);
            public override int GetHashCode() => unchecked((int)(ProviderId * 397) ^ BlockIndex);
        }

        private sealed class CacheEntry
        {
            public readonly CacheKey Key;
            public readonly byte[] Data;

            public CacheEntry(CacheKey key, byte[] data)
            {
                Key = key;
                Data = data;
            }
        }

        private const long MaxCacheBytes = 64L * 1024 * 1024; // 64 MB global cap
        private static readonly object CacheLock = new object();
        private static readonly Dictionary<CacheKey, LinkedListNode<CacheEntry>> CacheMap = new Dictionary<CacheKey, LinkedListNode<CacheEntry>>();
        private static readonly LinkedList<CacheEntry> CacheLru = new LinkedList<CacheEntry>();
        private static long _currentCacheBytes;
        private static long _nextProviderId;

        private readonly long _providerId = Interlocked.Increment(ref _nextProviderId);
        private readonly Stream _rootStream;
        private readonly BlockEntry[] _blocks;
        private readonly UnityCN _unityCn;

        public long TotalUncompressedLength { get; }

        public LazyBundleBlockProvider(Stream rootStream, BlockEntry[] blocks, long totalUncompressedLength, UnityCN unityCn)
        {
            _rootStream = rootStream;
            _blocks = blocks;
            TotalUncompressedLength = totalUncompressedLength;
            _unityCn = unityCn;
        }

        public static void ClearCache()
        {
            lock (CacheLock)
            {
                CacheMap.Clear();
                CacheLru.Clear();
                _currentCacheBytes = 0;
            }
        }

        public int BlockCount => _blocks.Length;

        public BlockEntry GetBlockMeta(int index) => _blocks[index];

        public int FindBlockIndex(long uncompressedPos)
        {
            var lo = 0;
            var hi = _blocks.Length - 1;
            while (lo <= hi)
            {
                var mid = (lo + hi) >> 1;
                var blk = _blocks[mid];
                if (uncompressedPos < blk.UncompressedOffset)
                {
                    hi = mid - 1;
                }
                else if (uncompressedPos >= blk.UncompressedOffset + blk.UncompressedSize)
                {
                    lo = mid + 1;
                }
                else
                {
                    return mid;
                }
            }
            return -1;
        }

        public byte[] GetDecompressedBlock(int blockIndex)
        {
            var key = new CacheKey(_providerId, blockIndex);
            lock (CacheLock)
            {
                if (CacheMap.TryGetValue(key, out var node))
                {
                    if (node != CacheLru.First)
                    {
                        CacheLru.Remove(node);
                        CacheLru.AddFirst(node);
                    }
                    return node.Value.Data;
                }
            }

            var blk = _blocks[blockIndex];
            byte[] uncompressed;

            if (blk.Compression == CompressionType.None)
            {
                uncompressed = new byte[blk.UncompressedSize];
                lock (_rootStream)
                {
                    var savedPos = _rootStream.Position;
                    try
                    {
                        _rootStream.Position = blk.FileOffset;
                        ReadExact(_rootStream, uncompressed, blk.UncompressedSize);
                    }
                    finally
                    {
                        _rootStream.Position = savedPos;
                    }
                }
            }
            else
            {
                var useStdPool = blk.CompressedSize <= 1024 * 1024;
                var compBuff = useStdPool
                    ? ArrayPool<byte>.Shared.Rent(blk.CompressedSize)
                    : BigArrayPool<byte>.Shared.Rent(blk.CompressedSize);
                try
                {
                    lock (_rootStream)
                    {
                        var savedPos = _rootStream.Position;
                        try
                        {
                            _rootStream.Position = blk.FileOffset;
                            ReadExact(_rootStream, compBuff, blk.CompressedSize);
                        }
                        finally
                        {
                            _rootStream.Position = savedPos;
                        }
                    }

                    if (blk.Encrypted && _unityCn != null)
                    {
                        _unityCn.DecryptBlock(compBuff, blk.CompressedSize, blockIndex);
                    }

                    uncompressed = new byte[blk.UncompressedSize];
                    var errorMsg = string.Empty;
                    var compSpan = new ReadOnlySpan<byte>(compBuff, 0, blk.CompressedSize);
                    var uncompSpan = new Span<byte>(uncompressed, 0, blk.UncompressedSize);
                    var numWrite = BundleDecompressionHelper.DecompressBlock(blk.Compression, compSpan, uncompSpan, ref errorMsg);
                    if (numWrite != blk.UncompressedSize)
                    {
                        throw new IOException(
                            $"{blk.Compression} block #{blockIndex} decompression error. {errorMsg}\n" +
                            $"Write {numWrite} bytes but expected {blk.UncompressedSize} bytes.");
                    }
                }
                finally
                {
                    if (useStdPool)
                        ArrayPool<byte>.Shared.Return(compBuff, clearArray: false);
                    else
                        BigArrayPool<byte>.Shared.Return(compBuff, clearArray: false);
                }
            }

            if (uncompressed.Length <= MaxCacheBytes / 2)
            {
                lock (CacheLock)
                {
                    if (!CacheMap.TryGetValue(key, out var existing))
                    {
                        while (_currentCacheBytes + uncompressed.Length > MaxCacheBytes && CacheLru.Last != null)
                        {
                            var victim = CacheLru.Last;
                            CacheLru.RemoveLast();
                            CacheMap.Remove(victim.Value.Key);
                            _currentCacheBytes -= victim.Value.Data.Length;
                        }

                        var newNode = new LinkedListNode<CacheEntry>(new CacheEntry(key, uncompressed));
                        CacheLru.AddFirst(newNode);
                        CacheMap[key] = newNode;
                        _currentCacheBytes += uncompressed.Length;
                    }
                    else
                    {
                        return existing.Value.Data;
                    }
                }
            }

            return uncompressed;
        }

        private static void ReadExact(Stream stream, byte[] buffer, int count)
        {
            var total = 0;
            while (total < count)
            {
                var n = stream.Read(buffer, total, count - total);
                if (n <= 0)
                    throw new EndOfStreamException($"Unexpected EOF while reading bundle block ({total}/{count} bytes).");
                total += n;
            }
        }
    }

    internal sealed class LazyBundleNodeStream : Stream
    {
        private readonly LazyBundleBlockProvider _provider;
        private readonly long _nodeOffset;
        private readonly long _nodeLength;
        private long _position;

        public LazyBundleNodeStream(LazyBundleBlockProvider provider, long nodeOffset, long nodeLength)
        {
            _provider = provider;
            _nodeOffset = nodeOffset;
            _nodeLength = nodeLength;
            _position = 0;
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => _nodeLength;

        public override long Position
        {
            get => _position;
            set => Seek(value, SeekOrigin.Begin);
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (count <= 0 || _position >= _nodeLength)
                return 0;

            var remaining = (int)Math.Min(count, _nodeLength - _position);
            var totalRead = 0;

            while (remaining > 0)
            {
                var virtualPos = _nodeOffset + _position;
                var blkIdx = _provider.FindBlockIndex(virtualPos);
                if (blkIdx < 0)
                    break;

                var meta = _provider.GetBlockMeta(blkIdx);
                var blkData = _provider.GetDecompressedBlock(blkIdx);
                var inBlockOffset = (int)(virtualPos - meta.UncompressedOffset);
                var available = meta.UncompressedSize - inBlockOffset;
                if (available <= 0)
                    break;

                var toCopy = Math.Min(remaining, available);
                Buffer.BlockCopy(blkData, inBlockOffset, buffer, offset, toCopy);

                _position += toCopy;
                offset += toCopy;
                remaining -= toCopy;
                totalRead += toCopy;
            }

            return totalRead;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            long target;
            switch (origin)
            {
                case SeekOrigin.Begin:
                    target = offset;
                    break;
                case SeekOrigin.Current:
                    target = _position + offset;
                    break;
                case SeekOrigin.End:
                    target = _nodeLength + offset;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(origin));
            }

            if (target < 0)
                throw new IOException("Attempted to seek before the beginning of the stream.");

            _position = target;
            return _position;
        }

        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            // Underlying root file stream is shared across nodes/sub-bundles and managed by AssetsManager.Clear()
            base.Dispose(disposing);
        }
    }
}
