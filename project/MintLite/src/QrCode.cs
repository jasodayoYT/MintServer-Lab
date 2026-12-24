using System;
using System.Collections.Generic;
using System.Text;

namespace MintLite
{
    /// <summary>QRコード(バイトモード・誤り訂正レベルM・型番1〜40)。ネットに何も送らずに、この端末だけで作る。</summary>
    static class QrCode
    {
        // 型番ごとの「1ブロックあたりの訂正語数」と「ブロック数」(レベルM)
        static readonly int[] EccPerBlock = { 0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28 };
        static readonly int[] Blocks = { 0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49 };

        /// <summary>[x, y] が true なら黒。長すぎて入らなければ null。</summary>
        public static bool[,] Encode(string text)
        {
            byte[] data = Encoding.UTF8.GetBytes(text ?? "");
            int ver = 0, capacity = 0;
            for (int v = 1; v <= 40 && ver == 0; v++)
            {
                capacity = RawModules(v) / 8 - EccPerBlock[v] * Blocks[v];
                if (4 + (v < 10 ? 8 : 16) + data.Length * 8 <= capacity * 8) ver = v;
            }
            if (ver == 0) return null;

            var bits = new List<bool>();
            Action<int, int> put = (value, len) => { for (int i = len - 1; i >= 0; i--) bits.Add(((value >> i) & 1) != 0); };
            put(4, 4);
            put(data.Length, ver < 10 ? 8 : 16);
            foreach (byte b in data) put(b, 8);
            put(0, Math.Min(4, capacity * 8 - bits.Count));
            put(0, (8 - bits.Count % 8) % 8);
            for (int pad = 0xEC; bits.Count < capacity * 8; pad ^= 0xEC ^ 0x11) put(pad, 8);
            var code = new byte[capacity];
            for (int i = 0; i < bits.Count; i++) if (bits[i]) code[i >> 3] |= (byte)(0x80 >> (i & 7));

            int size = ver * 4 + 17;
            var m = new bool[size, size];
            var fixedM = new bool[size, size];
            DrawPatterns(m, fixedM, ver);
            DrawData(m, fixedM, AddEcc(code, ver));

            int best = 0, bestScore = int.MaxValue;
            for (int mask = 0; mask < 8; mask++)
            {
                ApplyMask(m, fixedM, mask);
                DrawFormat(m, fixedM, mask);
                int score = Penalty(m);
                if (score < bestScore) { best = mask; bestScore = score; }
                ApplyMask(m, fixedM, mask); // もう一度かけると元に戻る
            }
            ApplyMask(m, fixedM, best);
            DrawFormat(m, fixedM, best);
            return m;
        }

        static int RawModules(int ver)
        {
            int result = (16 * ver + 128) * ver + 64;
            if (ver >= 2)
            {
                int n = ver / 7 + 2;
                result -= (25 * n - 10) * n - 55;
                if (ver >= 7) result -= 36;
            }
            return result;
        }

        static void Set(bool[,] m, bool[,] f, int x, int y, bool dark)
        {
            m[x, y] = dark;
            f[x, y] = true;
        }

        static void DrawPatterns(bool[,] m, bool[,] f, int ver)
        {
            int size = m.GetLength(0);
            for (int i = 0; i < size; i++) { Set(m, f, 6, i, i % 2 == 0); Set(m, f, i, 6, i % 2 == 0); }
            foreach (var c in new[] { new[] { 3, 3 }, new[] { size - 4, 3 }, new[] { 3, size - 4 } })
                for (int dy = -4; dy <= 4; dy++)
                    for (int dx = -4; dx <= 4; dx++)
                    {
                        int x = c[0] + dx, y = c[1] + dy, d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                        if (x >= 0 && x < size && y >= 0 && y < size) Set(m, f, x, y, d != 2 && d != 4);
                    }

            var pos = AlignPositions(ver);
            int n = pos.Length;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    if ((i == 0 && j == 0) || (i == 0 && j == n - 1) || (i == n - 1 && j == 0)) continue;
                    for (int dy = -2; dy <= 2; dy++)
                        for (int dx = -2; dx <= 2; dx++)
                            Set(m, f, pos[i] + dx, pos[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                }

            DrawFormat(m, f, 0); // 場所を確保する
            if (ver >= 7)
            {
                int rem = ver;
                for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
                int bits = (ver << 12) | rem;
                for (int i = 0; i < 18; i++)
                {
                    bool bit = ((bits >> i) & 1) != 0;
                    int a = size - 11 + i % 3, b = i / 3;
                    Set(m, f, a, b, bit);
                    Set(m, f, b, a, bit);
                }
            }
        }

        static int[] AlignPositions(int ver)
        {
            if (ver == 1) return new int[0];
            int n = ver / 7 + 2;
            int step = ver == 32 ? 26 : (ver * 4 + n * 2 + 1) / (n * 2 - 2) * 2;
            var r = new int[n];
            r[0] = 6;
            for (int i = n - 1, p = ver * 4 + 10; i >= 1; i--, p -= step) r[i] = p;
            return r;
        }

        static void DrawFormat(bool[,] m, bool[,] f, int mask)
        {
            int size = m.GetLength(0);
            int data = mask; // レベルMの形式ビットは 00
            int rem = data;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = ((data << 10) | rem) ^ 0x5412;
            Func<int, bool> bit = i => ((bits >> i) & 1) != 0;
            for (int i = 0; i <= 5; i++) Set(m, f, 8, i, bit(i));
            Set(m, f, 8, 7, bit(6));
            Set(m, f, 8, 8, bit(7));
            Set(m, f, 7, 8, bit(8));
            for (int i = 9; i < 15; i++) Set(m, f, 14 - i, 8, bit(i));
            for (int i = 0; i < 8; i++) Set(m, f, size - 1 - i, 8, bit(i));
            for (int i = 8; i < 15; i++) Set(m, f, 8, size - 15 + i, bit(i));
            Set(m, f, 8, size - 8, true);
        }

        static byte[] AddEcc(byte[] data, int ver)
        {
            int blocks = Blocks[ver], eccLen = EccPerBlock[ver], raw = RawModules(ver) / 8;
            int shortBlocks = blocks - raw % blocks, shortLen = raw / blocks;
            var divisor = Divisor(eccLen);
            var list = new List<byte[]>();
            for (int i = 0, k = 0; i < blocks; i++)
            {
                int len = shortLen - eccLen + (i < shortBlocks ? 0 : 1);
                var dat = new byte[len];
                Array.Copy(data, k, dat, 0, len);
                k += len;
                var block = new byte[shortLen + 1];
                Array.Copy(dat, block, len);
                var ecc = Remainder(dat, divisor);
                Array.Copy(ecc, 0, block, block.Length - eccLen, eccLen);
                list.Add(block);
            }
            var result = new List<byte>(raw);
            for (int i = 0; i < shortLen + 1; i++)
                for (int j = 0; j < blocks; j++)
                    if (i != shortLen - eccLen || j >= shortBlocks) result.Add(list[j][i]);
            return result.ToArray();
        }

        static int Multiply(int x, int y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return z & 0xFF;
        }

        static byte[] Divisor(int degree)
        {
            var result = new byte[degree];
            result[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    result[j] = (byte)Multiply(result[j], root);
                    if (j + 1 < degree) result[j] ^= result[j + 1];
                }
                root = Multiply(root, 2);
            }
            return result;
        }

        static byte[] Remainder(byte[] data, byte[] divisor)
        {
            var result = new byte[divisor.Length];
            foreach (byte b in data)
            {
                int factor = b ^ result[0];
                Array.Copy(result, 1, result, 0, result.Length - 1);
                result[result.Length - 1] = 0;
                for (int i = 0; i < result.Length; i++) result[i] ^= (byte)Multiply(divisor[i], factor);
            }
            return result;
        }

        static void DrawData(bool[,] m, bool[,] f, byte[] data)
        {
            int size = m.GetLength(0), i = 0;
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < size; vert++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? size - 1 - vert : vert;
                        if (!f[x, y] && i < data.Length * 8)
                        {
                            m[x, y] = ((data[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                            i++;
                        }
                    }
            }
        }

        static void ApplyMask(bool[,] m, bool[,] f, int mask)
        {
            int size = m.GetLength(0);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    bool invert;
                    switch (mask)
                    {
                        case 0: invert = (x + y) % 2 == 0; break;
                        case 1: invert = y % 2 == 0; break;
                        case 2: invert = x % 3 == 0; break;
                        case 3: invert = (x + y) % 3 == 0; break;
                        case 4: invert = (x / 3 + y / 2) % 2 == 0; break;
                        case 5: invert = x * y % 2 + x * y % 3 == 0; break;
                        case 6: invert = (x * y % 2 + x * y % 3) % 2 == 0; break;
                        default: invert = ((x + y) % 2 + x * y % 3) % 2 == 0; break;
                    }
                    if (invert && !f[x, y]) m[x, y] = !m[x, y];
                }
        }

        /// <summary>読み取りにくさの点数(小さいマスクを選ぶ)</summary>
        static int Penalty(bool[,] m)
        {
            int size = m.GetLength(0), score = 0, dark = 0;
            for (int dir = 0; dir < 2; dir++)
                for (int a = 0; a < size; a++)
                {
                    int run = 0, window = 0;
                    bool last = false;
                    for (int b = 0; b < size; b++)
                    {
                        bool v = dir == 0 ? m[b, a] : m[a, b];
                        if (b > 0 && v == last) { run++; if (run == 5) score += 3; else if (run > 5) score++; }
                        else { run = 1; last = v; }
                        window = ((window << 1) | (v ? 1 : 0)) & 0x7FF;
                        if (b >= 10 && (window == 0x5D0 || window == 0x05D)) score += 40;
                    }
                }
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    if (m[x, y]) dark++;
                    if (x + 1 < size && y + 1 < size && m[x, y] == m[x + 1, y] && m[x, y] == m[x, y + 1] && m[x, y] == m[x + 1, y + 1]) score += 3;
                }
            score += Math.Abs(dark * 20 - size * size * 10) / (size * size) * 10;
            return score;
        }
    }
}
