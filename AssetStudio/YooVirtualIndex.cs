using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AssetStudio
{
    public struct BundleSliceSpec
    {
        public string PackFilePath;
        public long Offset;
        public long Size;
        public string VirtualName;
    }

    public sealed class YooVirtualIndex
    {
        public struct VirtualAssetEntry
        {
            public string VirtualPath;
            public int PackageIndex;
            public int BundleIndex;
            public int DepStart;
            public int DepCount;
            public string DirectFilePath;
        }

        private sealed class PackageManifestData
        {
            public string PackageName;
            public int[] DependPool;
            public BundleRecord[] Bundles;
            public string[] PackResolvedPaths;
        }

        private struct BundleRecord
        {
            public long Size;
            public int PackId;
            public long Offset;
        }

        private struct RawAssetTemp
        {
            public int PackageIndex;
            public int BundleIndex;
            public int PathKey;
            public int DepStart;
            public int DepCount;
        }

        private const uint YooMagic = 0x00594F4F; // "OOY\0" little-endian
        private const string Base38Alphabet = " 0123456789abcdefghijklmnopqrstuvwxyz.";

        private const string MmapKeyBase64 =
            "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";

        private static readonly byte[] MmapKey4096 = Convert.FromBase64String(MmapKeyBase64);

        private readonly List<PackageManifestData> _packages = new List<PackageManifestData>();
        private readonly VirtualAssetEntry[] _entries;

        public bool IsYooManifest { get; }
        public string RootDisplayPath { get; }
        public VirtualAssetEntry[] Entries => _entries;

        private YooVirtualIndex(string rootDisplayPath, bool isYooManifest, List<PackageManifestData> packages, VirtualAssetEntry[] entries)
        {
            RootDisplayPath = rootDisplayPath;
            IsYooManifest = isYooManifest;
            if (packages != null)
                _packages = packages;
            _entries = entries;
        }

        public static YooVirtualIndex BuildFromFolder(string selectedFolder)
        {
            var fullFolder = Path.GetFullPath(selectedFolder);
            var dataRoot = FindUnityDataRoot(fullFolder);
            if (dataRoot != null)
            {
                var yooIndex = TryBuildYooIndex(dataRoot);
                if (yooIndex != null)
                    return yooIndex;
            }

            // Fallback: lightweight virtual file tree for any generic Unity game folder (0 bytes parsed up front)
            var files = Directory.GetFiles(fullFolder, "*.*", SearchOption.AllDirectories);
            var fallbackEntries = new List<VirtualAssetEntry>(files.Length);
            var prefixLen = fullFolder.EndsWith(Path.DirectorySeparatorChar.ToString()) ? fullFolder.Length : fullFolder.Length + 1;
            for (var i = 0; i < files.Length; i++)
            {
                var f = files[i];
                var rel = f.Length > prefixLen ? f.Substring(prefixLen).Replace('\\', '/') : Path.GetFileName(f);
                fallbackEntries.Add(new VirtualAssetEntry
                {
                    VirtualPath = rel,
                    PackageIndex = -1,
                    BundleIndex = -1,
                    DirectFilePath = f,
                });
            }

            return new YooVirtualIndex(fullFolder, false, null, fallbackEntries.ToArray());
        }

        public List<BundleSliceSpec> ResolveSlices(IEnumerable<int> entryIndices, bool includeDependencies, int maxBundles = 128)
        {
            var result = new List<BundleSliceSpec>();
            if (!IsYooManifest)
            {
                var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var idx in entryIndices)
                {
                    if (idx < 0 || idx >= _entries.Length)
                        continue;
                    var path = _entries[idx].DirectFilePath;
                    if (!string.IsNullOrEmpty(path) && seenFiles.Add(path))
                    {
                        result.Add(new BundleSliceSpec
                        {
                            PackFilePath = path,
                            Offset = 0,
                            Size = 0,
                            VirtualName = Path.GetFileName(path),
                        });
                        if (result.Count >= maxBundles)
                            break;
                    }
                }
                return result;
            }

            var seenPkgBundles = new HashSet<long>();
            var primaryQueue = new List<(int pkgIdx, int bundleIdx, string label)>();
            var depQueue = new List<(int pkgIdx, int bundleIdx)>();

            foreach (var idx in entryIndices)
            {
                if (idx < 0 || idx >= _entries.Length)
                    continue;
                var e = _entries[idx];
                if (e.PackageIndex < 0 || e.PackageIndex >= _packages.Count)
                    continue;
                var pkg = _packages[e.PackageIndex];
                if (e.BundleIndex >= 0 && e.BundleIndex < pkg.Bundles.Length)
                {
                    primaryQueue.Add((e.PackageIndex, e.BundleIndex, Path.GetFileName(e.VirtualPath)));
                }

                if (includeDependencies && e.DepCount > 0 && pkg.DependPool != null)
                {
                    var end = Math.Min(e.DepStart + e.DepCount, pkg.DependPool.Length);
                    for (var d = e.DepStart; d < end; d++)
                    {
                        var depB = pkg.DependPool[d];
                        if (depB >= 0 && depB < pkg.Bundles.Length)
                        {
                            depQueue.Add((e.PackageIndex, depB));
                        }
                    }
                }
            }

            foreach (var (pkgIdx, bIdx, label) in primaryQueue)
            {
                if (result.Count >= maxBundles)
                    break;
                TryAddBundleSlice(pkgIdx, bIdx, label, seenPkgBundles, result);
            }

            if (includeDependencies)
            {
                foreach (var (pkgIdx, bIdx) in depQueue)
                {
                    if (result.Count >= maxBundles)
                        break;
                    TryAddBundleSlice(pkgIdx, bIdx, null, seenPkgBundles, result);
                }
            }

            return result;
        }

        private void TryAddBundleSlice(
            int pkgIdx,
            int bundleIdx,
            string label,
            HashSet<long> seen,
            List<BundleSliceSpec> output)
        {
            var key = ((long)pkgIdx << 32) | (uint)bundleIdx;
            if (!seen.Add(key))
                return;

            var pkg = _packages[pkgIdx];
            var b = pkg.Bundles[bundleIdx];
            if (b.PackId < 0 || b.PackId >= pkg.PackResolvedPaths.Length)
                return;
            var packPath = pkg.PackResolvedPaths[b.PackId];
            if (string.IsNullOrEmpty(packPath) || !File.Exists(packPath))
                return;

            output.Add(new BundleSliceSpec
            {
                PackFilePath = packPath,
                Offset = b.Offset,
                Size = b.Size,
                VirtualName = string.IsNullOrEmpty(label)
                    ? $"{Path.GetFileNameWithoutExtension(packPath)}_b{bundleIdx}"
                    : label,
            });
        }

        private static string FindUnityDataRoot(string folder)
        {
            var cur = new DirectoryInfo(folder);
            while (cur != null)
            {
                if (cur.Name.EndsWith("_Data", StringComparison.OrdinalIgnoreCase) &&
                    (Directory.Exists(Path.Combine(cur.FullName, ".res")) || Directory.Exists(Path.Combine(cur.FullName, "StreamingAssets"))))
                {
                    return cur.FullName;
                }
                cur = cur.Parent;
            }

            try
            {
                foreach (var sub in Directory.GetDirectories(folder))
                {
                    var name = Path.GetFileName(sub);
                    if (name.EndsWith("_Data", StringComparison.OrdinalIgnoreCase))
                        return sub;
                    foreach (var sub2 in Directory.GetDirectories(sub))
                    {
                        if (Path.GetFileName(sub2).EndsWith("_Data", StringComparison.OrdinalIgnoreCase))
                            return sub2;
                    }
                }
            }
            catch
            {
                // Ignore permission errors
            }

            return null;
        }

        private static YooVirtualIndex TryBuildYooIndex(string dataRoot)
        {
            var vpoolPath = FindVStringPoolFile(dataRoot);
            if (vpoolPath == null)
                return null;

            var pkgNames = new[] { "default_package", "static_package" };
            var packages = new List<PackageManifestData>();
            var rawAssets = new List<RawAssetTemp>(450000);

            foreach (var pkgName in pkgNames)
            {
                var mfPath = FindLatestYooManifest(dataRoot, pkgName);
                if (mfPath == null)
                    continue;

                var pkgIdx = packages.Count;
                var pkgData = ParseYooManifest(mfPath, dataRoot, pkgName, pkgIdx, rawAssets);
                if (pkgData != null)
                {
                    packages.Add(pkgData);
                }
            }

            if (packages.Count == 0 || rawAssets.Count == 0)
                return null;

            Logger.Info($"[PackageTree] Decoding {rawAssets.Count:N0} virtual paths from manifest & string pool...");
            var decodedPaths = DecodeStringsFromVPool(vpoolPath, rawAssets);

            var entries = new VirtualAssetEntry[rawAssets.Count];
            for (var i = 0; i < rawAssets.Count; i++)
            {
                var ra = rawAssets[i];
                var vpath = decodedPaths[i];
                if (string.IsNullOrEmpty(vpath))
                {
                    vpath = $"Unresolved/{packages[ra.PackageIndex].PackageName}/asset_{i}_key{ra.PathKey}";
                }
                entries[i] = new VirtualAssetEntry
                {
                    VirtualPath = vpath.Replace('\\', '/'),
                    PackageIndex = ra.PackageIndex,
                    BundleIndex = ra.BundleIndex,
                    DepStart = ra.DepStart,
                    DepCount = ra.DepCount,
                };
            }

            return new YooVirtualIndex(dataRoot, true, packages, entries);
        }

        private static string FindLatestYooManifest(string dataRoot, string pkgName)
        {
            var candidateDirs = new[]
            {
                Path.Combine(dataRoot, ".res", pkgName, "ManifestFiles"),
                Path.Combine(dataRoot, "StreamingAssets", ".res", pkgName),
            };

            foreach (var dir in candidateDirs)
            {
                if (!Directory.Exists(dir))
                    continue;
                var files = Directory.GetFiles(dir, "*.bytes")
                    .Where(f =>
                    {
                        var n = Path.GetFileName(f);
                        return !n.StartsWith("ApplicationFootPrint", StringComparison.OrdinalIgnoreCase) &&
                               !n.StartsWith("BuildinCatalog", StringComparison.OrdinalIgnoreCase);
                    })
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .ToArray();

                foreach (var f in files)
                {
                    try
                    {
                        using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        {
                            if (fs.Length < 32)
                                continue;
                            var b = new byte[4];
                            if (fs.Read(b, 0, 4) == 4 && BitConverter.ToUInt32(b, 0) == YooMagic)
                                return f;
                        }
                    }
                    catch
                    {
                        // Ignore unreadable file
                    }
                }
            }
            return null;
        }

        private static PackageManifestData ParseYooManifest(
            string manifestPath,
            string dataRoot,
            string fallbackPkgName,
            int pkgIndex,
            List<RawAssetTemp> rawAssetsOut)
        {
            using (var fs = new FileStream(manifestPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536))
            using (var br = new BinaryReader(fs, Encoding.UTF8))
            {
                var magic = br.ReadUInt32();
                if (magic != YooMagic)
                    return null;

                ReadYooString(br); // format
                br.ReadBytes(3);   // flags
                br.ReadInt32();    // name_style
                br.ReadInt32();    // bundle_type
                ReadYooString(br); // pipeline
                var pkgName = ReadYooString(br);
                if (string.IsNullOrEmpty(pkgName))
                    pkgName = fallbackPkgName;
                ReadYooString(br); // version
                ReadYooString(br); // note

                var assetCount = br.ReadInt32();
                var assetBuf = br.ReadBytes(assetCount * 24);
                for (var i = 0; i < assetCount; i++)
                {
                    var o = i * 24;
                    rawAssetsOut.Add(new RawAssetTemp
                    {
                        PackageIndex = pkgIndex,
                        BundleIndex = BitConverter.ToInt32(assetBuf, o),
                        PathKey = BitConverter.ToInt32(assetBuf, o + 4),
                        DepStart = BitConverter.ToInt32(assetBuf, o + 8),
                        DepCount = BitConverter.ToInt32(assetBuf, o + 12),
                    });
                }

                var depPoolCount = br.ReadInt32();
                var depPoolBytes = br.ReadBytes(depPoolCount * 4);
                var depPool = new int[depPoolCount];
                Buffer.BlockCopy(depPoolBytes, 0, depPool, 0, depPoolBytes.Length);

                var bundleCount = br.ReadInt32();
                var bundleBuf = br.ReadBytes(bundleCount * 56);
                var bundles = new BundleRecord[bundleCount];
                for (var i = 0; i < bundleCount; i++)
                {
                    var o = i * 56;
                    bundles[i] = new BundleRecord
                    {
                        Size = BitConverter.ToInt64(bundleBuf, o),
                        PackId = BitConverter.ToInt32(bundleBuf, o + 32),
                        Offset = BitConverter.ToInt64(bundleBuf, o + 36),
                    };
                }

                var refPoolCount = br.ReadInt32();
                fs.Seek((long)refPoolCount * 4, SeekOrigin.Current);

                var hashCount = br.ReadInt32();
                fs.Seek((long)hashCount * 16, SeekOrigin.Current);

                var packCount = br.ReadInt32();
                var packBuf = br.ReadBytes(packCount * 48);
                var hotfixDir = Path.Combine(dataRoot, ".res", pkgName, "BundleFiles");
                var streamDir = Path.Combine(dataRoot, "StreamingAssets", ".res", pkgName);

                var hotfixSet = Directory.Exists(hotfixDir)
                    ? new HashSet<string>(Directory.GetFiles(hotfixDir, "*.r").Select(Path.GetFileName), StringComparer.OrdinalIgnoreCase)
                    : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var streamSet = Directory.Exists(streamDir)
                    ? new HashSet<string>(Directory.GetFiles(streamDir, "*.r").Select(Path.GetFileName), StringComparer.OrdinalIgnoreCase)
                    : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                var packPaths = new string[packCount];
                for (var i = 0; i < packCount; i++)
                {
                    var o = i * 48;
                    var n0 = BitConverter.ToUInt64(packBuf, o);
                    var n1 = BitConverter.ToUInt64(packBuf, o + 8);
                    var pName = DecodeBase38(n0) + DecodeBase38(n1);
                    if (!pName.EndsWith(".r", StringComparison.OrdinalIgnoreCase))
                        pName += ".r";

                    if (hotfixSet.Contains(pName))
                        packPaths[i] = Path.Combine(hotfixDir, pName);
                    else if (streamSet.Contains(pName))
                        packPaths[i] = Path.Combine(streamDir, pName);
                }

                return new PackageManifestData
                {
                    PackageName = pkgName,
                    DependPool = depPool,
                    Bundles = bundles,
                    PackResolvedPaths = packPaths,
                };
            }
        }

        private static string FindVStringPoolFile(string dataRoot)
        {
            var searchDirs = new[]
            {
                Path.Combine(dataRoot, ".res", "raw_base_package", "BundleFiles"),
                Path.Combine(dataRoot, "StreamingAssets", ".res", "raw_base_package"),
            };

            var h1 = new byte[24];
            foreach (var dir in searchDirs)
            {
                if (!Directory.Exists(dir))
                    continue;
                foreach (var f in Directory.GetFiles(dir, "*.r"))
                {
                    try
                    {
                        var fi = new FileInfo(f);
                        if (fi.Length < 4 * 1024 * 1024)
                            continue;
                        using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        {
                            fs.Position = 4120;
                            if (fs.Read(h1, 0, 24) != 24)
                                continue;
                            XorMmapInPlace(h1, 0, 24, 4120);
                            var hashStart = BitConverter.ToUInt32(h1, 4);
                            if (hashStart == 4120)
                                return f;
                        }
                    }
                    catch
                    {
                        // Ignore
                    }
                }
            }
            return null;
        }

        private static string[] DecodeStringsFromVPool(string vpoolPath, List<RawAssetTemp> rawAssets)
        {
            var results = new string[rawAssets.Count];
            using (var fs = new FileStream(vpoolPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536))
            {
                var h1 = new byte[24];
                fs.Position = 4120;
                ReadExact(fs, h1, 0, 24);
                XorMmapInPlace(h1, 0, 24, 4120);
                var hashBytes = BitConverter.ToUInt32(h1, 0);
                var strSecOff = 4120L + hashBytes;

                var secHdr = new byte[20];
                fs.Position = strSecOff;
                ReadExact(fs, secHdr, 0, 20);
                XorMmapInPlace(secHdr, 0, 20, strSecOff);
                var strCount = (int)BitConverter.ToUInt32(secHdr, 16);

                var offsetBytes = new byte[strCount * 4];
                ReadExact(fs, offsetBytes, 0, offsetBytes.Length);
                XorMmapInPlace(offsetBytes, 0, offsetBytes.Length, strSecOff + 20);

                var order = new int[rawAssets.Count];
                for (var i = 0; i < order.Length; i++)
                    order[i] = i;

                Array.Sort(order, (a, b) => rawAssets[a].PathKey.CompareTo(rawAssets[b].PathKey));

                var scratch = new byte[1024];
                var prevKey = -1;
                string prevStr = null;

                for (var i = 0; i < order.Length; i++)
                {
                    var assetIdx = order[i];
                    var pk = rawAssets[assetIdx].PathKey;
                    if (pk < 0 || pk >= strCount)
                        continue;

                    if (pk == prevKey)
                    {
                        results[assetIdx] = prevStr;
                        continue;
                    }

                    var absOff = (long)BitConverter.ToUInt32(offsetBytes, pk * 4);
                    if (absOff < strSecOff || absOff + 4 > fs.Length)
                        continue;

                    fs.Position = absOff;
                    ReadExact(fs, scratch, 0, 4);
                    XorMmapInPlace(scratch, 0, 4, absOff);
                    var sLen = BitConverter.ToInt32(scratch, 0);
                    if (sLen <= 0)
                    {
                        prevKey = pk;
                        prevStr = string.Empty;
                        results[assetIdx] = string.Empty;
                        continue;
                    }

                    if (sLen > scratch.Length)
                        scratch = new byte[Math.Max(sLen, scratch.Length * 2)];

                    var maxRead = (int)Math.Min(sLen, fs.Length - (absOff + 4));
                    ReadExact(fs, scratch, 0, maxRead);
                    XorMmapInPlace(scratch, 0, maxRead, absOff + 4);
                    var decoded = Encoding.UTF8.GetString(scratch, 0, maxRead);

                    prevKey = pk;
                    prevStr = decoded;
                    results[assetIdx] = decoded;
                }
            }
            return results;
        }

        private static void XorMmapInPlace(byte[] buf, int offset, int length, long fileStartOffset)
        {
            for (var i = 0; i < length; i++)
            {
                var pos = fileStartOffset + i;
                var shift = MmapKey4096[(pos >> 12) & 0xFF];
                buf[offset + i] ^= MmapKey4096[((int)(pos & 0xFFF) + shift) & 0xFFF];
            }
        }

        private static string ReadYooString(BinaryReader br)
        {
            var len = br.ReadUInt16();
            if (len == 0)
                return string.Empty;
            var bytes = br.ReadBytes(len);
            return Encoding.UTF8.GetString(bytes);
        }

        private static string DecodeBase38(ulong n)
        {
            if (n == 0)
                return string.Empty;
            var chars = new char[16];
            var pos = chars.Length;
            while (n > 0)
            {
                var rem = (int)(n % 38UL);
                n /= 38UL;
                chars[--pos] = Base38Alphabet[rem];
            }
            return new string(chars, pos, chars.Length - pos);
        }

        private static void ReadExact(Stream s, byte[] buf, int offset, int count)
        {
            var read = 0;
            while (read < count)
            {
                var n = s.Read(buf, offset + read, count - read);
                if (n <= 0)
                    break;
                read += n;
            }
        }
    }
}
