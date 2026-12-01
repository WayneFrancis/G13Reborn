using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace G13Reborn.Config;

internal sealed record CompanionAction(string Id, string Description, string Category,
    string Input, string Modifier, string Context, bool Bound);
internal sealed record CompanionSnapshot(string MinecraftVersion, string LoaderVersion,
    string CompanionVersion, IReadOnlyList<CompanionAction> Actions);

/// <summary>Local companion client. Read and explicitly confirmed single-action edits.
/// No background discovery, redirects, proxies or persisted credentials.
/// </summary>
internal static class MinecraftCompanionClient
{
    internal const int MaxResponseBytes = 2 * 1024 * 1024;
    internal const int MaxActions = 10000;

    internal static async Task<CompanionSnapshot> ReadActionsAsync(int port, string token,
        CancellationToken cancellationToken = default) =>
        ParseSnapshot(await RequestAsync(port, token, null, cancellationToken).ConfigureAwait(false));

    internal static bool SupportedInput(string input) => input.Length == 0 ||
        Regex.IsMatch(input, @"\Akey\.keyboard\.([a-z0-9]|f([1-9]|1[0-9]|2[0-4])|space|tab|enter|escape|backspace|insert|delete|home|end|page\.up|page\.down|up|down|left|right)\z");

    internal static async Task RebindAsync(int port, string token, CompanionAction action, string replacement,
        CancellationToken cancellationToken = default)
    {
        string expected = action.Bound ? action.Input : "";
        if (action.Id.Length > 512 || string.IsNullOrWhiteSpace(action.Id) || action.Id.Any(char.IsControl) ||
            action.Modifier.Length != 0 || !SupportedInput(expected) || !SupportedInput(replacement) ||
            expected == replacement)
            throw new ArgumentException("Only supported unmodified single-key assignments can be changed.");
        byte[] body = Encoding.UTF8.GetBytes(action.Id + "\n" + expected + "\n" + replacement);
        var reply = await RequestAsync(port, token, body, cancellationToken).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(reply);
        UniqueObject(doc.RootElement);
        if (Field(doc.RootElement, "status", 32) != "applied")
            throw new InvalidDataException("Unexpected edit response. Read live actions to verify the outcome.");
    }

    private static async Task<byte[]> RequestAsync(int port, string token, byte[]? edit,
        CancellationToken cancellationToken)
    {
        if (port is < 1024 or > 65535)
            throw new ArgumentException("Enter the companion's port (1024–65535).");
        if (token.Length != 64 || token.Any(c => !Uri.IsHexDigit(c)))
            throw new ArgumentException("Enter the companion's 64-character hexadecimal pairing token.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        var ct = timeout.Token;
        using var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseProxy = false, UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None,
            MaxResponseHeadersLength = 16
        };
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var request = new HttpRequestMessage(edit == null ? HttpMethod.Get : HttpMethod.Post,
            new Uri($"http://127.0.0.1:{port}/v1/" + (edit == null ? "actions" : "rebind")));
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
            if (response.StatusCode != HttpStatusCode.OK)
                throw new InvalidDataException(response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized => "Pairing rejected. Verify the current companion token.",
                    HttpStatusCode.Forbidden when edit != null => "Edit disabled. Stay disconnected with the companion config screen open and edits enabled.",
                    HttpStatusCode.Forbidden => "Pairing rejected. Verify the current companion token.",
                    HttpStatusCode.Conflict when edit != null => "Edit rejected: stale assignment, unsupported modifier, duplicate ID or shared input. Read live actions again.",
                    HttpStatusCode.NotFound when edit != null => "This companion version does not support edits.",
                    _ => $"Companion returned HTTP {(int)response.StatusCode}; expected 200. Redirects are not followed."
                });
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
            throw new TimeoutException("Companion did not complete within five seconds.");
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
        return new CompanionSnapshot(game, loader, companion, rows.AsReadOnly());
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
