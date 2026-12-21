// The shop page in a browser, without Deadlock. The plugin's real page code talks through Deadworks' real UI channel to
// Deadworks' real client script; only the game's window system (panorama.js) and the player are stand-ins.
//
//   dotnet run --project preview -- <dw_bootstrap.js> [port]      then open http://localhost:8124
//
// Address options: ?souls=9600&hero=hero_haze&own=6&corrupt=1&slots=9
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using DeadworksManaged.Api;
using DeadworksManaged.Api.UI;
using ItemRoulette;
using ItemRoulette.Tests;

string bootstrap = args.Length > 0 ? args[0] : throw new ArgumentException("Give the path of client-bootstrap/panorama/scripts/dw_bootstrap.js from the Deadworks source");
int port = args.Length > 1 ? int.Parse(args[1]) : 8124;
string repo = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../.."));

var work = new ConcurrentQueue<Action>();       // everything below runs on the main thread, like the game's
var captions = new ConcurrentQueue<string>();
var stage = new PreviewStage();
Desk? desk = null;
FakePlayer player = new();
long bytes = 0, frames = 0;

NetMessages.OnSend = (_, data, mask, _) =>
{
    if ((mask & 1) == 0) return;
    string text = CUserMessageCloseCaptionPlaceholder.Parser.ParseFrom(data).String;
    captions.Enqueue(text);
    bytes += data.Length; frames++;
};
Players.OnFullConnect(0);
if (!args.Contains("--no-pace")) Desk.Pace();

void Start(System.Collections.Specialized.NameValueCollection q)
{
    captions.Clear();
    UIChannel.OnMapStart();
    int Num(string key, int or) => int.TryParse(q[key], out int n) ? n : or;
    stage.Clear();
    stage.Config = new RouletteConfig { ForceCorrupted = q["corrupt"] == "1", ChooseSeconds = Num("choose", 20) };
    player = new FakePlayer { Souls = Num("souls", 12800), Hero = q["hero"] ?? "hero_haze", ItemSlots = Num("slots", 9) };
    var pool = Pool.Load();
    foreach (var i in pool.Items.Where(i => !i.Imbue).OrderBy(i => i.Id).Take(Num("own", 0))) player.Owned.Add(i.Id);
    if (q["item"] is { } wanted) // land on a chosen item: for looking at one case
    {
        var item = pool.Items.First(i => i.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase));
        Machine? m = null;
        bool pick = true;
        m = new Machine(pool, () => stage.Config.Rules, n => { bool first = pick; pick = !pick || !item.Corruptible; return first ? m!.Eligible(player, item.Category, item.Tier).IndexOf(item) : n - 1; });
        desk = new Desk(player, RecipientFilter.Single(0), m, stage);
        m.Select(desk.Session, item.Category, item.Tier);
    }
    else desk = new Desk(player, RecipientFilter.Single(0), new Machine(pool, () => stage.Config.Rules), stage);
}

void Command(string line)
{
    // dw_ui <panel>|<event>|<args...>, as UIBootstrap reads it on the server
    if (!line.StartsWith("dw_ui ")) return;
    var p = line[6..].Split('|');
    if (p[0] == "~" && p[1] == "ack") { UIChannel.Acknowledge(0, p[2]); if (desk is { IsOpen: false }) desk.Open(); }
    else if (p[0] == "~" && p[1] == "resync") { UIChannel.RequestResync(0, p[2]); desk?.Redraw(); }
    else if (p[0] == Desk.PanelId(0)) desk?.Click(p[1], p.ElementAtOrDefault(2) ?? "", p.ElementAtOrDefault(3) ?? "");
}

var http = new HttpListener { Prefixes = { $"http://localhost:{port}/" } };
http.Start();
Console.WriteLine($"Preview on http://localhost:{port}");
_ = Task.Run(async () =>
{
    while (true) { var c = await http.GetContextAsync(); _ = Task.Run(() => Serve(c)); }
});

async Task Serve(HttpListenerContext c)
{
    string path = c.Request.Url!.AbsolutePath;
    byte[] body = [];
    string type = "text/plain; charset=utf-8";
    try
    {
        if (path == "/captions")
        {
            var list = new List<string>();
            while (captions.TryDequeue(out var t)) list.Add(t);
            body = JsonSerializer.SerializeToUtf8Bytes(list);
        }
        else if (path == "/start") { var done = new TaskCompletionSource(); work.Enqueue(() => { Start(c.Request.QueryString); done.SetResult(); }); await done.Task; }
        else if (path == "/command") { string line = await new StreamReader(c.Request.InputStream).ReadToEndAsync(); work.Enqueue(() => Command(line)); }
        else if (path == "/do") { var done = new TaskCompletionSource(); work.Enqueue(() => { Do(c.Request.QueryString); done.SetResult(); }); await done.Task; }
        else if (path == "/state")
            body = JsonSerializer.SerializeToUtf8Bytes(new { souls = player.Souls, items = player.Owned, given = player.Given.Select(g => new { g.Item, g.Corrupted, g.Ability }), open = desk?.IsOpen, phase = desk?.Session.Phase.ToString(), last = desk?.Session.Last?.Item.Name, bytes, frames, sounds = stage.Sounds, told = stage.Told, styles = Styles() });
        else
        {
            string file = path switch
            {
                "/" => Path.Combine(repo, "preview/index.html"),
                "/panorama.js" => Path.Combine(repo, "preview/panorama.js"),
                "/dw_bootstrap.js" => bootstrap,
                "/pool.json" => Path.Combine(repo, "src/ItemRoulette/Data/pool.json"),
                _ => Path.GetFullPath(Path.Combine(repo, "deadlock-assets", Uri.UnescapeDataString(path[1..]))),
            };
            bool ours = file == bootstrap || file.StartsWith(repo);
            if (!ours || !File.Exists(file)) c.Response.StatusCode = 404;
            else body = await File.ReadAllBytesAsync(file);
            type = Path.GetExtension(file) switch { ".html" => "text/html; charset=utf-8", ".js" => "text/javascript; charset=utf-8", ".json" => "application/json", ".svg" => "image/svg+xml", ".png" => "image/png", ".otf" => "font/otf", _ => type };
        }
        c.Response.ContentType = type;
        await c.Response.OutputStream.WriteAsync(body);
    }
    catch (Exception e) { Console.WriteLine($"{path}: {e.Message}"); }
    finally { c.Response.Close(); }
}

// How many style patches the channel still remembers (and keeps re-sending).
int Styles()
{
    const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;
    var slot = ((Array)typeof(UIChannel).GetField("_slots", any)!.GetValue(null)!).GetValue(0)!;
    var member = (object?)slot.GetType().GetField("StyleShadow", any)?.GetValue(slot) ?? slot.GetType().GetProperty("StyleShadow", any)!.GetValue(slot);
    return ((System.Collections.ICollection)member!).Count;
}

void Do(System.Collections.Specialized.NameValueCollection q)
{
    if (int.TryParse(q["souls"], out int souls)) player.Souls = souls;
    if (q["shop"] is { } shop) player.AtShop = shop == "1";
    if (q["hero"] is { } hero) player.HasHero = hero == "1";
    if (q["refuse"] is { } refuse) player.GameRefusesItems = refuse == "1";
    if (q["open"] == "1") desk?.Open();
    if (q["resync"] == "1") { UIChannel.RequestResync(0, UIChannel.SessionToken); desk?.Redraw(); }
}

var clock = Stopwatch.StartNew();
double nextRefresh = 0;
while (true)
{
    while (work.TryDequeue(out var a)) a();
    stage.Run(clock.Elapsed.TotalSeconds);
    if (clock.Elapsed.TotalSeconds >= nextRefresh) { nextRefresh = clock.Elapsed.TotalSeconds + .25; desk?.Refresh(.25); }
    UIChannel.Tick();
    Thread.Sleep(8);
}

sealed class PreviewStage : IStage
{
    private readonly PriorityQueue<Action, double> _later = new();
    private double _now;
    public RouletteConfig Config { get; set; } = new();
    public List<string> Told { get; } = [];
    public int Sounds;

    public void Clear() { _later.Clear(); Told.Clear(); Sounds = 0; }
    public void After(double seconds, Action action) => _later.Enqueue(action, _now + seconds);
    public void Run(double now)
    {
        _now = now;
        while (_later.TryPeek(out var a, out double at) && at <= now) { _later.Dequeue(); a(); }
    }
    public void Sound(int slot, string name, float volume) => Sounds++;
    public void Tell(int slot, string message) => Told.Add(message);
    public string? AbilityName(int slot, int ability) => new[] { "ability_flame_dash", "ability_incendiary_projectile", "ability_afterburn", "ability_fire_bomb" }[ability];
    public void Settled(IPlayer player, Spin spin, Outcome outcome) { }
}
