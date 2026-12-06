using System.Text.Json;

namespace G13Reborn.Config;

internal sealed record DropPosition(string World, string Dimension, double X, double Y, double Z, long SampledAt)
{
    internal bool Valid => Guid.TryParseExact(World, "D", out _) &&
        MinecraftDropHistory.ValidText(Dimension, 256) &&
        double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Z) &&
        Math.Abs(X) <= 31_000_000 && Math.Abs(Z) <= 31_000_000 && Math.Abs(Y) <= 31_000_000 &&
        SampledAt is > 0 and <= 253402300799999;
}
internal sealed record DropEvent(long Sequence, long Time, DropPosition Position, string Item, string Name, int Count, string Source)
{
    internal bool Valid => Sequence > 0 && Time is > 0 and <= 253402300799999 &&
        Position is { Valid: true } && MinecraftDropHistory.ValidText(Item, 256) &&
        MinecraftDropHistory.ValidText(Name, 256) && Count is > 0 and <= 1_000_000 &&
        Source is "held" or "slot" or "cursor";
}
internal sealed record DropBatch(bool Allowed, string Stream, long Latest, bool Gap, DropPosition? Position, DropEvent[] Drops);
internal sealed record DropHistoryRow(string Stream, DropEvent Event, bool Pinned = false, bool Recovered = false)
{
    internal string Id => Stream + ":" + Event.Sequence;
}
internal sealed record DropHistoryFile(string Stream, long Cursor, DropHistoryRow[] Rows);
internal sealed class MinecraftDropHistory
{
    internal const int Limit = 1000;
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        MaxDepth = 16
    };
    internal static bool ValidText(string? s, int max) =>
        !string.IsNullOrWhiteSpace(s) && s.Length <= max && !s.Any(char.IsControl);
    internal string Stream { get; private set; } = "";
    internal long Cursor { get; private set; }
    internal List<DropHistoryRow> Rows { get; } = new();
    internal DropPosition? Position { get; private set; }
    internal bool Gap { get; private set; }
    internal int Skipped { get; private set; }
    internal static string DefaultPath => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "G13Reborn", "minecraft-drops.json");

    internal static DropBatch Parse(byte[] json)
    {
        if (json.Length > 2 * 1024 * 1024) throw new InvalidDataException("Drop telemetry too large.");
        var batch = JsonSerializer.Deserialize<DropBatch>(json, JsonOptions);
        if (batch == null || !Guid.TryParseExact(batch.Stream, "D", out _) || batch.Latest < 0 ||
            batch.Drops == null || batch.Drops.Length > 256 ||
            batch.Position is { Valid: false } ||
            (!batch.Allowed && (batch.Position != null || batch.Drops.Length != 0 || batch.Latest != 0)))
            throw new InvalidDataException("Invalid drop telemetry batch.");
        long previous = 0;
        foreach (var e in batch.Drops)
        {
            if (e == null || !e.Valid || e.Sequence <= previous || e.Sequence > batch.Latest)
                throw new InvalidDataException("Invalid drop telemetry event.");
            if (previous != 0 && e.Sequence != previous + 1)
                throw new InvalidDataException("Noncontiguous drop telemetry batch.");
            previous = e.Sequence;
        }
        if (previous != 0 && previous != batch.Latest)
            throw new InvalidDataException("Incomplete drop telemetry batch.");
        return batch;
    }

    // Returns true when local durable state (rows/cursor) changed.
    internal bool Accept(DropBatch batch)
    {
        Position = batch.Allowed ? batch.Position : null;
        if (!batch.Allowed) return false;
        bool changed = Stream != batch.Stream;
        if (changed) { Stream = batch.Stream; Cursor = 0; Gap = false; Skipped = 0; }
        if (batch.Latest < Cursor) throw new InvalidDataException("Drop stream moved backwards.");
        if (batch.Latest > Cursor && (batch.Drops.Length == 0 ||
            (!batch.Gap && batch.Drops[0].Sequence > Cursor + 1)))
            throw new InvalidDataException("Missing drop events.");
        Gap |= batch.Gap;
        foreach (var e in batch.Drops)
        {
            if (e.Sequence <= Cursor) continue; // replay, including deleted rows
            if (Rows.Count >= Limit)
            {
                int oldest = Rows.FindIndex(row => !row.Pinned);
                if (oldest >= 0) Rows.RemoveAt(oldest);
                else { Skipped++; continue; }
            }
            Rows.Add(new DropHistoryRow(Stream, e));
        }
        changed |= batch.Latest != Cursor;
        Cursor = batch.Latest;
        return changed;
    }
    internal void Disconnect() => Position = null;
    internal bool Fresh(long now) => Position is { } p && now - p.SampledAt is >= -2000 and <= 3000;
    internal static (double Distance, string Direction, double Vertical)? Relative(DropPosition? player, DropPosition target)
    {
        if (player == null || player.World != target.World || player.Dimension != target.Dimension) return null;
        double dx = target.X - player.X, dy = target.Y - player.Y, dz = target.Z - player.Z;
        string[] names = ["N","NE","E","SE","S","SW","W","NW"];
        int sector = ((int)Math.Floor((Math.Atan2(dx,-dz) * 180 / Math.PI + 22.5) / 45) % 8 + 8) % 8;
        string direction = Math.Sqrt(dx*dx+dz*dz) < 1 ? "Here" : names[sector];
        return (Math.Sqrt(dx*dx+dy*dy+dz*dz), direction, dy);
    }
    internal void Remove(ISet<string> ids) => Rows.RemoveAll(r => ids.Contains(r.Id));
    internal void ClearUnpinned() => Rows.RemoveAll(r => !r.Pinned);
    internal void ClearRecovered() => Rows.RemoveAll(r => r.Recovered && !r.Pinned);
    internal void Pin(ISet<string> ids)
    {
        bool pin = Rows.Any(r => ids.Contains(r.Id) && !r.Pinned);
        for (int i=0;i<Rows.Count;i++) if (ids.Contains(Rows[i].Id)) Rows[i] = Rows[i] with { Pinned = pin };
    }
    internal void Recover(ISet<string> ids)
    {
        for (int i=0;i<Rows.Count;i++) if (ids.Contains(Rows[i].Id)) Rows[i] = Rows[i] with { Recovered = true };
    }
    internal void Load(string path)
    {
        if (!File.Exists(path)) return;
        if (new FileInfo(path).Length > 4*1024*1024) throw new InvalidDataException("Drop history file too large.");
        var saved = JsonSerializer.Deserialize<DropHistoryFile>(File.ReadAllBytes(path), JsonOptions);
        if (saved == null || saved.Rows == null || saved.Rows.Length > Limit || saved.Cursor < 0 ||
            (saved.Stream != "" && !Guid.TryParseExact(saved.Stream, "D", out _)) ||
            (saved.Stream == "" && saved.Cursor != 0) ||
            saved.Rows.Any(r => r == null || !Guid.TryParseExact(r.Stream,"D",out _) ||
                r.Event == null || !r.Event.Valid || (r.Stream == saved.Stream && r.Event.Sequence > saved.Cursor)) ||
            saved.Rows.Select(r => r.Id).Distinct().Count() != saved.Rows.Length)
            throw new InvalidDataException("Invalid saved drop history.");
        Stream = saved.Stream; Cursor = saved.Cursor; Rows.Clear(); Rows.AddRange(saved.Rows);
    }
    internal void Save(string path)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new DropHistoryFile(Stream, Cursor, Rows.ToArray())));
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
