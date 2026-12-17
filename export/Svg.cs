using System.Text;
using static Gfx;

static class Svg
{
    static string Key(double x, double y) => $"{Math.Round(x)},{Math.Round(y)}";

    public static string Path(List<Edge> edges)
    {
        var byStart = new Dictionary<string, List<int>>();
        for (int i = 0; i < edges.Count; i++)
        {
            var k = Key(edges[i].X0, edges[i].Y0);
            if (!byStart.TryGetValue(k, out var l)) byStart[k] = l = new();
            l.Add(i);
        }
        var used = new bool[edges.Count];
        var sb = new StringBuilder();
        for (int i = 0; i < edges.Count; i++)
        {
            if (used[i]) continue;
            var e = edges[i];
            used[i] = true;
            sb.Append($"M{N(e.X0)} {N(e.Y0)}");
            var startKey = Key(e.X0, e.Y0);
            while (true)
            {
                sb.Append(e.Curve ? $"Q{N(e.Cx)} {N(e.Cy)} {N(e.X1)} {N(e.Y1)}" : $"L{N(e.X1)} {N(e.Y1)}");
                var k = Key(e.X1, e.Y1);
                if (k == startKey) { sb.Append('Z'); break; }
                if (!byStart.TryGetValue(k, out var next)) break;
                int j = next.FirstOrDefault(n => !used[n], -1);
                if (j < 0) break;
                used[j] = true;
                e = edges[j];
            }
        }
        return sb.ToString();
    }

    public static string Build(Gfx gfx, List<(Shape shape, Text text, Matrix m)> parts, string uid, Func<int, (string sheet, int w, int h)?> image)
    {
        var defs = new StringBuilder();
        var body = new StringBuilder();
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        int n = 0;
        foreach (var (shape, text, m) in parts)
        {
            if (text != null)
            {
                foreach (var (x, y) in new[] { m.Apply(text.X0, text.Y0), m.Apply(text.X1, text.Y1) })
                {
                    minX = Math.Min(minX, x); minY = Math.Min(minY, y); maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y);
                }
                var anchor = text.Align == 2 ? "middle" : text.Align == 1 ? "end" : "start";
                var tx = text.Align == 2 ? (text.X0 + text.X1) / 2 : text.Align == 1 ? text.X1 - 40 : text.X0 + 40;
                var value = System.Net.WebUtility.HtmlEncode(text.Value.Trim());
                body.Append($"<text transform=\"{m.Svg}\" x=\"{N(tx)}\" y=\"{N(text.Y0 + 40 + text.Height * 0.9)}\" font-family=\"Arial Narrow, Roboto Condensed, Arial, sans-serif\" font-weight=\"700\" font-size=\"{N(text.Height)}\" text-anchor=\"{anchor}\" fill=\"{text.Color}\">{value}</text>");
                continue;
            }
            foreach (var (x, y) in new[] { m.Apply(shape.X0, shape.Y0), m.Apply(shape.X1, shape.Y0), m.Apply(shape.X0, shape.Y1), m.Apply(shape.X1, shape.Y1) })
            {
                minX = Math.Min(minX, x); minY = Math.Min(minY, y); maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y);
            }
            body.Append($"<g transform=\"{m.Svg}\">");
            foreach (var (paint, edges) in shape.Fills)
            {
                string fill;
                switch (paint)
                {
                    case Solid s:
                        fill = s.Alpha < 1 ? $"fill=\"{s.Color}\" fill-opacity=\"{N(s.Alpha)}\"" : $"fill=\"{s.Color}\"";
                        break;
                    case Bitmap bmp:
                    {
                        var img = image(bmp.Id);
                        if (img == null) continue;
                        var id = $"{uid}p{n++}";
                        defs.Append($"<pattern id=\"{id}\" patternUnits=\"userSpaceOnUse\" width=\"{img.Value.w}\" height=\"{img.Value.h}\" patternTransform=\"{bmp.M.Svg}\"><image href=\"sheet:{img.Value.sheet}\" width=\"{img.Value.w}\" height=\"{img.Value.h}\" preserveAspectRatio=\"none\"/></pattern>");
                        fill = $"fill=\"url(#{id})\"";
                        break;
                    }
                    case Gradient g:
                    {
                        var id = $"{uid}g{n++}";
                        var stops = string.Concat(g.Stops.Select(s => $"<stop offset=\"{N(s.ratio)}\" stop-color=\"{s.color}\"{(s.alpha < 1 ? $" stop-opacity=\"{N(s.alpha)}\"" : "")}/>"));
                        defs.Append(g.Radial
                            ? $"<radialGradient id=\"{id}\" gradientUnits=\"userSpaceOnUse\" cx=\"0\" cy=\"0\" r=\"16384\" gradientTransform=\"{g.M.Svg}\">{stops}</radialGradient>"
                            : $"<linearGradient id=\"{id}\" gradientUnits=\"userSpaceOnUse\" x1=\"-16384\" y1=\"0\" x2=\"16384\" y2=\"0\" gradientTransform=\"{g.M.Svg}\">{stops}</linearGradient>");
                        fill = $"fill=\"url(#{id})\"";
                        break;
                    }
                    default:
                        continue;
                }
                body.Append($"<path {fill} d=\"{Path(edges)}\"/>");
            }
            foreach (var (width, paint, edges) in shape.Lines)
                body.Append($"<path fill=\"none\" stroke=\"{paint.Color}\"{(paint.Alpha < 1 ? $" stroke-opacity=\"{N(paint.Alpha)}\"" : "")} stroke-width=\"{N(Math.Max(width, 20))}\" stroke-linecap=\"round\" stroke-linejoin=\"round\" d=\"{Path(edges)}\"/>");
            body.Append("</g>");
        }
        if (minX == double.MaxValue || body.Length == 0) return null;
        var pad = Math.Max(maxX - minX, maxY - minY) * 0.02;
        return $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"{N(minX - pad)} {N(minY - pad)} {N(maxX - minX + 2 * pad)} {N(maxY - minY + 2 * pad)}\" fill-rule=\"evenodd\">{(defs.Length > 0 ? $"<defs>{defs}</defs>" : "")}{body}</svg>";
    }
}
