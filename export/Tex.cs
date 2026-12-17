using System.Collections.Concurrent;
using System.IO.Compression;
using CodeWalker.GameFiles;
using CodeWalker.Utils;

sealed class Img
{
    public int W, H;
    public byte[] Px;
    public Img(int w, int h, byte[] px) { W = w; H = h; Px = px; }
    public Img(int w, int h) : this(w, h, new byte[w * h * 4]) { }

    public Img Half()
    {
        if (W == 1 && H == 1) return this;
        int w = Math.Max(1, W / 2), h = Math.Max(1, H / 2);
        var o = new Img(w, h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                for (int c = 0; c < 4; c++)
                {
                    int sx = Math.Min(2 * x, W - 1), sy = Math.Min(2 * y, H - 1), sx1 = Math.Min(sx + 1, W - 1), sy1 = Math.Min(sy + 1, H - 1);
                    int v = Px[(sy * W + sx) * 4 + c] + Px[(sy * W + sx1) * 4 + c] + Px[(sy1 * W + sx) * 4 + c] + Px[(sy1 * W + sx1) * 4 + c];
                    o.Px[(y * w + x) * 4 + c] = (byte)((v + 2) >> 2);
                }
        return o;
    }

    public Img Fit(int max)
    {
        var i = this;
        while (i.W > max || i.H > max) i = i.Half();
        return i;
    }
}

static class Tex
{
    static readonly ConcurrentDictionary<(Texture, int), Img> cache = new();
    static readonly Img Grey = new(4, 4, Enumerable.Repeat((byte)128, 64).ToArray());

    public static void Trim() => cache.Clear();

    public static Img Get(Texture t, int max)
    {
        if (t == null) return Grey;
        return cache.GetOrAdd((t, max), k =>
        {
            try
            {
                int mip = 0;
                while (mip < t.Levels - 1 && Math.Max(t.Width >> mip, t.Height >> mip) > max) mip++;
                int w = Math.Max(1, t.Width >> mip), h = Math.Max(1, t.Height >> mip);
                var px = DDSIO.GetPixels(t, mip);
                if (px == null || px.Length < w * h * 4) return Grey;
                var o = new byte[w * h * 4];
                for (int i = 0; i < w * h; i++)
                {
                    o[4 * i] = px[4 * i + 2]; o[4 * i + 1] = px[4 * i + 1]; o[4 * i + 2] = px[4 * i]; o[4 * i + 3] = px[4 * i + 3];
                }
                return new Img(w, h, o).Fit(max);
            }
            catch { return Grey; }
        });
    }
}

static class Png
{
    static readonly uint[] crcTable = Enumerable.Range(0, 256).Select(n =>
    {
        uint c = (uint)n;
        for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    static uint Crc(byte[] b, int o, int n)
    {
        uint c = 0xFFFFFFFFu;
        for (int i = o; i < o + n; i++) c = crcTable[(c ^ b[i]) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }

    static void Chunk(Stream s, string type, byte[] data)
    {
        var buf = new byte[data.Length + 4];
        System.Text.Encoding.ASCII.GetBytes(type).CopyTo(buf, 0);
        data.CopyTo(buf, 4);
        Span<byte> be = stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(be, (uint)data.Length);
        s.Write(be);
        s.Write(buf);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(be, Crc(buf, 0, buf.Length));
        s.Write(be);
    }

    public static byte[] Encode(Img img)
    {
        var ms = new MemoryStream();
        ms.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var ihdr = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(0), (uint)img.W);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), (uint)img.H);
        ihdr[8] = 8; ihdr[9] = 6;
        Chunk(ms, "IHDR", ihdr);
        var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Fastest, true))
        {
            for (int y = 0; y < img.H; y++)
            {
                z.WriteByte(0);
                z.Write(img.Px, y * img.W * 4, img.W * 4);
            }
        }
        Chunk(ms, "IDAT", raw.ToArray());
        Chunk(ms, "IEND", Array.Empty<byte>());
        return ms.ToArray();
    }
}

