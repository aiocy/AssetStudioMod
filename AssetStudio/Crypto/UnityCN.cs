using System;
using System.Security.Cryptography;
using System.Text;

namespace AssetStudio
{
    public sealed class UnityCN
    {
        private static readonly byte[] StandardSignatureBytes = Encoding.ASCII.GetBytes("#$unity3dchina!@");

        private readonly byte[] _index = new byte[16];
        private readonly byte[] _sub = new byte[16];

        private UnityCN(byte[] index, byte[] sub)
        {
            Buffer.BlockCopy(index, 0, _index, 0, 16);
            Buffer.BlockCopy(sub, 0, _sub, 0, 16);
        }

        public static bool TryParseKey16(string input, out byte[] bytes)
        {
            bytes = null;
            if (string.IsNullOrEmpty(input))
                return false;

            if (input.Length == 16)
            {
                var utf8 = Encoding.UTF8.GetBytes(input);
                if (utf8.Length == 16)
                {
                    bytes = utf8;
                    return true;
                }
            }

            var trimmed = input.Trim();
            if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                trimmed = trimmed.Substring(2);

            if (trimmed.Length == 32 && TryDecodeHex(trimmed, out var hexBytes))
            {
                bytes = hexBytes;
                return true;
            }

            var rawUtf8 = Encoding.UTF8.GetBytes(trimmed);
            if (rawUtf8.Length == 16)
            {
                bytes = rawUtf8;
                return true;
            }

            return false;
        }

        public static bool TryCreate(
            EndianBinaryReader reader,
            byte[] decryptKey,
            byte[] expectedSignature,
            out UnityCN cipher)
        {
            cipher = null;
            if (decryptKey == null || decryptKey.Length != 16)
                return false;

            if (reader.Position + 66 > reader.BaseStream.Length)
                return false;

            var infoBytes = reader.ReadBytes(16);
            var infoKey = reader.ReadBytes(16);
            reader.Position += 1;

            var sigBytes = reader.ReadBytes(16);
            var sigKey = reader.ReadBytes(16);
            reader.Position += 1;

            using (var aes = Aes.Create())
            {
                aes.Mode = CipherMode.ECB;
                aes.Padding = PaddingMode.None;
                aes.Key = decryptKey;

                using (var encryptor = aes.CreateEncryptor())
                {
                    XorWithAesBlock(encryptor, sigKey, sigBytes);
                    if (expectedSignature != null && expectedSignature.Length == 16)
                    {
                        if (!BytesEqual16(sigBytes, expectedSignature) && !BytesEqual16(sigBytes, StandardSignatureBytes))
                            return false;
                    }

                    XorWithAesBlock(encryptor, infoKey, infoBytes);
                }
            }

            var index = new byte[16];
            var sub = new byte[16];
            for (var i = 0; i < 8; i++)
            {
                index[2 * i] = (byte)(infoBytes[i] >> 4);
                index[2 * i + 1] = (byte)(infoBytes[i] & 0xF);
            }

            for (var i = 0; i < 4; i++)
            {
                var b0 = infoBytes[8 + 2 * i];
                var b1 = infoBytes[8 + 2 * i + 1];
                sub[i] = (byte)(b0 >> 4);
                sub[4 + i] = (byte)(b0 & 0xF);
                sub[8 + i] = (byte)(b1 >> 4);
                sub[12 + i] = (byte)(b1 & 0xF);
            }

            cipher = new UnityCN(index, sub);
            return true;
        }

        public void DecryptBlock(byte[] bytes, int size, int blockIndex)
        {
            var offset = 0;
            var seqIndex = blockIndex;
            while (offset < size)
            {
                var bIdx = seqIndex++;
                var token = DecryptByte(bytes, ref offset, ref bIdx);
                var litLen = token >> 4;
                if (litLen == 0xF)
                {
                    int ext;
                    do
                    {
                        if (offset >= size)
                            return;
                        ext = DecryptByte(bytes, ref offset, ref bIdx);
                        litLen += ext;
                    } while (ext == 0xFF);
                }

                offset += litLen;
                if (offset >= size)
                    break;

                DecryptByte(bytes, ref offset, ref bIdx);
                if (offset >= size)
                    break;
                DecryptByte(bytes, ref offset, ref bIdx);

                if ((token & 0xF) == 0xF)
                {
                    int ext;
                    do
                    {
                        if (offset >= size)
                            return;
                        ext = DecryptByte(bytes, ref offset, ref bIdx);
                    } while (ext == 0xFF);
                }
            }
        }

        private int DecryptByte(byte[] bytes, ref int offset, ref int index)
        {
            var r9 = _sub[((index >> 2) & 3) + 4]
                   + _sub[index & 3]
                   + _sub[((index >> 4) & 3) + 8]
                   + _sub[((index >> 6) & 3) + 12];
            var cur = bytes[offset];
            var dec = (byte)(((_index[cur & 0xF] - r9) & 0xF) | (((_index[cur >> 4] - r9) & 0xF) << 4));
            bytes[offset] = dec;
            offset++;
            index++;
            return dec;
        }

        private static void XorWithAesBlock(ICryptoTransform encryptor, byte[] keyBlock, byte[] dataBlock)
        {
            var enc = new byte[16];
            encryptor.TransformBlock(keyBlock, 0, 16, enc, 0);
            for (var i = 0; i < 16; i++)
            {
                dataBlock[i] ^= enc[i];
            }
        }

        private static bool BytesEqual16(byte[] a, byte[] b)
        {
            for (var i = 0; i < 16; i++)
            {
                if (a[i] != b[i])
                    return false;
            }
            return true;
        }

        private static bool TryDecodeHex(string hex, out byte[] bytes)
        {
            bytes = new byte[hex.Length / 2];
            for (var i = 0; i < bytes.Length; i++)
            {
                var hi = HexVal(hex[2 * i]);
                var lo = HexVal(hex[2 * i + 1]);
                if (hi < 0 || lo < 0)
                {
                    bytes = null;
                    return false;
                }
                bytes[i] = (byte)((hi << 4) | lo);
            }
            return true;
        }

        private static int HexVal(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }
    }
}
