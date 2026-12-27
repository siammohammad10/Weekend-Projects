using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace Hearth.Core;

// The other end of the browser extension. Chrome and Edge start the tracker with the extension's
// address as its first argument and talk to it over stdin and stdout: each message is a 4-byte
// length followed by that many bytes of JSON.
//
// From the extension:
//   {"type":"active","browser":"chrome","site":"youtube.com"}   the site in the active tab, or null
//   {"type":"break","minutes":5}                               a Focus mode break
//   {"type":"ignore","site":"youtube.com","minutes":15}        ignore its limit; 0 minutes means for today
// To the extension, after each message:
//   {"type":"state","paused":[{"site":"youtube.com","reason":"timer","minutes":30,"limit":"youtube.com"}]}
// "limit" is what ran out: the site itself or its category, such as "Social".
public sealed class NativeHost(Store store, Stream input, Stream output)
{
    public const string Name = "com.siammohammad10.hearth";
    // The extension's ID when it's loaded with Developer mode comes from the public key in its manifest,
    // so it's the same on every PC. The stores give it other IDs, listed in extension/store.json.
    public static readonly string[] ExtensionIds = ["kpghpjoigdhnhclnkjgomobmikopcgil"];

    public const string ChromeStoreUpdateUrl = "https://clients2.google.com/service/update2/crx";
    public const string EdgeStoreUpdateUrl = "https://edge.microsoft.com/extensionwebstorebase/v1/crx";

    public sealed record StoreIds(string? Chrome, string? Edge)
    {
        public IEnumerable<string> All => new[] { Chrome, Edge }.Where(IsId).Select(id => id!);
        static bool IsId(string? id) => id is { Length: 32 } && id.All(c => c is >= 'a' and <= 'p');

        public string? ChromeId => IsId(Chrome) ? Chrome : null;
        public string? EdgeId => IsId(Edge) ? Edge : null;

        // Reads extension/store.json; empty or missing means the extension isn't in the stores yet.
        public static StoreIds Load(string path)
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                string? Get(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                return new StoreIds(Get("chrome"), Get("edge"));
            }
            catch (Exception) { return new StoreIds(null, null); }
        }
    }

    public static IEnumerable<string> AllowedIds(StoreIds stores) => ExtensionIds.Concat(stores.All).Distinct();
    const int MaxMessage = 64 * 1024;

    string? _site;

    public Func<DateTimeOffset> Clock { get; init; } = () => DateTimeOffset.UtcNow;

    public void Run()
    {
        while (Read() is { } message)
        {
            try { Handle(message); }
            catch (JsonException) { }
            Write(State());
        }
    }

    byte[]? Read()
    {
        Span<byte> header = stackalloc byte[4];
        if (!ReadExactly(header)) return null;
        int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(header);
        if (length <= 0 || length > MaxMessage) return null;
        var body = new byte[length];
        return ReadExactly(body) ? body : null;
    }

    bool ReadExactly(Span<byte> buffer)
    {
        int read = 0;
        while (read < buffer.Length)
        {
            int n = input.Read(buffer[read..]);
            if (n <= 0) return false;
            read += n;
        }
        return true;
    }

    void Write(byte[] json)
    {
        Span<byte> header = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)json.Length);
        output.Write(header);
        output.Write(json);
        output.Flush();
    }

    void Handle(byte[] message)
    {
        string? type = null, browser = null, site = null;
        int minutes = 0;
        var r = new Utf8JsonReader(message);
        string? prop = null;
        while (r.Read())
        {
            if (r.TokenType == JsonTokenType.PropertyName) { prop = r.GetString(); continue; }
            if (r.CurrentDepth != 1) continue;
            switch (prop)
            {
                case "type" when r.TokenType == JsonTokenType.String: type = r.GetString(); break;
                case "browser" when r.TokenType == JsonTokenType.String: browser = r.GetString(); break;
                case "site" when r.TokenType == JsonTokenType.String: site = r.GetString(); break;
                case "minutes" when r.TokenType == JsonTokenType.Number: minutes = r.GetInt32(); break;
            }
        }
        var now = Clock();
        if (type == "active" && browser is "chrome" or "edge")
        {
            // Only keep a plain site name, in case anything else arrives.
            string? clean = site is null ? null : Sites.SiteOf("https://" + site.Trim().ToLowerInvariant() + "/");
            store.SetBrowserState(browser, clean, now);
            _site = clean;
        }
        else if (type == "ignore" && minutes is >= 0 and <= 60 && site is not null)
        {
            var key = Sites.Key(site);
            var verdict = Check(store.Rules(), key, now);
            var until = minutes == 0 ? store.StartOf(Day(now).AddDays(1)) : now.AddMinutes(minutes);
            if (verdict.LimitKey.Length > 0) store.IgnoreTimer(verdict.LimitKey, until);
        }
        else if (type == "break" && minutes is > 0 and <= 60)
        {
            var f = store.Focus();
            if (f.On) store.SetFocus(true, f.Until, now.AddMinutes(minutes));
        }
    }

    DateOnly Day(DateTimeOffset now) => DateOnly.FromDateTime(store.ToLocal(now));
    Verdict Check(LimitRules rules, string key, DateTimeOffset now) =>
        rules.Check(key, store.CategoryOf(key), k => store.UsedSeconds(k, Day(now)), now, store.ToLocal(now));

    // Which sites are paused right now, by their own limit, their category's, or Focus mode.
    public byte[] State()
    {
        var now = Clock();
        var rules = store.Rules();
        var keys = new HashSet<string>(rules.Timers.Keys.Concat(rules.Focus.Apps).Where(Sites.IsSite), StringComparer.OrdinalIgnoreCase);
        if (rules.Timers.Keys.Any(Categories.IsKey))
        {
            foreach (var app in store.AllApps()) if (Sites.IsSite(app.Key)) keys.Add(app.Key);
            if (_site is not null) keys.Add(Sites.Key(_site));
        }
        var paused = new List<(string Site, Verdict Why)>();
        foreach (var key in keys)
            if (Check(rules, key, now) is { Reason: not PauseReason.None } why) paused.Add((Sites.Name(key), why));

        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("type", "state");
            w.WriteStartArray("paused");
            foreach (var (s, why) in paused.OrderBy(p => p.Site, StringComparer.Ordinal))
            {
                w.WriteStartObject();
                w.WriteString("site", s);
                w.WriteString("reason", why.Reason == PauseReason.Focus ? "focus" : "timer");
                w.WriteNumber("minutes", why.Minutes);
                if (why.LimitKey.Length > 0) w.WriteString("limit", store.LimitName(why.LimitKey));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteBoolean("focusOn", rules.Focus.IsActive(now));
            w.WriteEndObject();
        }
        return ms.ToArray();
    }

    // The manifest Chrome and Edge read to find the host. The path may be relative to the manifest on Windows.
    public static string Manifest(string hostPath, IEnumerable<string> extensionIds)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteString("name", Name);
            w.WriteString("description", "Hearth");
            w.WriteString("path", hostPath);
            w.WriteString("type", "stdio");
            w.WriteStartArray("allowed_origins");
            foreach (var id in extensionIds) w.WriteStringValue($"chrome-extension://{id}/");
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }
}
