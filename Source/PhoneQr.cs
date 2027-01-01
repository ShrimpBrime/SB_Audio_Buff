using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;

namespace SBAB
{
    // QR Model 2, fixed version 4, error correction M, byte mode.
    // The longest possible PhoneAudioServer IPv4 URL is 46 ASCII bytes;
    // version 4-M has 62 bytes of byte-mode payload capacity.
    // No network calls, native DLLs or external runtime dependencies.
    internal static class PhoneQr
    {
        internal const int Size = 33;
        private const int DataWords = 64;
        private const int BlockWords = 32;
        private const int EccWords = 18;

        internal static Bitmap Create(string url)
        {
            byte[] codewords = Encode(url);
            bool[,] best = null;
            int bestScore = int.MaxValue;
            for (int mask = 0; mask < 8; mask++)
            {
                bool[,] matrix = Matrix(codewords, mask);
                int score = Penalty(matrix);
                if (score < bestScore) { bestScore = score; best = matrix; }
            }
            return Render(best);
        }

        // Deterministic matrix entry point used by the Windows reference-vector test.
        internal static bool[,] EncodeMatrix(string text, int mask)
        {
            if (mask < 0 || mask > 7) throw new ArgumentOutOfRangeException("mask");
            return Matrix(Encode(text), mask);
        }

        private static void Append(List<int> bits, int value, int count)
        {
            for (int i = count - 1; i >= 0; i--) bits.Add((value >> i) & 1);
        }

        private static byte[] Encode(string text)
        {
            if (text == null) throw new ArgumentNullException("text");
            foreach (char c in text) if (c > 127) throw new ArgumentException("QR payload must be ASCII.");
            byte[] payload = Encoding.ASCII.GetBytes(text);
            if (payload.Length > 62) throw new ArgumentException("Phone URL exceeds QR capacity.");
            var bits = new List<int>(DataWords * 8);
            Append(bits, 4, 4); // byte mode
            Append(bits, payload.Length, 8);
            foreach (byte b in payload) Append(bits, b, 8);
            Append(bits, 0, Math.Min(4, DataWords * 8 - bits.Count));
            while (bits.Count % 8 != 0) bits.Add(0);

            var data = new byte[DataWords];
            int used = bits.Count / 8;
            for (int i = 0; i < bits.Count; i++) data[i / 8] |= (byte)(bits[i] << (7 - i % 8));
            for (int i = used; i < DataWords; i++) data[i] = (byte)((i - used) % 2 == 0 ? 0xEC : 0x11);

            // Version 4-M: two equal RS blocks, each 32 data + 18 parity words.
            byte[] a = new byte[BlockWords], bBlock = new byte[BlockWords];
            Array.Copy(data, 0, a, 0, BlockWords);
            Array.Copy(data, BlockWords, bBlock, 0, BlockWords);
            byte[] parityA = Parity(a), parityB = Parity(bBlock);
            var result = new byte[2 * (BlockWords + EccWords)];
            for (int i = 0; i < BlockWords; i++) { result[2 * i] = a[i]; result[2 * i + 1] = bBlock[i]; }
            for (int i = 0; i < EccWords; i++)
            {
                result[DataWords + 2 * i] = parityA[i];
                result[DataWords + 2 * i + 1] = parityB[i];
            }
            return result;
        }

        private static byte Multiply(int a, int b)
        {
            int result = 0;
            while (b != 0)
            {
                if ((b & 1) != 0) result ^= a;
                a <<= 1;
                if ((a & 0x100) != 0) a ^= 0x11D;
                b >>= 1;
            }
            return (byte)result;
        }

        private static byte[] Parity(byte[] data)
        {
            // Construct the monic generator polynomial over GF(256).
            var generator = new byte[EccWords + 1];
            generator[0] = 1;
            int root = 1;
            for (int i = 0; i < EccWords; i++)
            {
                for (int j = i + 1; j >= 1; j--) generator[j] ^= Multiply(generator[j - 1], root);
                root = Multiply(root, 2);
            }
            var rem = new byte[EccWords];
            foreach (byte word in data)
            {
                int factor = word ^ rem[0];
                for (int j = 0; j < EccWords; j++)
                {
                    byte next = j + 1 < EccWords ? rem[j + 1] : (byte)0;
                    rem[j] = (byte)(next ^ Multiply(generator[j + 1], factor));
                }
            }
            return rem;
        }

        private static void Set(bool[,] matrix, bool[,] reserved, int x, int y, bool value)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size) return;
            matrix[x, y] = value;
            reserved[x, y] = true;
        }

        private static void Finder(bool[,] matrix, bool[,] reserved, int cx, int cy)
        {
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int distance = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    Set(matrix, reserved, cx + dx, cy + dy, distance != 2 && distance != 4);
                }
        }

        private static bool Bit(int value, int i) { return ((value >> i) & 1) != 0; }

        private static void Format(bool[,] matrix, bool[,] reserved, int mask)
        {
            // Error correction M uses format field 00. Add BCH(15,5), then XOR the format mask.
            int rem = mask;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ (((rem >> 9) & 1) * 0x537);
            int format = ((mask << 10) | rem) ^ 0x5412;
            for (int i = 0; i <= 5; i++) Set(matrix, reserved, 8, i, Bit(format, i));
            Set(matrix, reserved, 8, 7, Bit(format, 6));
            Set(matrix, reserved, 8, 8, Bit(format, 7));
            Set(matrix, reserved, 7, 8, Bit(format, 8));
            for (int i = 9; i < 15; i++) Set(matrix, reserved, 14 - i, 8, Bit(format, i));
            for (int i = 0; i < 8; i++) Set(matrix, reserved, Size - 1 - i, 8, Bit(format, i));
            for (int i = 8; i < 15; i++) Set(matrix, reserved, 8, Size - 15 + i, Bit(format, i));
            Set(matrix, reserved, 8, Size - 8, true);
        }

        private static bool Mask(int mask, int x, int y)
        {
            switch (mask)
            {
                case 0: return (x + y) % 2 == 0;
                case 1: return y % 2 == 0;
                case 2: return x % 3 == 0;
                case 3: return (x + y) % 3 == 0;
                case 4: return (y / 2 + x / 3) % 2 == 0;
                case 5: return x * y % 2 + x * y % 3 == 0;
                case 6: return (x * y % 2 + x * y % 3) % 2 == 0;
                default: return ((x + y) % 2 + x * y % 3) % 2 == 0;
            }
        }

        private static bool[,] Matrix(byte[] codewords, int mask)
        {
            var matrix = new bool[Size, Size];
            var reserved = new bool[Size, Size];
            for (int i = 0; i < Size; i++)
            {
                Set(matrix, reserved, 6, i, i % 2 == 0);
                Set(matrix, reserved, i, 6, i % 2 == 0);
            }
            Finder(matrix, reserved, 3, 3);
            Finder(matrix, reserved, Size - 4, 3);
            Finder(matrix, reserved, 3, Size - 4);
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                    Set(matrix, reserved, 26 + dx, 26 + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            Format(matrix, reserved, mask);

            int position = 0;
            bool up = true;
            for (int right = Size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right--;
                for (int row = 0; row < Size; row++)
                {
                    int y = up ? Size - 1 - row : row;
                    for (int x = right; x >= right - 1; x--)
                    {
                        if (reserved[x, y]) continue;
                        bool value = position < codewords.Length * 8 &&
                            Bit(codewords[position / 8], 7 - position % 8);
                        matrix[x, y] = value ^ Mask(mask, x, y);
                        position++;
                    }
                }
                up = !up;
            }
            if (position != codewords.Length * 8 + 7)
                throw new InvalidOperationException("QR matrix layout mismatch.");
            return matrix;
        }

        private static int Penalty(bool[,] matrix)
        {
            int score = 0, dark = 0;
            for (int axis = 0; axis < 2; axis++)
            {
                for (int line = 0; line < Size; line++)
                {
                    int run = 0, pattern = 0;
                    bool previous = false;
                    for (int i = 0; i < Size; i++)
                    {
                        bool value = axis == 0 ? matrix[i, line] : matrix[line, i];
                        run = i == 0 || value != previous ? 1 : run + 1;
                        if (run == 5) score += 3;
                        else if (run > 5) score++;
                        previous = value;
                        pattern = ((pattern << 1) | (value ? 1 : 0)) & 0x7FF;
                        if (i >= 10 && (pattern == 0x05D || pattern == 0x5D0)) score += 40;
                    }
                }
            }
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    bool value = matrix[x, y];
                    if (value) dark++;
                    if (x + 1 < Size && y + 1 < Size && value == matrix[x + 1, y] &&
                        value == matrix[x, y + 1] && value == matrix[x + 1, y + 1]) score += 3;
                }
            return score + Math.Abs(dark * 20 - Size * Size * 10) / (Size * Size) * 10;
        }

        private static Bitmap Render(bool[,] matrix)
        {
            const int quiet = 4, scale = 5;
            int pixels = (Size + 2 * quiet) * scale;
            var image = new Bitmap(pixels, pixels);
            using (Graphics graphics = Graphics.FromImage(image))
            {
                graphics.Clear(Color.White);
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                        if (matrix[x, y]) graphics.FillRectangle(Brushes.Black,
                            (x + quiet) * scale, (y + quiet) * scale, scale, scale);
            }
            return image;
        }
    }
}
