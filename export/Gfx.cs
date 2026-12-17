using System.Globalization;
using System.IO.Compression;
using System.Text;

sealed class Gfx
{
    public record struct Matrix(double A, double B, double C, double D, double Tx, double Ty)
    {
        public static readonly Matrix Identity = new(1, 0, 0, 1, 0, 0);
        public (double x, double y) Apply(double x, double y) => (A * x + C * y + Tx, B * x + D * y + Ty);
        public Matrix Then(Matrix o) => new(o.A * A + o.C * B, o.B * A + o.D * B, o.A * C + o.C * D, o.B * C + o.D * D, o.A * Tx + o.C * Ty + o.Tx, o.B * Tx + o.D * Ty + o.Ty);
        public string Svg => $"matrix({N(A)} {N(B)} {N(C)} {N(D)} {N(Tx)} {N(Ty)})";
    }

    public static string N(double v) => Math.Round(v, 3).ToString(CultureInfo.InvariantCulture);

    public abstract record Paint;
    public record Solid(string Color, double Alpha) : Paint;
    public record Bitmap(int Id, Matrix M) : Paint;
    public record Gradient(bool Radial, Matrix M, List<(double ratio, string color, double alpha)> Stops) : Paint;

    public record Edge(double X0, double Y0, double Cx, double Cy, double X1, double Y1, bool Curve)
    {
        public Edge Reverse() => new(X1, Y1, Cx, Cy, X0, Y0, Curve);
    }

    public record Shape(double X0, double Y0, double X1, double Y1, List<(Paint paint, List<Edge> edges)> Fills, List<(double width, Solid paint, List<Edge> edges)> Lines);
    public record Place(int Id, Matrix M);
    public record Image(string File, int W, int H);

    public readonly Dictionary<string, int> Exports = new();
    public readonly Dictionary<int, Shape> Shapes = new();
    public readonly Dictionary<int, List<Place>> Sprites = new();
    public readonly Dictionary<int, Image> Images = new();
    public record Text(double X0, double Y0, double X1, double Y1, double Height, string Color, int Align, string Value);
    public readonly Dictionary<int, Text> Texts = new();
    public readonly HashSet<int> StaticTexts = new();

    sealed class Bits
    {
        readonly byte[] b;
        public int Pos;
        int bit;
        public Bits(byte[] b, int pos) { this.b = b; Pos = pos; }
        public void Align() { if (bit != 0) { bit = 0; Pos++; } }
        public uint U(int n)
        {
            uint v = 0;
            for (int i = 0; i < n; i++)
            {
                v = (v << 1) | (uint)((b[Pos] >> (7 - bit)) & 1);
                if (++bit == 8) { bit = 0; Pos++; }
            }
            return v;
        }
        public int S(int n)
        {
            if (n == 0) return 0;
            var v = U(n);
            return (v & (1u << (n - 1))) != 0 ? (int)(v | (~0u << n)) : (int)v;
        }
        public byte U8() { Align(); return b[Pos++]; }
        public ushort U16() { Align(); var v = BitConverter.ToUInt16(b, Pos); Pos += 2; return v; }
        public (string color, double alpha) Color(bool rgba)
        {
            Align();
            var c = $"#{b[Pos]:x2}{b[Pos + 1]:x2}{b[Pos + 2]:x2}";
            double a = rgba ? b[Pos + 3] / 255.0 : 1;
            Pos += rgba ? 4 : 3;
            return (c, a);
        }
    }

    static Matrix ReadMatrix(Bits r)
    {
        r.Align();
        double a = 1, d = 1, bb = 0, c = 0;
        if (r.U(1) == 1) { int n = (int)r.U(5); a = r.S(n) / 65536.0; d = r.S(n) / 65536.0; }
        if (r.U(1) == 1) { int n = (int)r.U(5); bb = r.S(n) / 65536.0; c = r.S(n) / 65536.0; }
        int t = (int)r.U(5);
        double tx = r.S(t), ty = r.S(t);
        r.Align();
        return new Matrix(a, bb, c, d, tx, ty);
    }

    static (double, double, double, double) ReadRect(Bits r)
    {
        r.Align();
        int n = (int)r.U(5);
        double x0 = r.S(n), x1 = r.S(n), y0 = r.S(n), y1 = r.S(n);
        r.Align();
        return (x0, y0, x1, y1);
    }

    public Gfx(byte[] file)
    {
        var sig = Encoding.ASCII.GetString(file, 0, 3);
        byte[] body;
        if (sig == "CFX" || sig == "CWS")
        {
            using var z = new ZLibStream(new MemoryStream(file, 8, file.Length - 8), CompressionMode.Decompress);
            var ms = new MemoryStream();
            z.CopyTo(ms);
            body = ms.ToArray();
        }
        else body = file[8..];
        int nbits = body[0] >> 3;
        Tags(body, (5 + nbits * 4 + 7) / 8 + 4, body.Length, null);
    }

    void Tags(byte[] b, int pos, int end, List<Place> sprite)
    {
        while (pos + 2 <= end)
        {
            int head = BitConverter.ToUInt16(b, pos);
            pos += 2;
            int code = head >> 6, len = head & 0x3F;
            if (len == 0x3F) { len = BitConverter.ToInt32(b, pos); pos += 4; }
            if (code == 0 || pos + len > end) return;
            try { Tag(b, code, pos, len, sprite); } catch (Exception) { }
            pos += len;
        }
    }

    static List<Paint> ReadFills(Bits r, int code)
    {
        bool rgba = code == 32 || code == 83;
        int count = r.U8();
        if (count == 0xFF && code != 2) count = r.U16();
        var fills = new List<Paint>();
        for (int i = 0; i < count; i++)
        {
            int type = r.U8();
            if (type == 0x00) { var (c, a) = r.Color(rgba); fills.Add(new Solid(c, a)); }
            else if (type == 0x10 || type == 0x12 || type == 0x13)
            {
                var m = ReadMatrix(r);
                int g = r.U8() & 0x0F;
                var stops = new List<(double, string, double)>();
                for (int k = 0; k < g; k++) { double ratio = r.U8() / 255.0; var (c, a) = r.Color(rgba); stops.Add((ratio, c, a)); }
                if (type == 0x13) r.U16();
                fills.Add(new Gradient(type != 0x10, m, stops));
            }
            else if (type >= 0x40 && type <= 0x43) { int id = r.U16(); fills.Add(new Bitmap(id, ReadMatrix(r))); }
            else throw new InvalidDataException($"fill {type}");
        }
        return fills;
    }

    static List<(double, Solid)> ReadLines(Bits r, int code)
    {
        bool rgba = code == 32 || code == 83;
        int count = r.U8();
        if (count == 0xFF) count = r.U16();
        var lines = new List<(double, Solid)>();
        for (int i = 0; i < count; i++)
        {
            double width = r.U16();
            if (code == 83)
            {
                r.U(2); int join = (int)r.U(2); int hasFill = (int)r.U(1); r.U(1); r.U(1); r.U(1); r.U(5); r.U(1); r.U(2);
                if (join == 2) r.U16();
                if (hasFill == 1) { var f = ReadFills1(r, code); lines.Add((width, f as Solid ?? new Solid("#ffffff", 1))); }
                else { var (c, a) = r.Color(true); lines.Add((width, new Solid(c, a))); }
            }
            else { var (c, a) = r.Color(rgba); lines.Add((width, new Solid(c, a))); }
        }
        return lines;
    }

    static Paint ReadFills1(Bits r, int code)
    {
        bool rgba = code == 32 || code == 83;
        int type = r.U8();
        if (type == 0x00) { var (c, a) = r.Color(rgba); return new Solid(c, a); }
        if (type == 0x10 || type == 0x12 || type == 0x13)
        {
            ReadMatrix(r);
            int g = r.U8() & 0x0F;
            string first = "#ffffff";
            for (int k = 0; k < g; k++) { r.U8(); var (c, _) = r.Color(rgba); if (k == 0) first = c; }
            if (type == 0x13) r.U16();
            return new Solid(first, 1);
        }
        r.U16();
        ReadMatrix(r);
        return null;
    }

    Shape ReadShape(Bits r, int code)
    {
        var (x0, y0, x1, y1) = ReadRect(r);
        if (code == 83) { ReadRect(r); r.U8(); }
        var fills = ReadFills(r, code);
        var lines = ReadLines(r, code);
        var fillEdges = new List<(Paint, List<Edge>)>();
        var lineEdges = new List<(double, Solid, List<Edge>)>();
        var fillMap = new Dictionary<int, List<Edge>>();
        var lineMap = new Dictionary<int, List<Edge>>();
        void Flush()
        {
            foreach (var (i, e) in fillMap) if (i >= 1 && i <= fills.Count) fillEdges.Add((fills[i - 1], e));
            foreach (var (i, e) in lineMap) if (i >= 1 && i <= lines.Count) lineEdges.Add((lines[i - 1].Item1, lines[i - 1].Item2, e));
            fillMap = new(); lineMap = new();
        }
        r.Align();
        int fillBits = (int)r.U(4), lineBits = (int)r.U(4);
        int f0 = 0, f1 = 0, ln = 0;
        double x = 0, y = 0;
        void Add(Edge e)
        {
            if (f1 > 0) { if (!fillMap.TryGetValue(f1, out var l)) fillMap[f1] = l = new(); l.Add(e); }
            if (f0 > 0) { if (!fillMap.TryGetValue(f0, out var l)) fillMap[f0] = l = new(); l.Add(e.Reverse()); }
            if (ln > 0) { if (!lineMap.TryGetValue(ln, out var l)) lineMap[ln] = l = new(); l.Add(e); }
        }
        while (true)
        {
            if (r.U(1) == 0)
            {
                int flags = (int)r.U(5);
                if (flags == 0) break;
                if ((flags & 1) != 0) { int n = (int)r.U(5); x = r.S(n); y = r.S(n); }
                if ((flags & 2) != 0) f0 = (int)r.U(fillBits);
                if ((flags & 4) != 0) f1 = (int)r.U(fillBits);
                if ((flags & 8) != 0) ln = (int)r.U(lineBits);
                if ((flags & 16) != 0)
                {
                    Flush();
                    fills = ReadFills(r, code);
                    lines = ReadLines(r, code);
                    r.Align();
                    fillBits = (int)r.U(4); lineBits = (int)r.U(4);
                    f0 = f1 = ln = 0;
                }
            }
            else if (r.U(1) == 1)
            {
                int n = (int)r.U(4) + 2;
                double dx = 0, dy = 0;
                if (r.U(1) == 1) { dx = r.S(n); dy = r.S(n); }
                else if (r.U(1) == 1) dy = r.S(n);
                else dx = r.S(n);
                Add(new Edge(x, y, 0, 0, x + dx, y + dy, false));
                x += dx; y += dy;
            }
            else
            {
                int n = (int)r.U(4) + 2;
                double cx = x + r.S(n), cy = y + r.S(n);
                double ax = cx + r.S(n), ay = cy + r.S(n);
                Add(new Edge(x, y, cx, cy, ax, ay, true));
                x = ax; y = ay;
            }
        }
        Flush();
        return new Shape(x0, y0, x1, y1, fillEdges, lineEdges);
    }

    void Tag(byte[] b, int code, int pos, int len, List<Place> sprite)
    {
        var r = new Bits(b, pos);
        switch (code)
        {
            case 56:
            {
                int n = r.U16();
                for (int i = 0; i < n; i++)
                {
                    int id = r.U16();
                    int s = r.Pos;
                    while (b[r.Pos] != 0) r.Pos++;
                    Exports[Encoding.UTF8.GetString(b, s, r.Pos - s)] = id;
                    r.Pos++;
                }
                break;
            }
            case 39:
            {
                int id = r.U16();
                var list = new List<Place>();
                Sprites[id] = list;
                Tags(b, pos + 4, pos + len, list);
                break;
            }
            case 26:
            case 70:
            {
                if (sprite == null) break;
                int flags = r.U8();
                int flags2 = code == 70 ? r.U8() : 0;
                r.U16();
                if (code == 70 && (flags2 & 0x08) != 0) { while (b[r.Pos] != 0) r.Pos++; r.Pos++; }
                if ((flags & 0x02) == 0) break;
                int id = r.U16();
                var m = (flags & 0x04) != 0 ? ReadMatrix(r) : Matrix.Identity;
                sprite.Add(new Place(id, m));
                break;
            }
            case 2:
            case 22:
            case 32:
            case 83:
            {
                int id = r.U16();
                Shapes[id] = ReadShape(r, code);
                break;
            }
            case 11:
            case 33:
                StaticTexts.Add(r.U16());
                break;
            case 37:
            {
                int id = r.U16();
                var (x0, y0, x1, y1) = ReadRect(r);
                int f1 = r.U8(), f2 = r.U8();
                if ((f1 & 0x01) != 0) r.U16();
                if ((f2 & 0x80) != 0) { while (b[r.Pos] != 0) r.Pos++; r.Pos++; }
                double height = (f1 & 0x01) != 0 ? r.U16() : 240;
                var color = (f1 & 0x04) != 0 ? r.Color(true) : ("#ffffff", 1.0);
                if ((f1 & 0x02) != 0) r.U16();
                int align = 0;
                if ((f2 & 0x20) != 0) { align = r.U8(); r.U16(); r.U16(); r.U16(); r.U16(); }
                while (b[r.Pos] != 0) r.Pos++;
                r.Pos++;
                string text = "";
                if ((f1 & 0x80) != 0) { int s = r.Pos; while (b[r.Pos] != 0) r.Pos++; text = Encoding.UTF8.GetString(b, s, r.Pos - s); }
                Texts[id] = new Text(x0, y0, x1, y1, height, color.Item1, align, text);
                break;
            }
            case 1009:
            {
                int id = (int)BitConverter.ToUInt32(b, pos);
                int w = BitConverter.ToUInt16(b, pos + 6), h = BitConverter.ToUInt16(b, pos + 8);
                int p = pos + 10;
                int nl = b[p++];
                p += nl;
                int fl = b[p++];
                Images[id] = new Image(Encoding.ASCII.GetString(b, p, fl), w, h);
                break;
            }
            case 1001:
            {
                int id = BitConverter.ToUInt16(b, pos);
                int w = BitConverter.ToUInt16(b, pos + 4), h = BitConverter.ToUInt16(b, pos + 6);
                int p = pos + 8;
                int nl = b[p++];
                p += nl;
                int fl = b[p++];
                Images[id] = new Image(Encoding.ASCII.GetString(b, p, fl), w, h);
                break;
            }
        }
    }

    public IEnumerable<(Shape shape, Text text, Matrix m)> Resolve(int id, Matrix m, int depth = 0)
    {
        if (depth > 8) yield break;
        if (Shapes.TryGetValue(id, out var s)) { yield return (s, null, m); yield break; }
        if (Texts.TryGetValue(id, out var t)) { if (t.Value.Trim().Length > 0) yield return (null, t, m); yield break; }
        if (!Sprites.TryGetValue(id, out var list)) yield break;
        foreach (var p in list)
            foreach (var r in Resolve(p.Id, p.M.Then(m), depth + 1)) yield return r;
    }
}
