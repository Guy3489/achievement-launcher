using System.IO;
using System.Text;

namespace AchievementLauncher;

// Read common/name, common/type and common/parent only for IDs already in the library.
// File layout: https://github.com/xPaw/SteamAppInfo#appinfovdf
internal static class SteamAppIndex
{
    internal static void Fill(string steam, Dictionary<uint, SteamGame> library)
    {
        if (library.Count == 0) return;
        string root = Path.Combine(steam, "appcache");
        var files = new List<string> { Path.Combine(root, "appinfo.vdf") };
        try
        {
            var folder = Path.Combine(root, "appinfo");
            if (Directory.Exists(folder))
                files.AddRange(Directory.EnumerateFiles(folder, "appinfo_??.vdf").Take(256));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        foreach (var file in files)
        {
            if (!File.Exists(file)) continue;
            try
            {
                using var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                Read(stream, library);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or OverflowException) { }
        }
    }

    private static string Text(BinaryReader r, long end)
    {
        var bytes = new List<byte>(24);
        while (r.BaseStream.Position < end && bytes.Count < 8192)
        {
            byte b = r.ReadByte();
            if (b == 0) return Encoding.UTF8.GetString(bytes.ToArray());
            bytes.Add(b);
        }
        throw new InvalidDataException();
    }

    internal static void Read(Stream stream, Dictionary<uint, SteamGame> library)
    {
        using var r = new BinaryReader(stream, Encoding.UTF8, true);
        uint magic = r.ReadUInt32();
        if (magic is < 0x07564427 or > 0x0756442a || r.ReadUInt32() != 1) return;
        var entries = new List<(uint Id,long Start,long End)>();
        long table = 0, tableEnd = stream.Length;
        uint count = 0;
        if (magic == 0x0756442a)
        {
            stream.Position = 16;
            uint apps = r.ReadUInt32(), indexSize = r.ReadUInt32();
            count = r.ReadUInt32();
            table = 44L + indexSize;
            tableEnd = table + r.ReadUInt32();
            if (apps > 100000 || tableEnd > stream.Length) return;
            stream.Position = 44;
            for (int i = 0; i < apps && stream.Position + 16 <= table; i++)
            {
                uint id = r.ReadUInt32(), offset = r.ReadUInt32(), size = r.ReadUInt32(), summary = r.ReadUInt32();
                if (stream.Position + summary > table) return;
                stream.Position += summary;
                if (library.ContainsKey(id)) entries.Add((id, tableEnd + offset + 20, tableEnd + offset + size));
            }
        }
        else
        {
            if (magic == 0x07564429)
            {
                table = r.ReadInt64();
                if (table < 16 || table > stream.Length - 4) return;
            }
            long limit = table == 0 ? stream.Length : table;
            while (stream.Position + 4 <= limit)
            {
                uint id = r.ReadUInt32();
                if (id == 0) break;
                long end = r.ReadUInt32() + stream.Position;
                if (end > limit || end <= stream.Position) return;
                if (library.ContainsKey(id)) entries.Add((id, stream.Position + (magic == 0x07564427 ? 40 : 60), end));
                stream.Position = end;
            }
        }
        if (entries.Count == 0) return;
        if (table > 0) stream.Position = table;
        if (magic == 0x07564429) count = r.ReadUInt32();
        if (count > 500000 || (table > 0 && tableEnd - table > 32*1024*1024)) return;
        var keys = new string[count];
        for (int i = 0; i < count; i++) keys[i] = Text(r, tableEnd);
        foreach (var (id,start,end) in entries)
        {
            if (start >= end || end > stream.Length || start < 0) continue;
            stream.Position = start;
            try { ReadCommon(r, end, keys, library[id]); }
            catch (InvalidDataException) { }
        }
    }

    private static void ReadCommon(BinaryReader r, long end, string[] keys, SteamGame game)
    {
        int depth = 0, common = -1;
        string name = "", type = "";
        uint parent = 0;
        while (r.BaseStream.Position < end)
        {
            byte kind = r.ReadByte();
            if (kind is 8 or 11)
            {
                if (depth == common) break;
                if (--depth < 0) return;
                continue;
            }
            string key;
            if (keys.Length > 0)
            {
                uint idx = r.ReadUInt32();
                if (idx >= keys.Length) return;
                key = keys[idx];
            }
            else key = Text(r,end);
            if (kind == 0)
            {
                if (++depth > 32) return;
                if (depth <= 2 && key.Equals("common", StringComparison.OrdinalIgnoreCase)) common = depth;
                continue;
            }
            string value;
            if (kind == 1) value = Text(r,end);
            else if (kind == 2) value = r.ReadUInt32().ToString();
            else if (kind is 3 or 4 or 6 or 7 or 10) { r.BaseStream.Position += kind is 7 or 10 ? 8 : 4; continue; }
            else return;
            if (depth != common) continue;
            switch (key.ToLowerInvariant())
            {
                case "name": name = value.Trim(); break;
                case "type": type = value.ToLowerInvariant(); break;
                case "parent": uint.TryParse(value, out parent); break;
            }
        }
        if (type is not ("game" or "demo") || name.Length is 0 or > 256 ||
            name.Any(char.IsControl) || SteamGameLoader.IsPlaceholderName(name)) return;
        if (SteamGameLoader.IsPlaceholderName(game.Name) || game.Name == game.AppId.ToString()) game.Name = name;
        game.StoreType = type;
        if (type == "demo" && parent != 0 && parent != game.AppId && string.IsNullOrEmpty(game.ShortDescription))
            game.ParentStoreId = parent;
    }
}
