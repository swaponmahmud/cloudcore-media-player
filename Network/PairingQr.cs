using System.Net;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CloudCoreMediaPlayer;

// Local-only QR Model 2, version 3-L, byte mode. One 55-byte data block and 15 parity bytes.
// A private IPv4 URL and the eight-digit fragment always fit. Nothing is sent to a QR service.
internal static class PairingQr
{
    private const int Size = 29;
    internal static string PairingLink(string url, string code)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var origin) || origin.Scheme != "http" ||
            !IPAddress.TryParse(origin.Host, out var ip) || !LanAddress.Private(ip) ||
            origin.UserInfo != "" || origin.PathAndQuery != "/" || origin.Fragment != "" ||
            code.Length != 8 || !code.All(char.IsAsciiDigit)) throw new ArgumentException("Invalid remote address or pairing code.");
        return origin.GetLeftPart(UriPartial.Authority) + "/#" + code;
    }

    internal static BitmapSource Image(string content)
    {
        const int scale = 5, pixels = (Size + 8) * scale;
        var modules = Encode(content);
        byte[] data = new byte[pixels * pixels];
        Array.Fill(data, (byte)255);
        for (int y = 0; y < Size * scale; y++)
        for (int x = 0; x < Size * scale; x++)
            if (modules[y / scale, x / scale]) data[(y + 4 * scale) * pixels + x + 4 * scale] = 0;
        var result = BitmapSource.Create(pixels, pixels, 96, 96, PixelFormats.Gray8, null, data, pixels);
        result.Freeze();
        return result;
    }

    internal static bool[,] Encode(string text)
    {
        if (text.Length > 53 || text.Any(c => !char.IsAscii(c))) throw new ArgumentException("Remote URL too long.");
        byte[] bytes = new byte[70];
        int count = 0;
        void Append(int value, int bits)
        {
            for (int n = bits - 1; n >= 0; n--, count++)
                bytes[count / 8] |= (byte)(((value >> n) & 1) << (7 - count % 8));
        }
        Append(4, 4);
        Append(text.Length, 8);
        foreach (byte b in Encoding.ASCII.GetBytes(text)) Append(b, 8);
        Append(0, 4);
        for (int n = 0; count < 55 * 8; n++) Append(n % 2 == 0 ? 0xec : 0x11, 8);
        Parity(bytes);

        var matrix = new bool[Size, Size];
        var reserved = new bool[Size, Size];
        void Set(int x, int y, bool dark)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size) return;
            reserved[y, x] = true;
            matrix[y, x] = dark;
        }
        void Target(int cx, int cy, int radius)
        {
            for (int y = -radius; y <= radius; y++)
            for (int x = -radius; x <= radius; x++)
            {
                int ring = Math.Max(Math.Abs(x), Math.Abs(y));
                Set(cx + x, cy + y, radius == 2 ? ring != 1 : ring is not (2 or 4));
            }
        }
        Target(3, 3, 4);
        Target(Size - 4, 3, 4);
        Target(3, Size - 4, 4);
        Target(22, 22, 2);
        for (int i = 8; i < Size - 8; i++)
        {
            Set(i, 6, i % 2 == 0);
            Set(6, i, i % 2 == 0);
        }
        // Encoded format for level L, mask 0.
        for (int i = 0; i < 15; i++)
        {
            bool bit = (0x77c4 & (1 << i)) != 0;
            if (i < 8) Set(8, i < 6 ? i : i + 1, bit);
            else Set(i == 8 ? 7 : 14 - i, 8, bit);
            if (i < 8) Set(Size - 1 - i, 8, bit);
            else Set(8, Size - 15 + i, bit);
        }
        Set(8, Size - 8, true);
        count = 0;
        bool up = true;
        for (int right = Size - 1; right > 0; right -= 2, up = !up)
        {
            if (right == 6) right--;
            for (int row = 0; row < Size; row++)
            for (int col = 0; col < 2; col++)
            {
                int x = right - col, y = up ? Size - 1 - row : row;
                if (reserved[y, x]) continue;
                bool bit = count < 560 && (bytes[count / 8] & (128 >> (count % 8))) != 0;
                matrix[y, x] = bit ^ ((x + y) % 2 == 0);
                count++;
            }
        }
        return matrix;
    }

    private static void Parity(byte[] data)
    {
        static byte Multiply(int a, int b)
        {
            int value = 0;
            for (; b != 0; b >>= 1)
            {
                if ((b & 1) != 0) value ^= a;
                a <<= 1;
                if (a > 255) a ^= 0x11d;
            }
            return (byte)value;
        }
        byte[] generator = new byte[16];
        generator[0] = 1;
        int root = 1;
        for (int i = 0; i < 15; i++)
        {
            for (int j = i + 1; j > 0; j--) generator[j] ^= Multiply(generator[j - 1], root);
            root = Multiply(root, 2);
        }
        var remainder = (byte[])data.Clone();
        for (int i = 0; i < 55; i++)
        {
            byte digit = remainder[i];
            for (int j = 0; j < generator.Length; j++)
                remainder[i + j] ^= Multiply(generator[j], digit);
        }
        Array.Copy(remainder, 55, data, 55, 15);
    }
}
