using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using G13Reborn.Mapping;

namespace G13Reborn.Config;

/// <summary>Offline backup of the workspace's saved host files, never hardware.</summary>
internal static class WorkspaceBackup
{
    private const string ManifestName = "workspace-manifest.json";
    private const string Format = "G13Reborn.WorkspaceBackup";
    private const int MaxFileBytes = 16 * 1024 * 1024;
    private static readonly string[] PrimaryNames =
    {
        "profiles.json", "k8850-profiles.json", "forwarding-output.json",
        "k8850-lighting.json", "main-window.json", "k8850-window.json",
        "assignment-reference-window.json"
    };
    private static readonly HashSet<string> AllowedNames = new(
        PrimaryNames.Concat(new[] { "profiles.json.bak", "k8850-profiles.json.bak" }),
        StringComparer.Ordinal);

    internal static string SettingsDirectory => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "G13Reborn");

    private sealed class Manifest
    {
        public string Format { get; set; } = "";
        public int Version { get; set; }
        public DateTimeOffset CreatedUtc { get; set; }
        public string[] Files { get; set; } = Array.Empty<string>();
    }

    internal sealed class RestorePlan
    {
        private readonly Dictionary<string, byte[]> _files;
        internal RestorePlan(Dictionary<string, byte[]> files) => _files = files;
        internal IReadOnlyList<string> Files => _files.Keys.OrderBy(x => x, StringComparer.Ordinal).ToArray();
        internal byte[] Content(string name) => _files[name];
    }

    // Export includes raw previous-save backups, even if damaged. Only validated
    // primary files may be restored. Unknown files, LGS and Minecraft are excluded.
    internal static int Export(string directory, string archivePath)
    {
        directory = Path.GetFullPath(directory);
        archivePath = Path.GetFullPath(archivePath);
        RejectLink(directory);
        var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (string name in AllowedNames.OrderBy(x => x, StringComparer.Ordinal))
        {
            string path = Path.Combine(directory, name);
            RejectLink(path);
            if (!File.Exists(path)) continue;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            entries.Add(name, ReadBounded(stream, name));
        }
        if (entries.Count == 0)
            throw new InvalidDataException("No saved workspace files were found. Save your profiles first.");
        string temp = archivePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                foreach (var (name, bytes) in entries)
                    WriteEntry(zip, name, bytes);
                WriteEntry(zip, ManifestName, JsonSerializer.SerializeToUtf8Bytes(new Manifest
                {
                    Format = Format, Version = 1, CreatedUtc = DateTimeOffset.UtcNow,
                    Files = entries.Keys.ToArray()
                }));
            }
            // Never overwrite an existing archive or another local file.
            File.Move(temp, archivePath);
            return entries.Count;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static RestorePlan Inspect(string archivePath)
    {
        using var zip = ZipFile.OpenRead(archivePath);
        if (zip.Entries.Count > AllowedNames.Count + 1)
            throw new InvalidDataException("Unexpected number of archive entries.");
        var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var entry in zip.Entries)
        {
            string name = entry.FullName;
            if (name != ManifestName && !AllowedNames.Contains(name))
                throw new InvalidDataException($"Unexpected archive entry '{name}'.");
            if (entries.ContainsKey(name))
                throw new InvalidDataException($"Duplicate archive entry '{name}'.");
            if (entry.Length > MaxFileBytes)
                throw new InvalidDataException($"Archive entry '{name}' exceeds 16 MB.");
            using var stream = entry.Open();
            entries.Add(name, ReadBounded(stream, name));
        }
        if (!entries.Remove(ManifestName, out var manifestBytes))
            throw new InvalidDataException("Workspace backup manifest missing.");
        var manifest = JsonSerializer.Deserialize<Manifest>(manifestBytes);
        if (manifest == null || manifest.Format != Format || manifest.Version != 1 ||
            manifest.Files == null || manifest.Files.Length != entries.Count ||
            !new HashSet<string>(manifest.Files, StringComparer.Ordinal).SetEquals(entries.Keys))
            throw new InvalidDataException("Unsupported or inconsistent workspace backup manifest.");

        var primary = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (string name in PrimaryNames)
        {
            if (!entries.TryGetValue(name, out var bytes)) continue;
            primary.Add(name, ValidateAndPrepare(name, bytes));
        }
        if (primary.Count == 0)
            throw new InvalidDataException("The archive contains no restorable primary files.");
        return new RestorePlan(primary);
    }

    // Fully validate every primary before writing anything. Keep original bytes
    // except for upload history, which cannot establish the destination device state.
    private static byte[] ValidateAndPrepare(string name, byte[] bytes)
    {
        // Existing manually edited JSON may have a UTF-8 BOM, which the
        // normal File.ReadAllText loaders strip. Preserve its original bytes.
        int offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB &&
            bytes[2] == 0xBF ? 3 : 0;
        using var doc = JsonDocument.Parse(bytes.AsMemory(offset));
        var root = doc.RootElement;
        string json = root.GetRawText();
        switch (name)
        {
            case "profiles.json":
                Require(root, "Profiles", "SelectedProfile");
                var profiles = ProfileStore.Deserialize(json);
                foreach (var p in profiles.Profiles)
                foreach (var bindings in new[] { p.Buttons, p.M2Buttons, p.M3Buttons })
                foreach (var action in bindings.Values)
                    if (!Enum.IsDefined(action.Kind))
                        throw new InvalidDataException("Unknown G13 assignment kind.");
                break;
            case "k8850-profiles.json":
                Require(root, "Profiles", "Active");
                K8850Profiles.Deserialize(json);
                var node = JsonNode.Parse(json)!.AsObject();
                node["LastSent"] = new JsonObject();
                return JsonSerializer.SerializeToUtf8Bytes(node, new JsonSerializerOptions { WriteIndented = true });
            case "forwarding-output.json":
                Require(root, "KeyboardMouse", "VirtualJoystick");
                JsonSerializer.Deserialize<ForwardingOutputPreferences>(json);
                break;
            case "k8850-lighting.json":
                if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() != 3)
                    throw new InvalidDataException("Expected three local lighting presets.");
                foreach (var preset in root.EnumerateArray())
                {
                    Require(preset, "Mode", "Rgb");
                    if (preset.GetProperty("Mode").GetInt32() is < 0 or > 1 ||
                        Convert.FromHexString(preset.GetProperty("Rgb").GetString() ?? "").Length != 48)
                        throw new InvalidDataException("Invalid local lighting preset.");
                }
                break;
            default:
                Require(root, "X", "Y", "Width", "Height", "Maximized");
                root.GetProperty("X").GetInt32();
                root.GetProperty("Y").GetInt32();
                if (root.GetProperty("Width").GetInt32() <= 0 || root.GetProperty("Height").GetInt32() <= 0)
                    throw new InvalidDataException("Invalid window dimensions.");
                root.GetProperty("Maximized").GetBoolean();
                break;
        }
        return bytes;
    }

    private static void Require(JsonElement root, params string[] properties)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            properties.Any(p => !root.TryGetProperty(p, out _)))
            throw new InvalidDataException("Required saved settings are missing.");
    }

    /// <summary>
    /// Call only with the workspace closed and the application mutex held.
    /// Preserve every existing target before replacing any; never touch unknown
    /// files, absent archive entries or previous-save .bak files.
    /// </summary>
    internal static string Restore(string directory, RestorePlan plan)
    {
        directory = Path.GetFullPath(directory);
        RejectLink(directory);
        Directory.CreateDirectory(directory);
        string id = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N");
        string recovery = directory + "-recovery-" + id;
        string staging = Path.Combine(directory, ".restore-" + id);
        var names = plan.Files;
        var existed = new HashSet<string>(StringComparer.Ordinal);
        var changed = new List<string>();
        var historical = new List<string>();
        // Never overwrite directories, including directory junctions, as files.
        foreach (string name in names)
        {
            if (!PrimaryNames.Contains(name, StringComparer.Ordinal))
                throw new InvalidDataException("Invalid restore target.");
            string target = Path.Combine(directory, name);
            RejectLink(target);
            if (Directory.Exists(target)) throw new IOException($"Restore target is a directory: {name}");
        }
        Directory.CreateDirectory(recovery);
        Directory.CreateDirectory(staging);
        try
        {
            foreach (string name in names)
            {
                string target = Path.Combine(directory, name);
                if (File.Exists(target))
                {
                    File.Copy(target, Path.Combine(recovery, name));
                    existed.Add(name);
                }
                File.WriteAllBytes(Path.Combine(staging, name), plan.Content(name));
            }
            // Preserve existing previous-save versions as well: a later normal
            // profile save may replace them even though restore itself does not.
            foreach (string name in names.Where(n => n is "profiles.json" or "k8850-profiles.json"))
            {
                string backupName = name + ".bak";
                string backupPath = Path.Combine(directory, backupName);
                RejectLink(backupPath);
                if (!File.Exists(backupPath)) continue;
                File.Copy(backupPath, Path.Combine(recovery, backupName));
                historical.Add(backupName);
            }
            // Retained even on success. Describes which files did not exist.
            File.WriteAllText(Path.Combine(recovery, "restore-recovery.json"),
                JsonSerializer.Serialize(new
                {
                    CreatedUtc = DateTimeOffset.UtcNow, TargetDirectory = directory,
                    PreviouslyPresent = existed.OrderBy(x => x).ToArray(),
                    HistoricalBackups = historical.ToArray(),
                    PreviouslyAbsent = names.Where(x => !existed.Contains(x)).ToArray()
                }, new JsonSerializerOptions { WriteIndented = true }));
            foreach (string name in names)
            {
                File.Move(Path.Combine(staging, name), Path.Combine(directory, name), true);
                changed.Add(name);
            }
            return recovery;
        }
        catch (Exception ex)
        {
            var failures = new List<string>();
            foreach (string name in changed.AsEnumerable().Reverse())
            {
                try
                {
                    string target = Path.Combine(directory, name);
                    if (existed.Contains(name))
                    {
                        string rollback = Path.Combine(staging, name);
                        File.Copy(Path.Combine(recovery, name), rollback, true);
                        File.Move(rollback, target, true);
                    }
                    else File.Delete(target);
                }
                catch (Exception rollbackError) { failures.Add(name + ": " + rollbackError.Message); }
            }
            throw new IOException("Restore failed. " +
                (failures.Count == 0 ? "No completed replacement was left in place." :
                    "Rollback incomplete: " + string.Join("; ", failures)) +
                " Cause: " + ex.Message + " Recovery folder: " + recovery, ex);
        }
        finally
        {
            try { Directory.Delete(staging, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void RejectLink(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Symbolic links/junctions are not supported: " + path);
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
    }

    private static byte[] ReadBounded(Stream stream, string name)
    {
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int count;
        while ((count = stream.Read(buffer, 0, buffer.Length)) != 0)
        {
            if (output.Length + count > MaxFileBytes)
                throw new InvalidDataException($"File '{name}' exceeds 16 MB.");
            output.Write(buffer, 0, count);
        }
        return output.ToArray();
    }

    private static void WriteEntry(ZipArchive zip, string name, byte[] content)
    {
        using var stream = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
        stream.Write(content);
    }
}
