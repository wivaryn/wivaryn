using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace WPFDevelopers.WebBrowser;

/// <summary>An immutable, memory-backed application with an explicit command allowlist.</summary>
public sealed class LocalApplication
{
    internal sealed record Asset(string Path, string ContentType, byte[] Bytes);
    internal delegate Task<JsonElement> Command(JsonElement argument, CancellationToken cancellationToken);

    private readonly Dictionary<string, Asset> _assets;
    private readonly Dictionary<string, Command> _commands;

    private LocalApplication(Builder builder)
    {
        _assets = new(builder.Assets, StringComparer.Ordinal);
        _commands = new(builder.Commands, StringComparer.Ordinal);
        EntryPath = builder.EntryPath;
        if (!_assets.ContainsKey(EntryPath))
            throw new ArgumentException("The entry path must name a registered asset.");
    }

    public string EntryPath { get; }
    internal IEnumerable<Asset> Assets => _assets.Values;
    internal bool TryGetCommand(string name, out Command? command) => _commands.TryGetValue(name, out command);

    /// <summary>Builds a snapshot; later builder changes cannot modify a loaded application.</summary>
    public sealed class Builder
    {
        internal Dictionary<string, Asset> Assets { get; } = new(StringComparer.Ordinal);
        internal Dictionary<string, Command> Commands { get; } = new(StringComparer.Ordinal);
        private int _totalBytes;

        public string EntryPath { get; init; } = "/index.html";

        public Builder AddText(string path, string contentType, string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            return AddBytes(path, contentType, Encoding.UTF8.GetBytes(text));
        }

        /// <summary>Copies content into the catalog. No filesystem paths or arbitrary resource callbacks are exposed.</summary>
        public Builder AddBytes(string path, string contentType, ReadOnlySpan<byte> content)
        {
            ValidatePath(path);
            ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
            if (contentType.Any(c => c < 32 || c > 126) || !contentType.Contains('/'))
                throw new ArgumentException("A printable ASCII MIME type without control characters is required.", nameof(contentType));
            if (content.Length > 8 * 1024 * 1024 || _totalBytes + content.Length > 32 * 1024 * 1024)
                throw new ArgumentOutOfRangeException(nameof(content), "Assets are limited to 8 MiB each and 32 MiB per application.");
            if (!Assets.TryAdd(path, new(path, contentType, content.ToArray())))
                throw new ArgumentException("An asset is already registered at this path.", nameof(path));
            _totalBytes += content.Length;
            return this;
        }

        /// <summary>Registers a named handler and explicit JSON metadata for trimming and NativeAOT.</summary>
        public Builder AddCommand<TArgument, TResult>(string name,
            JsonTypeInfo<TArgument> argumentType, JsonTypeInfo<TResult> resultType,
            Func<TArgument, CancellationToken, Task<TResult>> handler)
        {
            ValidateName(name);
            ArgumentNullException.ThrowIfNull(argumentType);
            ArgumentNullException.ThrowIfNull(resultType);
            ArgumentNullException.ThrowIfNull(handler);
            if (!Commands.TryAdd(name, async (argument, cancellationToken) =>
            {
                TArgument input;
                try
                {
                    input = argument.Deserialize(argumentType)
                        ?? throw new JsonException("The command argument cannot be null.");
                }
                catch (JsonException exception) { throw new ApplicationArgumentException(exception); }
                var result = await handler(input, cancellationToken).ConfigureAwait(false);
                return JsonSerializer.SerializeToElement(result, resultType);
            }))
                throw new ArgumentException("A command is already registered with this name.", nameof(name));
            return this;
        }

        public LocalApplication Build()
        {
            ValidatePath(EntryPath);
            return new(this);
        }
    }

    internal static void ValidateName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Length > 64 || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '.' and not '-' and not '_'))
            throw new ArgumentException("Names must be 1-64 ASCII letters, digits, dots, hyphens or underscores.", nameof(name));
    }

    internal static void ValidatePath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (path.Length > 512 || !path.StartsWith('/') || path.EndsWith('/')
            || path.Split('/').Skip(1).Any(part => part.Length == 0 || part is "." or "..")
            || path.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '/' and not '.' and not '-' and not '_'))
            throw new ArgumentException("Use an absolute ASCII asset path without traversal, escapes or empty segments.", nameof(path));
    }
}

internal sealed class ApplicationArgumentException(JsonException inner)
    : JsonException("The command argument does not match the registered JSON type.", inner);
