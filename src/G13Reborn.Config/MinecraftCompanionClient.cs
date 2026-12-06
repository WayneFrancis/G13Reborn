using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

namespace G13Reborn.Config;

internal sealed record CompanionAction(string Id, string Description, string Category,
    string Input, string Modifier, string Context, bool Bound);
internal sealed record CompanionSnapshot(string MinecraftVersion, string LoaderVersion,
    string CompanionVersion, IReadOnlyList<CompanionAction> Actions,
    CompanionEditPermission EditPermission = CompanionEditPermission.Unknown,
    bool SharedConflictConfirmation = false,
    bool JoystickBindingEdits = false, bool JoystickEditAllowed = false,
    IReadOnlyList<CompanionJoystickDevice>? JoystickDevices = null,
    bool LiveJoystickEdits = false, bool LiveJoystickEditsEnabled = false,
    bool JoystickActivation = false, bool JoystickTrialArmed = false, string JoystickTrialStatus = "",
    bool AnalogArmOption = false, bool AnalogMovementEnabled = false,
    bool ManagedActivation = false, bool ManagedAllowed = false, bool ManagedArmed = false,
    bool ManagedActive = false, bool ManagedWorldReady = false);

internal sealed record CompanionJoystickDevice(string Id, string Name, string Path,
    string Revision, JoystickBindingFile? File, string? Error, string ActiveRevision = "")
{
    public override string ToString() => Name + " — " + System.IO.Path.GetFileName(Path);
}

internal enum CompanionEditPermission { Unknown, Enabled, Disabled, ScreenClosed, Connected }

internal sealed class CompanionEditRejectedException(HttpStatusCode statusCode, string message) : Exception(message)
{
    internal HttpStatusCode StatusCode { get; } = statusCode;
}

/// <summary>Local companion client. Read and explicitly confirmed single-action edits.
/// No background discovery, redirects, proxies or persisted credentials.
/// </summary>
internal static class MinecraftCompanionClient
{
    internal const int MaxResponseBytes = 2 * 1024 * 1024;
    internal const int MaxActions = 10000;

    // Bounded, process-local diagnostic trace. Only fixed operation names,
    // response codes and sanitized failure descriptions; never headers/bodies.
    private static readonly object DiagnosticLock = new();
    private static readonly Queue<string> DiagnosticEvents = new();
    private static readonly Dictionary<string, int> DiagnosticCounts = new();
    internal static string SafeDiagnostic(string value) =>
        Regex.Replace(value, "[0-9a-fA-F]{64}", "[redacted]");
    private static void RecordDiagnostic(string operation, string outcome, bool count = false)
    {
        lock (DiagnosticLock)
        {
            if (count) DiagnosticCounts[operation] = DiagnosticCounts.GetValueOrDefault(operation) + 1;
            DiagnosticEvents.Enqueue($"{DateTime.UtcNow:HH:mm:ss.fff}Z {operation}: {SafeDiagnostic(outcome)}");
            while (DiagnosticEvents.Count > 24) DiagnosticEvents.Dequeue();
        }
    }

    internal static string DiagnosticReport()
    {
        lock (DiagnosticLock)
            return "Requests attempted: " + (DiagnosticCounts.Count == 0 ? "none" :
                string.Join(", ", DiagnosticCounts.Select(x => $"{x.Key}={x.Value}"))) +
                Environment.NewLine + string.Join(Environment.NewLine, DiagnosticEvents);
    }

    internal static async Task<CompanionSnapshot> ReadActionsAsync(int port, string token,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var snapshot = ParseSnapshot(await RequestAsync(port, token, null, cancellationToken).ConfigureAwait(false));
            RecordDiagnostic("read", $"parsed; armed={snapshot.JoystickTrialArmed}, managed permission={snapshot.ManagedAllowed}, managed armed={snapshot.ManagedArmed}, lease={snapshot.ManagedActive}");
            return snapshot;
        }
        catch (Exception e)
        {
            RecordDiagnostic("read", "failed: " + e.GetType().Name + ": " + e.Message);
            throw;
        }
    }

    internal static string PermissionMessage(CompanionEditPermission permission) => permission switch
    {
        CompanionEditPermission.Enabled => "Enabled — Minecraft companion screen is open and editing is permitted.",
        CompanionEditPermission.Disabled => "Disabled — click Enable keybinding edits in Minecraft.",
        CompanionEditPermission.ScreenClosed => "Disabled — reopen the Minecraft companion config screen and enable edits.",
        CompanionEditPermission.Connected => "Disabled — disconnect from the world/server first.",
        _ => "Unknown — older companion or no permission information. Update to 0.3.0 for permission checks."
    };

    internal static bool SupportedInput(string input) => input.Length == 0 ||
        Regex.IsMatch(input, @"\Akey\.keyboard\.([a-z0-9]|f([1-9]|1[0-9]|2[0-4])|space|tab|enter|escape|backspace|insert|delete|home|end|page\.up|page\.down|up|down|left|right)\z");

    internal static IReadOnlyList<CompanionAction> SharedInputs(IEnumerable<CompanionAction> actions,
        string actionId, string oldInput, string newInput) =>
        actions.Where(a => a.Id != actionId && a.Bound && (a.Input == oldInput || a.Input == newInput))
            .OrderBy(a => a.Id, StringComparer.Ordinal).ToArray();

    internal static string ConflictDigest(IEnumerable<CompanionAction> shared)
    {
        string canonical = string.Join("\n", shared.Select(a => a.Id + "\t" + a.Input + "\t" + a.Modifier + "\t" + a.Context)
            .OrderBy(x => x, StringComparer.Ordinal));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    internal static async Task RebindAsync(int port, string token, CompanionAction action, string replacement,
        CancellationToken cancellationToken = default, string? confirmedConflictDigest = null)
    {
        string expected = action.Bound ? action.Input : "";
        if (action.Id.Length > 512 || string.IsNullOrWhiteSpace(action.Id) || action.Id.Any(char.IsControl) ||
            action.Modifier.Length != 0 || !SupportedInput(expected) || !SupportedInput(replacement) ||
            expected == replacement)
            throw new ArgumentException("Only supported unmodified single-key assignments can be changed.");
        if (confirmedConflictDigest != null && !Regex.IsMatch(confirmedConflictDigest, @"\A[0-9a-f]{64}\z"))
            throw new ArgumentException("Invalid confirmed conflict digest.");
        byte[] body = Encoding.UTF8.GetBytes(action.Id + "\n" + expected + "\n" + replacement +
            (confirmedConflictDigest == null ? "" : "\n" + confirmedConflictDigest));
        var reply = await RequestAsync(port, token, body, cancellationToken).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(reply);
        UniqueObject(doc.RootElement);
        if (Field(doc.RootElement, "status", 32) != "applied")
            throw new InvalidDataException("Unexpected edit response. Read live actions to verify the outcome.");
    }

    internal static async Task SaveJoystickAsync(int port, string token, CompanionJoystickDevice device,
        IReadOnlyDictionary<int, JoystickAssignment> assignments, CancellationToken cancellationToken = default)
    {
        if (device.File == null) throw new InvalidOperationException("Device bindings are unreadable.");
        byte[] header = Encoding.ASCII.GetBytes(device.Id + "\n" + device.Revision + "\n");
        byte[] body = header.Concat(MinecraftJoystickBindings.Encode(device.File, assignments)).ToArray();
        var reply = await RequestAsync(port, token, body, cancellationToken, "joystick-bindings").ConfigureAwait(false);
        using var doc = JsonDocument.Parse(reply);
        UniqueObject(doc.RootElement);
        if (Field(doc.RootElement, "status", 32) != "applied") throw new InvalidDataException("Save acknowledgment invalid.");
    }

    internal static async Task ActivateJoystickAsync(int port, string token, CompanionJoystickDevice? device,
        CancellationToken cancellationToken = default, bool? analog = null)
    {
        string command = device == null ? "disarm" : "arm\n" + device.Id + "\n" + device.Revision +
            (analog.HasValue ? "\nanalog=" + (analog.Value ? "on" : "off") : "");
        var reply = await RequestAsync(port, token, Encoding.ASCII.GetBytes(command), cancellationToken,
            "joystick-activation").ConfigureAwait(false);
        using var doc = JsonDocument.Parse(reply);
        UniqueObject(doc.RootElement);
        if (Field(doc.RootElement, "status", 32) != "applied") throw new InvalidDataException("Activation acknowledgment invalid.");
    }

    internal static string ManagedRunCommand(CompanionJoystickDevice device, bool analog) =>
        "managed-run\n" + device.Id + "\n" + device.Revision + "\nanalog=" + (analog ? "on" : "off");

    internal static async Task ManageJoystickAsync(int port, string token, string command,
        CancellationToken cancellationToken = default)
    {
        var reply = await RequestAsync(port, token, Encoding.ASCII.GetBytes(command), cancellationToken,
            "joystick-activation").ConfigureAwait(false);
        using var doc = JsonDocument.Parse(reply);
        UniqueObject(doc.RootElement);
        if (Field(doc.RootElement, "status", 32) != "applied")
            throw new InvalidDataException("Managed activation acknowledgment invalid.");
    }

    internal static async Task<DropBatch> ReadDropsAsync(int port, string token, string stream, long after,
        CancellationToken cancellationToken = default)
    {
        if ((stream != "" && !Guid.TryParseExact(stream,"D",out _)) || after < 0)
            throw new ArgumentException("Invalid drop telemetry cursor.");
        string route = "drop-telemetry?stream=" + stream + "&after=" +
            after.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return MinecraftDropHistory.Parse(await RequestAsync(port, token, null, cancellationToken,
            getRoute: route, timeoutMilliseconds: 1000).ConfigureAwait(false));
    }

    private static async Task<byte[]> RequestAsync(int port, string token, byte[]? edit,
        CancellationToken cancellationToken, string editRoute = "rebind", string getRoute = "actions",
        int timeoutMilliseconds = 5000)
    {
        bool telemetry = edit == null && getRoute != "actions";
        string operation = edit == null ? telemetry ? "drops" : "read" : editRoute == "joystick-activation" ?
            (Encoding.ASCII.GetString(edit).Split('\n', 2)[0] switch
            {
                "arm" => "manual-arm", "disarm" => "manual-disarm",
                "managed-run" => "managed-run", "managed-suspend" => "managed-suspend",
                "managed-disarm" => "managed-disarm", _ => "unknown-activation"
            }) : editRoute == "joystick-bindings" ? "save-bindings" : "rebind";
        if (!telemetry) RecordDiagnostic(operation, "attempt", count: true);
        if (port is < 1024 or > 65535)
            throw new ArgumentException("Enter the companion's port (1024–65535).");
        if (token.Length != 64 || token.Any(c => !Uri.IsHexDigit(c)))
            throw new ArgumentException("Enter the companion's 64-character hexadecimal pairing token.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(timeoutMilliseconds));
        var ct = timeout.Token;
        using var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseProxy = false, UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None,
            MaxResponseHeadersLength = 16
        };
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var request = new HttpRequestMessage(edit == null ? HttpMethod.Get : HttpMethod.Post,
            new Uri($"http://127.0.0.1:{port}/v1/" + (edit == null ? getRoute : editRoute)));
        if (edit != null)
        {
            request.Content = new ByteArrayContent(edit);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("text/plain") { CharSet = "utf-8" };
        }
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.CacheControl = new CacheControlHeaderValue { NoStore = true };
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);
            if (!telemetry) RecordDiagnostic(operation, $"HTTP {(int)response.StatusCode}");
            if (response.StatusCode != HttpStatusCode.OK)
            {
                var code = response.StatusCode;
                string message = code switch
                {
                    HttpStatusCode.Unauthorized => "Pairing rejected. Verify the current companion token.",
                    HttpStatusCode.Forbidden when editRoute is "joystick-bindings" or "joystick-activation" => "Request rejected: enable live joystick edits in Minecraft and switch focus to G13Reborn. Legacy single-action trials must be stopped.",
                    HttpStatusCode.Conflict when editRoute == "joystick-activation" => "Activation rejected: saved plan, device or active state changed; reload live bindings.",
                    HttpStatusCode.Conflict when editRoute == "joystick-bindings" => "Save rejected: device, bindings or registered actions changed. Reload live bindings.",
                    HttpStatusCode.Forbidden when edit != null => "Minecraft did not permit the edit. Stay disconnected, open its companion config screen and click Enable keybinding edits.",
                    HttpStatusCode.Forbidden => "Pairing rejected. Verify the current companion token.",
                    HttpStatusCode.Conflict when edit != null => "Edit rejected: assignment or reviewed conflicts changed, unsupported modifier, duplicate ID or unconfirmed shared input. Read live actions again.",
                    HttpStatusCode.NotFound when edit != null => "This companion version does not support edits.",
                    HttpStatusCode.BadRequest when edit != null => "Minecraft rejected the requested input or edit payload.",
                    _ => $"Companion returned HTTP {(int)code}; expected 200. Redirects are not followed."
                };
                if (edit != null && code is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or
                    HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.Conflict)
                    throw new CompanionEditRejectedException(code, message);
                // Timeout, server errors and malformed acknowledgments cannot establish
                // whether a mutation already happened. Do not classify them as rejection.
                throw new InvalidDataException(message);
            }
            if (!string.Equals(response.Content.Headers.ContentType?.MediaType, "application/json", StringComparison.OrdinalIgnoreCase) ||
                response.Content.Headers.ContentEncoding.Count != 0)
                throw new InvalidDataException("Expected uncompressed application/json from companion.");
            if (response.Content.Headers.ContentLength > MaxResponseBytes)
                throw new InvalidDataException("Companion response exceeds 2 MiB.");
            using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            byte[] chunk = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(chunk.AsMemory(), ct).ConfigureAwait(false)) != 0)
            {
                if (buffer.Length + read > MaxResponseBytes)
                    throw new InvalidDataException("Companion response exceeds 2 MiB.");
                buffer.Write(chunk, 0, read);
            }
            ct.ThrowIfCancellationRequested();
            return buffer.ToArray();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException(telemetry ? "Drop telemetry timed out." : "Companion did not complete within five seconds.");
        }
    }

    internal static CompanionSnapshot ParseSnapshot(ReadOnlyMemory<byte> json)
    {
        if (json.Length > MaxResponseBytes) throw new InvalidDataException("Companion response exceeds 2 MiB.");
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        var root = doc.RootElement;
        UniqueObject(root);
        if (!root.TryGetProperty("protocol", out var protocol) || protocol.ValueKind != JsonValueKind.Number ||
            !protocol.TryGetInt32(out int version) || version != 1)
            throw new InvalidDataException("Unsupported companion protocol version.");
        string game = Field(root, "minecraftVersion", 100);
        string loader = Field(root, "loaderVersion", 100);
        string companion = Field(root, "companionVersion", 100);
        if (!root.TryGetProperty("actions", out var actions) || actions.ValueKind != JsonValueKind.Array ||
            actions.GetArrayLength() > MaxActions)
            throw new InvalidDataException("Invalid or oversized action list.");

        var rows = new List<CompanionAction>(actions.GetArrayLength());
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var action in actions.EnumerateArray())
        {
            UniqueObject(action);
            string id = Field(action, "id", 512);
            if (!ids.Add(id))
                throw new InvalidDataException("Companion returned duplicate action IDs.");
            if (!action.TryGetProperty("bound", out var bound) ||
                bound.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new InvalidDataException("Action is missing a valid bound flag.");
            bool isBound = bound.GetBoolean();
            rows.Add(new CompanionAction(id, Field(action, "description", 1024),
                Field(action, "category", 512), Field(action, "input", 512, allowEmpty: !isBound),
                Field(action, "modifier", 128, allowEmpty: true),
                Field(action, "context", 512, allowEmpty: true), isBound));
        }
        var permission = CompanionEditPermission.Unknown;
        if (root.TryGetProperty("editPermission", out _))
            permission = Field(root, "editPermission", 32) switch
            {
                "enabled" => CompanionEditPermission.Enabled,
                "disabled" => CompanionEditPermission.Disabled,
                "screen_closed" => CompanionEditPermission.ScreenClosed,
                "connected" => CompanionEditPermission.Connected,
                _ => CompanionEditPermission.Unknown
            };
        bool sharedConfirmation = false;
        if (root.TryGetProperty("sharedConflictConfirmation", out var capability))
        {
            if (capability.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new InvalidDataException("Invalid sharedConflictConfirmation capability.");
            sharedConfirmation = capability.GetBoolean();
        }
        bool joystickEdits = OptionalBool(root, "joystickBindingEdits");
        bool joystickAllowed = OptionalBool(root, "joystickEditAllowed");
        var devices = new List<CompanionJoystickDevice>();
        if (root.TryGetProperty("joystickDevices", out var deviceRows))
        {
            if (deviceRows.ValueKind != JsonValueKind.Array || deviceRows.GetArrayLength() > 16)
                throw new InvalidDataException("Invalid joystick device list.");
            var deviceIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in deviceRows.EnumerateArray())
            {
                UniqueObject(row);
                string id = Field(row, "id", 64), name = Field(row, "name", 256), path = Field(row, "path", 4096);
                if (!Regex.IsMatch(id, @"\A[0-9a-f]{64}\z") || !deviceIds.Add(id))
                    throw new InvalidDataException("Invalid joystick identity.");
                if (row.TryGetProperty("error", out _))
                {
                    devices.Add(new(id, name, path, "", null, Field(row, "error", 1024)));
                    continue;
                }
                string revision = Field(row, "revision", 64);
                byte[] bytes = Convert.FromBase64String(Field(row, "content", 90000));
                var file = MinecraftJoystickBindings.Parse(path, bytes);
                if (file.DeviceName != name || Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(file.Header))).ToLowerInvariant() != id ||
                    Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() != revision)
                    throw new InvalidDataException("Joystick snapshot fingerprint mismatch.");
                string active = row.TryGetProperty("activeRevision", out _) ? Field(row, "activeRevision", 64, allowEmpty: true) : "";
                if (active.Length != 0 && !Regex.IsMatch(active, @"\A[0-9a-f]{64}\z"))
                    throw new InvalidDataException("Invalid active joystick revision.");
                devices.Add(new(id, name, path, revision, file, null, active));
            }
        }
        return new CompanionSnapshot(game, loader, companion, rows.AsReadOnly(), permission, sharedConfirmation,
            joystickEdits, joystickAllowed, devices.AsReadOnly(),
            OptionalBool(root, "liveJoystickEdits"), OptionalBool(root, "liveJoystickEditsEnabled"),
            OptionalBool(root, "joystickActivation"), OptionalBool(root, "joystickTrialArmed"),
            root.TryGetProperty("joystickTrialStatus", out _) ? Field(root, "joystickTrialStatus", 1024, allowEmpty: true) : "",
            OptionalBool(root, "analogArmOption"), OptionalBool(root, "analogMovementEnabled"),
            OptionalBool(root, "managedActivation"), OptionalBool(root, "managedAllowed"),
            OptionalBool(root, "managedArmed"), OptionalBool(root, "managedActive"), OptionalBool(root, "managedWorldReady"));
    }

    private static bool OptionalBool(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var value)) return false;
        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new InvalidDataException("Invalid " + name);
        return value.GetBoolean();
    }

    private static void UniqueObject(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Expected a companion JSON object.");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in value.EnumerateObject())
            if (!names.Add(field.Name))
                throw new InvalidDataException("Companion JSON contains duplicate fields.");
    }

    private static string Field(JsonElement obj, string name, int maxLength, bool allowEmpty = false)
    {
        if (!obj.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException($"Missing or invalid companion field '{name}'.");
        string text = value.GetString()!;
        if (text.Length > maxLength || text.Any(char.IsControl) ||
            (!allowEmpty && string.IsNullOrWhiteSpace(text)))
            throw new InvalidDataException($"Invalid companion field '{name}'.");
        return text;
    }
}
