using System.IO.Compression;
using System.Text.Json;

namespace G13Reborn.Config;

/// <summary>Reports literal local metadata evidence, not a running-game version probe.</summary>
internal static class MinecraftInstanceVersions
{
    private const int MaxMetadataBytes = 2 * 1024 * 1024;

    internal static string Inspect(string optionsPath, string? clientJar)
    {
        string instance = Path.GetDirectoryName(Path.GetFullPath(optionsPath))!;
        var lines = new List<string>
        {
            "G13Reborn Minecraft instance metadata (read only)",
            "Launcher metadata and client JAR evidence; not a live game/loader handshake.",
            "Verify conflicting values against the running game's version display or latest log.",
            "Full paths are omitted. No game or mod files changed.", ""
        };
        bool evidence = false;

        void Value(string label, JsonElement node, string property)
        {
            if (node.ValueKind != JsonValueKind.Object || !node.TryGetProperty(property, out var value) ||
                value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number)) return;
            string text = value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : value.GetRawText();
            if (string.IsNullOrWhiteSpace(text)) return;
            // Keep the copied report bounded and single-line per metadata field.
            text = new string(text.Where(c => !char.IsControl(c)).Take(160).ToArray());
            if (text.Length == 0) return;
            lines.Add(label + ": " + text);
            evidence = true;
        }

        void Metadata(string path, string source, Action<JsonElement> read)
        {
            if (!File.Exists(path)) { lines.Add(source + ": not found"); return; }
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var document = ReadJson(stream);
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("Expected a JSON object.");
                int before = lines.Count;
                read(document.RootElement);
                if (before == lines.Count) lines.Add(source + ": no recognized version fields");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                // Don't leak machine paths through I/O exception text.
                lines.Add(source + ": unreadable or malformed (" + ex.GetType().Name + ")");
            }
        }

        Metadata(Path.Combine(instance, "minecraftinstance.json"), "CurseForge instance", root =>
        {
            Value("CurseForge gameVersion", root, "gameVersion");
            if (root.TryGetProperty("baseModLoader", out var loader) && loader.ValueKind == JsonValueKind.Object)
            {
                Value("CurseForge loader name", loader, "name");
                Value("CurseForge loader type", loader, "type");
                Value("CurseForge loader minecraftVersion", loader, "minecraftVersion");
                Value("CurseForge loader forgeVersion", loader, "forgeVersion");
                Value("CurseForge loader version", loader, "version");
            }
        });
        Metadata(Path.Combine(instance, "manifest.json"), "Pack manifest", root =>
        {
            Value("Pack name", root, "name");
            Value("Pack version", root, "version");
            if (!root.TryGetProperty("minecraft", out var minecraft) || minecraft.ValueKind != JsonValueKind.Object) return;
            Value("Manifest Minecraft version", minecraft, "version");
            if (minecraft.TryGetProperty("modLoaders", out var loaders) && loaders.ValueKind == JsonValueKind.Array)
                foreach (var loader in loaders.EnumerateArray().Take(32))
                    Value("Manifest loader ID", loader, "id");
        });
        // Prism/MultiMC normally keeps mmc-pack.json in the instance directory
        // above its .minecraft (or minecraft) game directory.
        string packDirectory = Path.GetFileName(instance).Equals(".minecraft", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(instance).Equals("minecraft", StringComparison.OrdinalIgnoreCase)
            ? Path.GetDirectoryName(instance) ?? instance : instance;
        Metadata(Path.Combine(packDirectory, "mmc-pack.json"), "Prism/MultiMC components", root =>
        {
            if (!root.TryGetProperty("components", out var components) || components.ValueKind != JsonValueKind.Array) return;
            foreach (var component in components.EnumerateArray().Take(128))
            {
                if (component.ValueKind != JsonValueKind.Object ||
                    !component.TryGetProperty("uid", out var uid) || uid.ValueKind != JsonValueKind.String) continue;
                string? id = uid.GetString();
                if (id is "net.minecraft" or "net.neoforged" or "net.minecraftforge" or "net.fabricmc.fabric-loader" or "org.quiltmc.quilt-loader")
                    Value("Prism " + id, component, "version");
            }
        });
        if (!string.IsNullOrWhiteSpace(clientJar))
        {
            try
            {
                using var archive = ZipFile.OpenRead(clientJar);
                var entry = archive.GetEntry("version.json");
                if (entry == null) lines.Add("Selected vanilla client JAR: version.json not found");
                else
                {
                    using var stream = entry.Open();
                    using var document = ReadJson(stream);
                    int before = lines.Count;
                    Value("Client JAR version ID", document.RootElement, "id");
                    Value("Client JAR version name", document.RootElement, "name");
                    Value("Client JAR world version", document.RootElement, "world_version");
                    if (before == lines.Count) lines.Add("Selected vanilla client JAR: no recognized version fields");
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                lines.Add("Selected vanilla client JAR: unreadable or malformed (" + ex.GetType().Name + ")");
            }
        }
        else lines.Add("Selected vanilla client JAR: not available");
        lines.Add("");
        lines.Add(evidence ? "Report all relevant version lines; no version was selected automatically." :
            "No recognized metadata found. Provide Minecraft and loader versions from the running game or launcher.");
        return string.Join(Environment.NewLine, lines);
    }

    private static JsonDocument ReadJson(Stream stream)
    {
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) != 0)
        {
            if (output.Length + read > MaxMetadataBytes)
                throw new InvalidDataException("Metadata exceeds 2 MB.");
            output.Write(buffer, 0, read);
        }
        byte[] bytes = output.ToArray();
        int offset = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0;
        return JsonDocument.Parse(bytes.AsMemory(offset));
    }
}
