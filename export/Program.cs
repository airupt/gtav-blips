using System.Text.Json;
using CodeWalker.GameFiles;

var gta = Environment.GetEnvironmentVariable("GTAV_DIR") ?? @"C:\Program Files\Rockstar Games\Grand Theft Auto V Legacy";
var outDir = Path.GetFullPath(args.Length > 0 ? args[0] : "data");
var idsPath = args.Length > 1 ? args[1] : "export/blip-ids.json";
Directory.CreateDirectory(Path.Combine(outDir, "sheets"));

GTA5Keys.LoadFromPath(gta, false, null);
var rpf = new RpfManager();
rpf.Init(gta, false, _ => { }, _ => { });
var files = rpf.AllRpfs.Where(r => r.AllEntries != null).SelectMany(r => r.AllEntries).OfType<RpfFileEntry>().ToList();

static int Rank(string path) => path.StartsWith("update\\x64\\dlcpacks") ? 2 : path.StartsWith("update") ? 1 : 0;

RpfFileEntry Latest(string name) => files.Where(f => f.NameLower == name && f.Path.Contains("scaleform_minimap")).OrderBy(f => Rank(f.Path)).ThenBy(f => f.Path).Last();

var gfx = new Gfx(rpf.GetFileData(Latest("minimap.gfx").Path));
var ytd = rpf.GetFile<YtdFile>(Latest("minimap.ytd").Path);
var textures = ytd.TextureDict.Textures.data_items.ToDictionary(t => t.Name.ToLowerInvariant());
var ids = JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(idsPath));
var placeholder = gfx.Exports.TryGetValue("blip_shouldnt_exist", out var ph) ? ph : -1;

var used = new HashSet<string>();
(string sheet, int w, int h)? Image(int id)
{
    if (!gfx.Images.TryGetValue(id, out var image)) return null;
    var key = Path.GetFileNameWithoutExtension(image.File).ToLowerInvariant();
    if (!textures.ContainsKey(key)) return null;
    used.Add(key);
    return (key, image.W, image.H);
}

var blips = new List<Blip>();
var skipped = new List<string>();
int index = 0;
foreach (var (name, id) in gfx.Exports.Where(e => e.Key.StartsWith("radar_")).OrderBy(e => e.Key, StringComparer.Ordinal))
{
    bool isPlaceholder = gfx.Sprites.TryGetValue(id, out var pl) && pl.Count == 1 && pl[0].Id == placeholder;
    var parts = isPlaceholder ? new() : gfx.Resolve(id, Gfx.Matrix.Identity).ToList();
    var svg = parts.Count > 0 ? Svg.Build(gfx, parts, $"b{index++}", Image) : null;
    if (svg == null) { skipped.Add(name); continue; }
    blips.Add(new Blip(name, ids.TryGetValue(name, out var n) ? n : null, svg));
}

foreach (var name in used)
    File.WriteAllBytes(Path.Combine(outDir, "sheets", $"{name}.png"), Png.Encode(Tex.Get(textures[name], 4096)));
File.WriteAllText(Path.Combine(outDir, "blips.json"), JsonSerializer.Serialize(new { blips }, new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull }));
var names = blips.Select(b => b.name).ToHashSet();
Console.WriteLine($"blips {blips.Count}, with id {blips.Count(b => b.id != null)}, skipped {skipped.Count}, doc ids without sprite {ids.Keys.Count(k => !names.Contains(k))}, sheets {string.Join(",", used.Order())}");

record Blip(string name, int? id, string svg);
